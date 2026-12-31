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

/// <summary>A guest the host has put out, to be told so before its connection closes: for good or until <paramref name="Until"/> if <paramref name="Banned"/>.</summary>
public sealed record PutOutGuest(long Peer, bool Banned, DateTimeOffset? Until);

/// <summary>
/// Who has been in what this program hosts, a story game or a melee, and
/// what the host's commands do to them (docs/plans/online-lobby.md, "Kick
/// and ban"): players put out and kept out. A player put out leaves as one
/// whose connection closed.
/// </summary>
public sealed class HostRoster(HostConnections connections, HostChat chat)
{
    // Everyone who has been in the game since hosting began, by when they first came, a save loaded in the session or
    // not: the name and the address they had last, and their connection while they have one.
    private sealed class Known(string id)
    {
        public string Id { get; } = id;
        public string Name { get; set; } = "";
        public string? Address { get; set; }
        public string? Key { get; set; }
        public long? Peer { get; set; }
    }

    /// <summary>How many of those who have left a command can still name: the latest.</summary>
    public const int MostGone = 100;

    private readonly List<Known> _known = new();   // those who've left among them by when they last did
    private readonly PlayerNames _names = new();   // theirs, and those of the players banned
    private readonly List<PutOutGuest> _putOut = new();
    private readonly HashSet<long> _closing = new();   // the connections of those put out, till they've closed

    private Bans Bans => connections.Bans;

    /// <summary>Said of what happens, for the game's log.</summary>
    public required Action<string> Log { get; init; }

    /// <summary>Takes a player out of the game as if their connection had closed (<see cref="Parted"/> among it).</summary>
    public required Action<long> Leave { get; init; }

    /// <summary>What else to say of a player who's there, or null.</summary>
    public Func<long, string?> About { get; init; } = _ => null;

    /// <summary>Where the host sets another password, as the player reads it.</summary>
    public required string AtPassword { get; init; }

    /// <summary>A player's in the game, or watching the intro first, on this connection.</summary>
    public void Meet(long peer, string id, string name)
    {
        Parted(peer);   // (whoever a game that isn't ours said it was before, on the same connection)
        name = ChatMessage.NameOf(name);
        var known = _known.Find(k => k.Id == id);
        if (known is null)
            _known.Add(known = new Known(id));
        known.Address = connections.AddressOf(peer) ?? known.Address;
        known.Key = connections.KeyOf(peer) ?? known.Key;
        known.Peer = peer;
        known.Name = name;
        _names.Name(id, name);
    }

    /// <summary>The connection isn't a player's any more; the longest gone is forgotten past so many.</summary>
    public void Parted(long peer)
    {
        _closing.Remove(peer);
        if (_known.Find(k => k.Peer == peer) is not { } known)
            return;
        known.Peer = null;
        _known.Remove(known);
        _known.Add(known);
        if (_known.Count(k => k.Peer is null) <= MostGone)
            return;
        var oldest = _known.First(k => k.Peer is null);
        _known.Remove(oldest);
        if (Bans.All.All(b => b.Id != oldest.Id))
            _names.Forget(oldest.Id);
    }

    public IReadOnlyList<NamedPlayer> Players(bool gone) =>
        _known.Where(k => k.Peer is not null).Concat(gone ? _known.Where(k => k.Peer is null).Reverse() : Array.Empty<Known>())
            .Select(k => new NamedPlayer(_names.Name(k.Id, k.Name), k.Id, k.Peer is not { } peer ? "has left"
                : About(peer))).ToList();

    public IReadOnlyList<NamedPlayer> Banned
    {
        get
        {
            var all = Bans.All;
            foreach (var ban in all)
                NameOf(ban);   // (all named first: a second of a name gives the first a number)
            return all.Select(b => new NamedPlayer(NameOf(b), b.Id, Lasting(b))).ToList();
        }
    }

    // As the player's called if they've been in the game, or else by the name they were banned under.
    private string NameOf(Ban ban) => _names.Called(ban.Id) ?? _names.Name(ban.Id, ChatMessage.NameOf(ban.Name));

