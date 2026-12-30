// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

namespace Crateris.Core.Session;

/// <summary>A guest the host has put out, to be told so before its connection closes: for good or until <paramref name="Until"/> if <paramref name="Banned"/>.</summary>
public sealed record PutOutGuest(long Peer, bool Banned, DateTimeOffset? Until);

/// <summary>
/// What the host's commands do to a story game (docs/plans/online-lobby.md,
/// "Kick and ban"): players put out and kept out. A player put out leaves as
/// one whose connection closed: out of a battle, their ship waiting for them.
/// </summary>
public sealed partial class HostSession : ICommandHost
{
    // Everyone who has been in the game since hosting began, by when they first came, a save loaded in the session or
    // not: the name and the address they had last, and their connection while they have one.
    private sealed class Known(string id)
    {
        public string Id { get; } = id;
        public string Name { get; set; } = "";
        public string? Address { get; set; }
        public long? Peer { get; set; }
    }

    private readonly List<Known> _known = new();
    private readonly List<PutOutGuest> _putOut = new();
    private readonly HashSet<long> _closing = new();   // the connections of those put out, till they've closed

    /// <inheritdoc/>
    public HostConnections Connections => _connections;

    private Bans Bans => _connections.Bans;

    // A player's in the game, or watching the intro first, on this connection.
    private void Meet(long peer, string id, string name)
    {
        if (_known.Find(k => k.Id == id) is not { } known)
            _known.Add(known = new Known(id));
        known.Name = ChatMessage.NameOf(name);
        known.Address = _connections.AddressOf(peer) ?? known.Address;
        known.Peer = peer;
    }

    // Names as a command has them: those that more than one has, but for capitals, each with a number, in the order given.
    private static IReadOnlyList<string> Numbered(IReadOnlyList<string> names)
    {
        var all = names.ToList();
        for (int i = 0; i < all.Count; ++i)
        {
            if (names.Count(n => n.Equals(names[i], StringComparison.OrdinalIgnoreCase)) < 2)
                continue;
            int number = 1 + names.Take(i).Count(n => n.Equals(names[i], StringComparison.OrdinalIgnoreCase));
            string numbered;
            do   // (past one who calls themselves "Bob #1")
                numbered = $"{names[i]} #{number++}";
            while (all.Contains(numbered, StringComparer.OrdinalIgnoreCase));
            all[i] = numbered;
        }
        return all;
    }

    public IReadOnlyList<NamedPlayer> Players(bool gone)
    {
        // (Numbered among all of them, so a number stays whose it is as others leave.)
        var names = Numbered(_known.Select(k => k.Name).ToList());
        return _known.Zip(names).Where(p => gone || p.First.Peer is not null).OrderBy(p => p.First.Peer is null)
            .Select(p => new NamedPlayer(p.Second, p.First.Id, p.First.Peer is not { } peer ? "has left"
                : _watching.ContainsKey(peer) ? "watching the intro" : null)).ToList();
    }

    public IReadOnlyList<NamedPlayer> Banned
    {
        get
        {
            var all = Bans.All;
            return all.Zip(Numbered(all.Select(b => ChatMessage.NameOf(b.Name)).ToList()))
                .Select(b => new NamedPlayer(b.Second, b.First.Id, Lasting(b.First))).ToList();
        }
    }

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
        string? address = BanAddress.Bannable(known.Address, _connections.OwnAddresses());
        var ban = Bans.Add(id, known.Name, time, address, out string? error);
        Logged?.Invoke($"{id} banned {Lasting(ban)}{(address is null ? "" : ", their address too")}");
        if (known.Peer is { } peer)
            PutOut(known, peer, ban);
        var said = new List<string>
        {
            $"{known.Name} is banned {Lasting(ban)}.",
            address is not null ? "Their internet address is kept out too, for 7 days at most. As someone new, from another address, they could still join."
                : "Their address isn't kept out, as it's on your own network or not known. As someone new they could still join.",
        };
        AddUnsaved(said, error);
        return said;
    }

    public IReadOnlyList<string> Unban(string id)
    {
        string name = Bans.All.FirstOrDefault(b => b.Id == id) is { } ban ? ChatMessage.NameOf(ban.Name) : "They";
        if (!Bans.Remove(id, out string? error))
            return new[] { "They aren't banned any more." };
        Logged?.Invoke($"{id} unbanned");
        var said = new List<string> { $"{name} may join again." };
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
        Logged?.Invoke($"{known.Id}: put out of the game by the host");
        GuestLeft(peer);
        _connections.Await(peer);   // (closed by its time at the latest)
        _closing.Add(peer);
        _putOut.Add(new PutOutGuest(peer, ban is not null, ban?.Until));
        _chat.Tell($"{known.Name} was removed by the host.");
    }

    /// <summary>The guests put out since the last call, each to be told, and its connection then closed.</summary>
    public IReadOnlyList<PutOutGuest> TakePutOut()
    {
        var all = _putOut.ToList();
        _putOut.Clear();
        return all;
    }
}
