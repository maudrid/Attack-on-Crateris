// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Crateris.Core.Net;

/// <summary>One way to try to reach a host, and for how long.</summary>
public readonly record struct JoinRoute(IPEndPoint To, double Seconds);

/// <summary>A join a lobby service has brought about: the token to say hello with, the port to connect from, and the ways to try, in turn.</summary>
public sealed record LobbyWay(string Token, int LocalPort, IReadOnlyList<JoinRoute> Routes);

/// <summary>A guest's side of a lobby service: from a code to the ways to its host (docs/plans/online-lobby.md, "How it works").</summary>
public static class LobbyJoin
{
    /// <summary>How long a way over the internet is tried, and one on the home network, in seconds.</summary>
    public const double FarSeconds = 4, NearSeconds = 2;

    /// <summary>How many ways on the home network are tried, at most.</summary>
    public const int MostNear = 2;

    /// <summary>What's said when none of the ways leads to the host.</summary>
    public const string NoWay = "Couldn't connect: your router or the host's won't allow it. Try with another of you hosting, or over Tailscale or ZeroTier.";

    /// <summary>The word for a password the game has and the guest hasn't given.</summary>
    public const string NeedsPassword = "password";

    /// <summary>The service's word for one it sees at another address than their game would come from.</summary>
    public const string Elsewhere = "elsewhere";

    // How long the service may take over a step (it gives the host 15 s, and says so when they're up).
    private static readonly TimeSpan StepTime = TimeSpan.FromSeconds(20);

    /// <summary>Asks a service for the way to the host with this code, or (<paramref name="listed"/>) with this id in its list. Throws <see cref="LobbyException"/>, in the player's words, if there's none.</summary>
    /// <param name="key">The player's key.</param>
    /// <param name="password">The game's password as the player typed it, or null for none.</param>
    /// <param name="own">This computer's addresses.</param>
    /// <param name="from">The one everything goes out from, or null for any (<see cref="NetworkUse.From"/>).</param>
    public static async Task<LobbyWay> Ask(LobbyAddress service, string code, string playerId, PlayerKey key, string? password, IReadOnlyList<string> own, CancellationToken cancel, bool listed = false, IPAddress? from = null)
    {
        var greeting = await LobbyLine.Greet(service, cancel, from).ConfigureAwait(false);
        using var line = await LobbyLine.Open(service, "join", cancel, from).ConfigureAwait(false);
        try
        {
            string token = LobbySaid.Text(await Step(line, listed ? new { type = "join", game = code } : new { type = "join", code }, "token", cancel).ConfigureAwait(false), "token") ?? throw LobbyException.NoAnswer();
            string who = LobbyKnock.Hash(token, playerId);
            var answer = await Step(line, new { type = "player", player = who, key = LobbyKnock.Hash(token, key.Public) }, "welcome", cancel, "ask").ConfigureAwait(false);
            if (LobbySaid.Text(answer, "type") == "ask")
            {
                if (LobbySaid.Text(answer, "number") is not { } number || LobbySaid.Text(answer, "salt") is not { } salt || !JoinProof.IsNumber(number) || !JoinProof.IsNumber(salt))
                    throw LobbyException.NoAnswer();
                if (LobbySaid.Text(answer, "service") is var named && named != service.ToString())
                    throw new LobbyException(LobbyTrouble.Refused, JoinProof.OtherName(named ?? ""));
                if (password is null)
                    throw new LobbyException(LobbyTrouble.Refused, Protocol.Describe(World.JoinResult.NeedsPassword), NeedsPassword);
                string proof = JoinProof.Password(GamePassword.Stretch(password, salt), number, token, service.ToString(), who);
                await Step(line, new { type = "proof", proof }, "welcome", cancel).ConfigureAwait(false);
            }
            // The address only now, so the router's opening is fresh.
            LobbyPlace place;
            int port;
            using (var socket = Stun.Open(0, from))
            {
                var server = await Stun.Find(greeting.Stun, cancel).ConfigureAwait(false);
                var mine = server is null ? null : await Stun.Ask(socket, server, cancel).ConfigureAwait(false);
                if (mine is null || !NetPlaces.IsPublic(mine.Address))
                    throw new LobbyException(LobbyTrouble.NoAddress, "This computer's internet address couldn't be found.");
                port = ((IPEndPoint)socket.LocalEndPoint!).Port;
                place = LobbyPlace.Of(mine, port, own, main: from ?? Stun.From(server!));
            }
            var said = await Step(line, new { type = "place", place = place.Said() }, "host", cancel).ConfigureAwait(false);
            if (!said.TryGetProperty("place", out var at) || LobbyPlace.Read(at) is not { } host)
                throw LobbyException.NoAnswer();
            return new LobbyWay(token, port, Routes(host, place));
        }
        finally
        {
            await line.Leave().ConfigureAwait(false);
        }
    }