    /// <summary>A player's name as the chat and the commands have it, given them if they've had none; and that of one who has.</summary>
    public string Name(string id, string name) => _names.Name(id, ChatMessage.NameOf(name));
    public string? Called(string id) => _names.Called(id);

    /// <summary>Whether a connection is one put out, on its way to being closed.</summary>
    public bool Closing(long peer) => _closing.Contains(peer);

    public IReadOnlyList<string>? Whose(string name, bool unclear) => _names.Whose(name, unclear);

    public string? BansProblem => Bans.Problem is null ? null : $"{Bans.FileName} couldn't be read, so no one banned before is kept out. The log says why.";

    private static string Lasting(Ban ban) => ban.Until is { } until ? $"until {Bans.When(until)}" : "for good";

    public IReadOnlyList<string> BanLines => Banned.Select(b => $"{b.Name}: {b.About}").ToList();

    public IReadOnlyList<string> Kick(string id)
    {
        if (_known.Find(k => k.Id == id) is not { Peer: { } peer } known)
            return new[] { "They have left the game already." };
        PutOut(known, peer, null);
        return Array.Empty<string>();   // (everyone's told, the host too)
    }

    public IReadOnlyList<string> Ban(string id, TimeSpan? time)
    {
        if (_known.Find(k => k.Id == id) is not { } known)
            return new[] { "They haven't been in the game." };
        string? address = BanAddress.Bannable(known.Address, connections.OwnAddresses());
        var ban = Bans.Add(id, known.Name, time, address, out string? error, known.Key);
        Log($"{id} banned {Lasting(ban)}{(address is null ? "" : ", their address too")}");
        if (known.Peer is { } peer)
            PutOut(known, peer, ban);
        var said = new List<string>
        {
            $"{_names.Name(id, known.Name)} is banned {Lasting(ban)}.",
            address is not null ? "Their internet address is kept out too, for 7 days at most. As someone new, from another address, they could still join."
                : "Their address isn't kept out, as it's on your own network or not known. As someone new they could still join.",
        };
        if (connections.ChangeCode())
            said.Add("The game's code changes too, so they can't use it again: the new one follows.");
        if (connections.Door.Password is not null)
            said.Add($"They know the password: set another with /set password, or {AtPassword}.");
        AddUnsaved(said, error);
        return said;
    }

    public IReadOnlyList<string> Unban(string id)
    {
        var ban = Bans.All.FirstOrDefault(b => b.Id == id);
        if (!Bans.Remove(id, out string? error) || ban is null)
            return new[] { "They aren't banned any more." };
        string name = NameOf(ban);
        if (!_known.Any(k => k.Id == id))
            _names.Forget(id);
        Log($"{id} unbanned");
        // Their address may still be kept out with another player.
        var said = new List<string>
        {
            Bans.Holding(ban.Address) is { } other
                ? $"{name} isn't banned any more, but their internet address still is, with {NameOf(other)}'s ban, until {Bans.When(other.AddressUntil!.Value)}."
                : $"{name} may join again.",
        };
        AddUnsaved(said, error);
        return said;
    }

    private static void AddUnsaved(List<string> said, string? error)
    {
        if (error is not null)
            said.Add($"It couldn't be saved ({error}): it holds until you close the game.");
    }

    private void PutOut(Known known, long peer, Ban? ban)
    {
        Log($"{known.Id}: put out of the game by the host");
        Leave(peer);
        connections.Await(peer);   // (closed by its time at the latest)
        _closing.Add(peer);
        _putOut.Add(new PutOutGuest(peer, ban is not null, ban?.Until));
        chat.Tell($"{_names.Name(known.Id, known.Name)} was removed by the host.");
    }

    /// <summary>The guests put out since the last call, each to be told, and its connection then closed.</summary>
    public IReadOnlyList<PutOutGuest> TakePutOut()
    {
        var all = _putOut.ToList();
        _putOut.Clear();
        return all;
    }
}
