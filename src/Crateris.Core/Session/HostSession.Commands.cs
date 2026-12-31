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

/// <summary>
/// The host's commands in a story game (docs/plans/online-lobby.md, "Kick
/// and ban"): players put out and kept out (<see cref="HostRoster"/>), out of
/// a battle and their ship waiting for them; and ships let to who asks for them.
/// </summary>
public sealed partial class HostSession : ICommandHost
{
    private readonly HostRoster _roster;

    /// <inheritdoc/>
    public HostConnections Connections => _connections;

    public IReadOnlyList<NamedPlayer> Players(bool gone) => _roster.Players(gone);
    public IReadOnlyList<NamedPlayer> Banned => _roster.Banned;
    public IReadOnlyList<string>? Called(string name, bool unclear) => _roster.Whose(name, unclear);
    public string? BansProblem => _roster.BansProblem;
    public IReadOnlyList<string> BanLines => _roster.BanLines;
    public IReadOnlyList<string> Kick(string id) => _roster.Kick(id);
    public IReadOnlyList<string> Ban(string id, TimeSpan? time) => _roster.Ban(id, time);
    public IReadOnlyList<string> Unban(string id) => _roster.Unban(id);
    public IReadOnlyList<PutOutGuest> TakePutOut() => _roster.TakePutOut();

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
        string name = _roster.Name(id, player.Name);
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

    private string OwnerOf(string id) => _roster.Name(id, World.Find(id)?.Name ?? id);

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
}