    // Says something and waits for the answer it should have, or the other it may.
    private static async Task<JsonElement> Step(LobbyLine line, object say, string answer, CancellationToken cancel, string? or = null)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        time.CancelAfter(StepTime);
        try
        {
            await line.Send(LobbySaid.Say(say), time.Token).ConfigureAwait(false);
            if (await line.Read(time.Token).ConfigureAwait(false) is not { } text || LobbySaid.Read(text) is not { } said)
                throw LobbyException.NoAnswer();
            string? type = LobbySaid.Text(said, "type");
            if (type == "refused" && LobbySaid.Text(said, "reason") is { } reason)
                throw new LobbyException(LobbyTrouble.Refused, Refusal(reason, Session.Bans.Received(LobbySaid.Number(said, "until"))), reason);
            return type is not null && (type == answer || type == or) ? said : throw LobbyException.NoAnswer();
        }
        catch (Exception e) when (e is not LobbyException && !cancel.IsCancellationRequested)
        {
            throw LobbyException.NoAnswer();   // (broken off, or not in time)
        }
    }

    /// <summary>A refusal in words: the host's own reasons and the service's.</summary>
    public static string Refusal(string reason, DateTimeOffset? until) => reason switch
    {
        LobbyRefusal.Banned or LobbyRefusal.AddressBanned => Session.Bans.Refusal(reason == LobbyRefusal.AddressBanned, until),
        LobbyRefusal.NotStarted => Protocol.Describe(World.JoinResult.NotStarted),
        LobbyRefusal.WrongPassword => Protocol.Describe(World.JoinResult.WrongPassword),
        LobbyRefusal.TooManyTries => Protocol.Describe(World.JoinResult.TooManyTries),
        "nocode" => "No game has that code.",
        "gone" => "The game has closed.",
        "busy" => "Too many are joining that game just now. Try again in a moment.",
        Elsewhere => "You reach the lobby service from another internet address than your game would come from (a VPN?). Join by the host's address instead.",
        "late" => "The host's game didn't answer.",
        _ => "The lobby service refused the join.",
    };

    /// <summary>
    /// The ways to a host, in the order to try them: on the home network if
    /// the service gave any (it does for two behind one address), the
    /// likeliest first; its public address; the port its router opened; and
    /// the public address once more.
    /// </summary>
    public static IReadOnlyList<JoinRoute> Routes(LobbyPlace host, LobbyPlace own)
    {
        // One on this computer's own network first; then the one the host goes out with (it says that first), as home networks
        // may be wider than their addresses' first three numbers, and the host may be on this computer; then one that's this
        // computer's own address too (one that programs give every computer: containers' networks); then the others.
        int Rank(IPEndPoint at) =>
            !own.Local.Any(o => o.Address.Equals(at.Address)) && own.Local.Any(o => o.Address.GetAddressBytes().AsSpan(0, 3).SequenceEqual(at.Address.GetAddressBytes().AsSpan(0, 3))) ? 0
            : at.Equals(host.Local[0]) ? 1
            : own.Local.Any(o => o.Address.Equals(at.Address)) ? 2 : 3;
        var routes = host.Local.OrderBy(Rank).Take(MostNear).Select(at => new JoinRoute(at, NearSeconds)).ToList();
        routes.Add(new JoinRoute(host.Address, FarSeconds));
        if (host.Router is { } port && port != host.Address.Port)
            routes.Add(new JoinRoute(new IPEndPoint(host.Address.Address, port), FarSeconds));
        routes.Add(new JoinRoute(host.Address, FarSeconds));
        return routes;
    }
}

/// <summary>A lobby service's address tried as it's typed in Setup.</summary>
public static class LobbyTry
{
    /// <summary>What's said of one that can be used.</summary>
    public const string Works = "Works.";

    /// <summary>Asks a service what it is, and says so in the player's words.</summary>
    public static async Task<string> Ask(LobbyAddress service, IPAddress? from = null)
    {
        try
        {
            await LobbyLine.Greet(service, CancellationToken.None, from).ConfigureAwait(false);
            return service.IsThisComputer ? "Works, but only on this computer." : Works;
        }
        catch (LobbyException e)
        {
            return e.Trouble switch
            {
                LobbyTrouble.NoAnswer => "Nothing answers there.",
                LobbyTrouble.OtherVersion => "That service is for another version of the game.",
                _ => e.Message,
            };
        }
    }
}
