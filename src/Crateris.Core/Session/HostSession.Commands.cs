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
        public string? Key { get; set; }
        public long? Peer { get; set; }
    }

    /// <summary>How many of those who have left a command can still name: the latest.</summary>
    public const int MostGone = 100;

    private readonly List<Known> _known = new();   // those who've left among them by when they last did
    private readonly PlayerNames _names = new();   // theirs, and those of the players banned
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
        known.Key = _connections.KeyOf(peer) ?? known.Key;
        known.Peer = peer;
        known.Name = name;
        _names.Name(id, name);
    }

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
        if (Bans.All.All(b => b.Id != oldest.Id))
            _names.Forget(oldest.Id);
    }

    public IReadOnlyList<NamedPlayer> Players(bool gone) =>
        _known.Where(k => k.Peer is not null).Concat(gone ? _known.Where(k => k.Peer is null).Reverse() : Array.Empty<Known>())
            .Select(k => new NamedPlayer(_names.Name(k.Id, k.Name), k.Id, k.Peer is not { } peer ? "has left"
                : _watching.ContainsKey(peer) ? "watching the intro" : null)).ToList();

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

    public IReadOnlyList<string>? Called(string name, bool unclear) => _names.Whose(name, unclear);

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
        var ban = Bans.Add(id, known.Name, time, address, out string? error, known.Key);
        Logged?.Invoke($"{id} banned {Lasting(ban)}{(address is null ? "" : ", their address too")}");
        if (known.Peer is { } peer)
            PutOut(known, peer, ban);
        var said = new List<string>
        {
            $"{_names.Name(id, known.Name)} is banned {Lasting(ban)}.",
            address is not null ? "Their internet address is kept out too, for 7 days at most. As someone new, from another address, they could still join."
                : "Their address isn't kept out, as it's on your own network or not known. As someone new they could still join.",
        };
        if (_connections.ChangeCode())
            said.Add("The game's code changes too, so they can't use it again: the new one follows.");
        if (_connections.Door.Password is not null)
            said.Add("They know the password: set another in the game menu, Settings, Hosting.");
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
        Logged?.Invoke($"{id} unbanned");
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

    // ------------------------------------------------------------ ships asked for

    /// <summary>How long someone who asked for a ship counts as asking still, their game trying again meanwhile; and how often the host's told of them, in seconds.</summary>
    public const double AsksFor = 90, ToldEvery = 300;

    /// <summary>The most who are kept as asking for one ship; the host is told once that there are more.</summary>
    public const int MostAsking = 5;

    // Someone who says they're a player whose ship waits, but with another key than the ship's (or the ship has none yet).
    private sealed class Asker
    {
        public required string Id { get; init; }
        public required string Sign { get; init; }   // their key's (PlayerKey.SignOf)
        public double Heard { get; set; }
        public double Told { get; set; } = double.NegativeInfinity;
    }

    private readonly List<Asker> _askers = new();
    private readonly Dictionary<string, string> _allowed = new();   // the signs of the keys the host has let ships to, by player id, whatever save is loaded
    private readonly Dictionary<string, double> _crowds = new();     // when the host was told that too many ask for a ship, by player id

    // The refusal of someone whose key isn't their ship's, the host asked about them; null for one with no ship, or theirs.
    private Protocol.Welcome? RefuseShip(long peer, string id, string key)
    {
        if (World.Find(id) is not { IsHost: false } player || player.Key == key)
            return null;
        Protocol.Welcome Refuse(JoinResult why) => new(why, "", World.Settings.InputDelayFrames, Protocol.Describe(why), Game);
        if (player.Present)
        {
            Logged?.Invoke($"Peer {peer}: refused, {id} is playing, with another key");
            return Refuse(JoinResult.AlreadyPresent);   // (nor is their connection let go for this one, if it's silent)
        }
        string sign = PlayerKey.SignOf(key);
        string? let = _allowed.GetValueOrDefault(id);
        if (let == sign)
            return null;
        // Whoever knows a player's id can ask for their ship. So the host's yes is always for a sign, which the player's own
        // screen shows them, and never for whoever happens to be asking.
        double now = _connections.Clock();
        _askers.RemoveAll(a => now - a.Heard >= AsksFor);
        int others = _askers.Count(a => a.Id == id && a.Sign != sign);
        var asker = _askers.Find(a => a.Id == id && a.Sign == sign);
        if (asker is null && others < MostAsking)
            _askers.Add(asker = new Asker { Id = id, Sign = sign });
        Logged?.Invoke($"Peer {peer}: {id}'s ship waits, but {(player.Key is null ? "has no key yet" : "has another key")}: the host's asked about {sign}");
        string name = _names.Name(id, ChatMessage.NameOf(player.Name));
        if (asker is null)
        {
            if (now - _crowds.GetValueOrDefault(id, double.NegativeInfinity) >= ToldEvery)
            {
                _crowds[id] = now;
                _asked.Enqueue($"Still more want {name}'s ship. Whichever sign their own screen shows can be given: /allow NAME SIGN.");
            }
        }
        else
        {
            asker.Heard = now;
            if (now - asker.Told >= ToldEvery)
            {
                asker.Told = now;
                // (Two notices: with a long name one would be cut, and what's to be typed is at its end.)
                _asked.Enqueue($"Someone{(others > 0 || let is not null ? " else" : "")} wants {name}'s ship"
                    + (let is not null ? $". You've let the one with the sign {let} have it." : player.Key is null ? ", which this save doesn't yet know them by." : ", from another computer than before."));
                _asked.Enqueue($"If their own screen shows {sign}, /allow {name} {sign} lets them have it{(let is null ? "" : " instead")}.");
            }
        }
        return Refuse(JoinResult.AsksHost) with { Message = $"{Protocol.Describe(JoinResult.AsksHost)} Your sign: {sign}" };
    }

    private readonly Queue<string> _asked = new();

    /// <summary>What the host's to be told of those who ask for a ship, since the last call.</summary>
    public IReadOnlyList<string> TakeAsked()
    {
        var all = _asked.ToList();
        _asked.Clear();
        return all;
    }

    private IEnumerable<Asker> AskingNow => _askers.Where(a => _connections.Clock() - a.Heard < AsksFor);

    private string OwnerOf(string id) => _names.Name(id, ChatMessage.NameOf(World.Find(id)?.Name ?? id));

    public IReadOnlyList<NamedPlayer> Asking => AskingNow.GroupBy(a => a.Id)
        .Select(ship => new NamedPlayer(OwnerOf(ship.Key), ship.Key, ship.Count() == 1 ? "asks for their ship" : $"{ship.Count()} ask for their ship")).ToList();

    public IReadOnlyList<string> Signs(string id) => AskingNow.Where(a => a.Id == id).Select(a => a.Sign).ToList();

    public IReadOnlyList<string> Allow(string id, string? sign)
    {
        string name = OwnerOf(id);
        var asking = Signs(id);
        if (sign is null)
        {
            var said = asking.Select(s => $"/allow {name} {s}").Prepend("Which sign does their own screen show?").ToList();
            if (asking.Count >= MostAsking)
                said.Add("If it shows another, that one can be given too.");
            return said;
        }
        if (!asking.Contains(sign) && AskingNow.FirstOrDefault(a => a.Sign == sign) is { } other)
            return new[] { $"The one with that sign asks for {OwnerOf(other.Id)}'s ship, not this one." };
        _allowed[id] = sign;
        Logged?.Invoke($"{id}'s ship let to {sign}");
        return new[] { _askers.RemoveAll(a => a.Id == id && a.Sign == sign) > 0 ? $"{name} may have their ship. They're in in a moment."
            : $"No one with the sign {sign} asks for {name}'s ship just now. They may have it when they do." };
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
        _chat.Tell($"{_names.Name(known.Id, known.Name)} was removed by the host.");
    }

    /// <summary>The guests put out since the last call, each to be told, and its connection then closed.</summary>
    public IReadOnlyList<PutOutGuest> TakePutOut()
    {
        var all = _putOut.ToList();
        _putOut.Clear();
        return all;
    }
}
