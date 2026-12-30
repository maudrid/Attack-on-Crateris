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
        /// <summary>Tells them from others of the same name, once there have been any (0 till then).</summary>
        public int Number { get; set; }
        public string Label => Labelled(Name, Number);
    }

    /// <summary>How many of those who have left a command can still name: the latest.</summary>
    public const int MostGone = 100;

    private readonly List<Known> _known = new();   // those who've left among them by when they last did
    private readonly Dictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);   // the last one given, by name
    private readonly List<PutOutGuest> _putOut = new();
    private readonly HashSet<long> _closing = new();   // the connections of those put out, till they've closed

    /// <inheritdoc/>
    public HostConnections Connections => _connections;

    private Bans Bans => _connections.Bans;

    // A player's in the game, or watching the intro first, on this connection.
    private void Meet(long peer, string id, string name)
    {
        Parted(peer);   // (whoever a game that isn't ours said it was before, on the same connection)
        name = ChatMessage.NameOf(name);
        var known = _known.Find(k => k.Id == id);
        if (known is null)
            _known.Add(known = new Known(id));
        known.Address = _connections.AddressOf(peer) ?? known.Address;
        known.Peer = peer;
        if (known.Name == name)
            return;
        // Under a new name: one that another has gives each of them a number, theirs from then on, so that what the
        // host has typed never comes to mean another. One that looks numbered gets one too, and so is no one else's.
        known.Name = name;
        known.Number = 0;
        var same = _known.Where(k => k != known && k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var other in same.Where(k => k.Number == 0))
            other.Number = NextNumber(other.Name);
        if (same.Count > 0 || _numbers.ContainsKey(name) || LooksNumbered(name))
            known.Number = NextNumber(name);
    }

    private int NextNumber(string name) => _numbers[name] = _numbers.GetValueOrDefault(name) + 1;

    private static string Labelled(string name, int number) => number == 0 ? name : $"{name} #{number}";

    private static bool LooksNumbered(string name) =>
        name.LastIndexOf(" #", StringComparison.Ordinal) is >= 0 and var at && at + 2 < name.Length && name.AsSpan(at + 2).IndexOfAnyExceptInRange('0', '9') < 0;

    // The connection isn't a player's any more; the longest gone is forgotten past so many.
    private void Parted(long peer)
    {
        if (_known.Find(k => k.Peer == peer) is not { } known)
            return;
        known.Peer = null;
        _known.Remove(known);
        _known.Add(known);
        if (_known.Count(k => k.Peer is null) <= MostGone)
            return;
        var oldest = _known.First(k => k.Peer is null);
        _known.Remove(oldest);
        if (!_known.Any(k => k.Name.Equals(oldest.Name, StringComparison.OrdinalIgnoreCase)))
            _numbers.Remove(oldest.Name);
    }

    public IReadOnlyList<NamedPlayer> Players(bool gone) =>
        _known.Where(k => k.Peer is not null).Concat(gone ? _known.Where(k => k.Peer is null).Reverse() : Array.Empty<Known>())
            .Select(k => new NamedPlayer(k.Label, k.Id, k.Peer is not { } peer ? "has left"
                : _watching.ContainsKey(peer) ? "watching the intro" : null)).ToList();

    public IReadOnlyList<NamedPlayer> Banned
    {
        get
        {
            var all = Bans.All.Select(b => (Ban: b, Name: ChatMessage.NameOf(b.Name))).ToList();
            var several = all.GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            return all.Select(b => new NamedPlayer(Labelled(b.Name, several.Contains(b.Name) || LooksNumbered(b.Name)
                ? numbers[b.Name] = numbers.GetValueOrDefault(b.Name) + 1 : 0), b.Ban.Id, Lasting(b.Ban))).ToList();
        }
    }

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
        string? address = BanAddress.Bannable(known.Address, _connections.OwnAddresses());
        var ban = Bans.Add(id, known.Name, time, address, out string? error);
        Logged?.Invoke($"{id} banned {Lasting(ban)}{(address is null ? "" : ", their address too")}");
        if (known.Peer is { } peer)
            PutOut(known, peer, ban);
        var said = new List<string>
        {
            $"{known.Label} is banned {Lasting(ban)}.",
            address is not null ? "Their internet address is kept out too, for 7 days at most. As someone new, from another address, they could still join."
                : "Their address isn't kept out, as it's on your own network or not known. As someone new they could still join.",
        };
        AddUnsaved(said, error);
        return said;
    }

    public IReadOnlyList<string> Unban(string id)
    {
        var ban = Bans.All.FirstOrDefault(b => b.Id == id);
        string name = Banned.FirstOrDefault(b => b.Id == id)?.Name ?? "They";
        if (!Bans.Remove(id, out string? error))
            return new[] { "They aren't banned any more." };
        Logged?.Invoke($"{id} unbanned");
        // Their address may still be kept out with another player.
        var said = new List<string>
        {
            Bans.Of("", ban?.Address) is var (other, _)
                ? $"{name} isn't banned any more, but their internet address still is, with {Banned.First(b => b.Id == other.Id).Name}'s ban, until {Bans.When(other.AddressUntil!.Value)}."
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
        Logged?.Invoke($"{known.Id}: put out of the game by the host");
        GuestLeft(peer);
        _connections.Await(peer);   // (closed by its time at the latest)
        _closing.Add(peer);
        _putOut.Add(new PutOutGuest(peer, ban is not null, ban?.Until));
        _chat.Tell($"{known.Label} was removed by the host.");
    }

    /// <summary>The guests put out since the last call, each to be told, and its connection then closed.</summary>
    public IReadOnlyList<PutOutGuest> TakePutOut()
    {
        var all = _putOut.ToList();
        _putOut.Clear();
        return all;
    }
}
