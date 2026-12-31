// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Crateris.Core.Net;

/// <summary>
/// Where a game can be reached: its public address as a STUN server saw it,
/// the port its router opened there if it did, and its own addresses on the
/// home network (server/lobby/README.md, "What's said").
/// </summary>
public sealed record LobbyPlace(IPEndPoint Address, int? Router, IReadOnlyList<IPEndPoint> Local)
{
    /// <summary>The most addresses on the home network the service takes.</summary>
    public const int MostLocal = 8;

    /// <summary>
    /// The place of a game on this port: of this computer's addresses, those
    /// on a home network, the one it goes out with (<see cref="Stun.From"/>)
    /// first, as only some are tried and a computer may have many that lead
    /// nowhere (virtual machines' and containers' networks).
    /// </summary>
    public static LobbyPlace Of(IPEndPoint address, int port, IEnumerable<string> own, int? router = null, IPAddress? main = null) =>
        new(address, router, own.Select(a => IPAddress.TryParse(a, out var ip) ? ip : null).Prepend(main)
            .Where(ip => ip is { AddressFamily: System.Net.Sockets.AddressFamily.InterNetwork } && NetPlaces.IsNear(ip) && !IPAddress.IsLoopback(ip))
            .Distinct().Take(MostLocal).Select(ip => new IPEndPoint(ip!, port)).ToList());

    /// <summary>As the service takes it.</summary>
    internal object Said()
    {
        var said = new Dictionary<string, object> { ["address"] = Address.ToString(), ["local"] = Local.Select(l => l.ToString()).ToArray() };
        if (Router is { } port)
            said["router"] = port;
        return said;
    }

    /// <summary>One the service passes on, or null for what isn't one; nothing in it is an address packets shouldn't be sent to.</summary>
    internal static LobbyPlace? Read(JsonElement said)
    {
        if (said.ValueKind != JsonValueKind.Object || LobbySaid.Text(said, "address") is not { } text || NetPlaces.Endpoint(text) is not { } address
            || !NetPlaces.IsPublic(address.Address))
            return null;
        int? router = null;
        if (said.TryGetProperty("router", out var r))
            router = r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out int port) && port is > 0 and < 65536 ? port : null;
        var local = new List<IPEndPoint>();
        if (said.TryGetProperty("local", out var l) && l.ValueKind == JsonValueKind.Array)
            foreach (var at in l.EnumerateArray().Take(MostLocal))
                if (LobbySaid.Text(at) is { } written && NetPlaces.Endpoint(written) is { } near && NetPlaces.IsNear(near.Address) && !IPAddress.IsLoopback(near.Address))
                    local.Add(near);
        return new LobbyPlace(address, router, local);
    }
}

/// <summary>Someone asking the host's game, through the service, to be let in: their join's token, their hashed id, the address they're seen at, and their public key, hashed as the id is.</summary>
public sealed record LobbyKnock(string Token, string Player, string? Seen, string? Key = null)
{
    /// <summary>What stands for a player at one join, so the service isn't told their id: the SHA-256, in hex, of the token and the id.</summary>
    public static string Hash(string token, string playerId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{token}:{playerId}"))).ToLowerInvariant();

    /// <summary>Whether it's this player.</summary>
    public bool Is(string playerId) => Player == Hash(Token, playerId);

    /// <summary>Whether they said they have this key (which they've yet to prove).</summary>
    public bool Has(string? publicKey) => publicKey is { Length: > 0 } && Key == Hash(Token, publicKey);
}

/// <summary>Why someone isn't let in: a word of the game's own (small letters), and until when, if it ends.</summary>
public sealed record LobbyRefusal(string Reason, DateTimeOffset? Until = null)
{
    /// <summary>The host's words: a player banned, or the address they come from; the game not started yet; a wrong password, and too many of them; and an answer to a question that's no longer asked.</summary>
    public const string Banned = "banned", AddressBanned = "addressbanned", NotStarted = "wait", WrongPassword = "wrongpassword", TooManyTries = "tries", Late = "late";
}

/// <summary>Reading what the service says, a JSON object a message.</summary>
internal static class LobbySaid
{
    public static JsonElement? Read(string text)
    {
        try
        {
            using var said = JsonDocument.Parse(text);
            return said.RootElement.ValueKind == JsonValueKind.Object ? said.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? Text(JsonElement said, string name) => said.TryGetProperty(name, out var value) ? Text(value) : null;

    public static string? Text(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null;   // (half a character, "\ud800", is JSON but no text)
        }
    }

    public static long Number(JsonElement said, string name) =>
        said.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) ? n : 0;

    public static string Say(object said) => JsonSerializer.Serialize(said);
}
