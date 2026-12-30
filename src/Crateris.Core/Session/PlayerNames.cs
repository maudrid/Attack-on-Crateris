// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.


namespace Crateris.Core.Session;

/// <summary>
/// What the host's commands call each player (docs/plans/online-lobby.md,
/// "Kick and ban"): their name, and a number after it once another has been
/// called the same (<c>Bob #1</c>, <c>Bob #2</c>). A name once given means no
/// one else for as long as it's kept, so a whole name the host has typed
/// never comes to mean another player, whoever joins, leaves or is renamed.
/// (<c>/ban Bob 2h</c> is Bob's ban for two hours, though one is called "Bob 2h".)
/// </summary>
public sealed class PlayerNames
{
    /// <summary>How many given names are kept in all: the latest, those in use never dropped.</summary>
    public const int MostKept = 1000;

    private const int MostHolders = 20;   // of one name noted, but for those among them now: the latest

    // Every name given, and who has been called so: one of several is no one's any more, and each of them has a number.
    // One that ends as a number or a time is never given as it stands (it has no Owner), only noted; another's number may be one's own name too.
    private sealed record Given(string? Owner, List<string> Ids);

    private readonly Dictionary<string, Given> _given = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _order = new();
    private readonly Dictionary<string, (string Name, string Called)> _now = new();

    /// <summary>What a player is called, or null for one who isn't among them.</summary>
    public string? Called(string id) => _now.TryGetValue(id, out var now) ? now.Called : null;

    /// <summary>Those who have been called this, as they're called now; null if no one has.</summary>
    /// <param name="unclear">Those whose own name it is too, though they're only called by it with a number after it, as it ends as a number or a time (<c>Bob 2h</c>).</param>
    public IReadOnlyList<string>? Whose(string name, bool unclear = false) =>
        _given.TryGetValue(name, out var given) && (unclear || given.Owner is not null) ? given.Ids.Select(Called).OfType<string>().ToList() : null;

    /// <summary>A player of this name is among them: what they're called.</summary>
    public string Name(string id, string name)
    {
        if (_now.TryGetValue(id, out var now) && now.Name == name)
            return now.Called;
        string called = name;
        if (EndsLikeMore(name))
        {
            if (!_given.TryGetValue(name, out var noted))
                Give(id, name, unclear: true);
            else
                Hold(noted, id);
            called = Numbered(id, name);
        }
        else if (!_given.TryGetValue(name, out var given))
            Give(id, name);
        else if (given.Ids is var ids && (ids.Count > 1 || ids[0] != id))
        {
            if (ids.Count == 1 && _now.TryGetValue(ids[0], out var other) && other.Called.Equals(name, StringComparison.OrdinalIgnoreCase))
                _now[ids[0]] = (other.Name, Numbered(ids[0], other.Name));
            Hold(given, id);
            called = Numbered(id, name);
        }
        _now[id] = (name, called);
        Trim();
        return called;
    }

    /// <summary>A player isn't among them any more; what they were called still isn't anyone else's.</summary>
    public void Forget(string id) => _now.Remove(id);

    // A name that ends as another's number or as a ban's time would have "/ban Bob 2h" mean this player: it's always numbered.
    private static bool EndsLikeMore(string name) =>
        name.LastIndexOf(' ') is > 0 and var at
        && (name[at + 1] == '#' && at + 2 < name.Length && name.AsSpan(at + 2).IndexOfAnyExceptInRange('0', '9') < 0 || ChatCommands.IsTime(name[(at + 1)..]));

    private string Numbered(string id, string name)
    {
        for (int n = 1; ; ++n)
        {
            string called = $"{name} #{n}";
            if (!_given.TryGetValue(called, out var given))
                Give(id, called);
            else if (given.Owner != id)
                continue;
            return called;
        }
    }

    // (Whose it is stays noted, gone or not.)
    private void Hold(Given given, string id)
    {
        if (given.Ids.Contains(id))
            return;
        if (given.Ids.Count >= MostHolders && given.Ids.Find(i => i != given.Owner && !_now.ContainsKey(i)) is { } gone)
            given.Ids.Remove(gone);
        given.Ids.Add(id);
    }

    private void Give(string id, string called, bool unclear = false)
    {
        _given.Add(called, new(unclear ? null : id, new() { id }));
        _order.Enqueue(called);
    }

    // The oldest go, but for what someone is called now, and the name itself of one who has a number.
    private void Trim()
    {
        for (int tries = _order.Count; tries > 0 && _order.Count > MostKept; --tries)
        {
            string name = _order.Dequeue();
            if (_given[name].Ids.Any(id => _now.TryGetValue(id, out var now)
                && (now.Called.Equals(name, StringComparison.OrdinalIgnoreCase) || now.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
                _order.Enqueue(name);
            else
                _given.Remove(name);
        }
    }
}
