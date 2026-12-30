// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Net;
using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>Who's let in: a hello looked at before what's hosted makes a player of it (docs/plans/online-lobby.md).</summary>
public sealed partial class HostConnections
{
    // What each connection was asked to answer, and who it has proved to be, for as long as it's there.
    private readonly Dictionary<long, (string Number, GamePassword? Password)> _asked = new();
    private readonly Dictionary<long, (string Id, string Key)> _proven = new();

    /// <summary>Whether players may join yet, and the password.</summary>
    public HostDoor Door { get; } = new();

    /// <summary>How a lobby service let a player with this token, id and key in (<see cref="LobbyHost.Introduced"/>); null if it didn't.</summary>
    public Func<string, string, string, LobbyIntroduction?> Introduced { get; set; } = (_, _, _) => null;

    /// <summary>The key of the player on a connection, or null for one that hasn't proved to have any.</summary>
    public string? KeyOf(long peer) => _proven.TryGetValue(peer, out var who) ? who.Key : null;

    /// <summary>
    /// Looks at a hello of the host's own version: the refusal to send back,
    /// or first what to answer (<see cref="JoinResult.Prove"/>); null once
    /// it's known who's there and they may come in. An id or name no player
    /// may have, a token that isn't this game's (the way led to another game
    /// than the code's), a ban, a game not started, a key that isn't theirs,
    /// and the password are looked at here. One known on this connection already (the
    /// host's load in the session has it say hello again) isn't asked again.
    /// </summary>
    /// <param name="again">Told to say hello again by the host's load: its address isn't looked at, banned with another since.</param>
    public Protocol.Welcome? Examine(long peer, Protocol.Hello hello, bool again, int inputDelayFrames, int game)
    {
        Protocol.Welcome Refuse(JoinResult why, string log)
        {
            _log($"Peer {peer}: refused, {log}");
            return new Protocol.Welcome(why, "", inputDelayFrames, Protocol.Describe(why), game);
        }

        string id = hello.PlayerId, key = hello.Key ?? "", token = hello.Token ?? "";
        if (RefusePlayer(peer, id, hello.Name, inputDelayFrames, game) is { } bad)
            return bad;
        bool known = _proven.TryGetValue(peer, out var who) && who == (id, key);
        var introduced = token.Length > 0 && !known ? Introduced(token, id, key) : null;
        if (token.Length > 0 && !known && introduced is null)
            return Refuse(JoinResult.OtherGame, "its token isn't one of this game's");
        if (RefuseBanned(peer, id, key, byAddress: !again, inputDelayFrames, game) is { } banned)
            return banned;
        if (known)
            return null;
        if (!Door.Open)
            return Refuse(JoinResult.NotStarted, "the game not started yet");
        var password = Door.Password == introduced?.Knows ? null : Door.Password;   // (known already, through the lobby)
        string service = token.Length > 0 ? Door.Service : "";
        if (string.IsNullOrEmpty(hello.Signature) || !_asked.Remove(peer, out var asked) || asked.Password != password)
        {
            string number = JoinProof.Number();
            _asked[peer] = (number, password);
            return new Protocol.Welcome(JoinResult.Prove, "", inputDelayFrames, "", game, Ask: new JoinAsk(number, service, password?.Salt));
        }
        if (!PlayerKey.Signed(key, JoinProof.Who(asked.Number, token, service, id), hello.Signature))
            return Refuse(JoinResult.NotProven, "its signature isn't its key's");
        if (password is not null)
        {
            string? from = AddressOf(peer);
            if (string.IsNullOrEmpty(hello.Password))
                return Refuse(JoinResult.NeedsPassword, "no password given");
            if (Door.Shut(from))
                return Refuse(JoinResult.TooManyTries, "too many wrong passwords from its address");
            if (!Door.Takes(password, hello.Password, asked.Number, token, LobbyKnock.Hash(token, id), from))
                return Refuse(JoinResult.WrongPassword, "a wrong password");
        }
        _proven[peer] = (id, key);
        return null;
    }

    /// <summary>The refusal of a hello of a player who's banned, or whose address is (looked at if <paramref name="byAddress"/>), or null for one who isn't.</summary>
    public Protocol.Welcome? RefuseBanned(long peer, string playerId, string? key, bool byAddress, int inputDelayFrames, int game)
    {
        if (Bans.Of(playerId, byAddress ? AddressOf(peer) : null, key) is not var (ban, there))
            return null;
        var until = there ? ban.AddressUntil : ban.Until;
        _log($"{playerId}: refused, {(there ? $"their address banned with {ban.Id}" : "banned")}");
        return new Protocol.Welcome(there ? JoinResult.AddressBanned : JoinResult.Banned, "", inputDelayFrames,
            Bans.Refusal(there, until), game, Until: Bans.Sent(until));
    }

    /// <summary>Why one who knocks through a lobby service isn't told where this game is: banned, or at a banned address, the game not started, or too many wrong passwords; null if they may be, a password still to be asked for.</summary>
    public LobbyRefusal? Judge(LobbyKnock knock)
    {
        if (Bans.All.FirstOrDefault(b => knock.Is(b.Id) || knock.Has(b.Key)) is { } named)
            return new LobbyRefusal(LobbyRefusal.Banned, named.Until);
        if (Bans.Holding(BanAddress.Of(knock.Seen)) is { } there)
            return new LobbyRefusal(LobbyRefusal.AddressBanned, there.AddressUntil);
        return !Door.Open ? new LobbyRefusal(LobbyRefusal.NotStarted)
            : Door.Password is not null && Door.Shut(knock.Seen) ? new LobbyRefusal(LobbyRefusal.TooManyTries) : null;
    }
}
