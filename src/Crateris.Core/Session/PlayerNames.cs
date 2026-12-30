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
/// </summary>
public sealed class PlayerNames
{
    /// <summary>How many given names are kept, besides those that are someone's now: the latest.</summary>
    public const int MostKept = 1000;

    private const int MostHolders = 20;   // of one name noted: past two it's no one's anyhow

    // Every name given, and who has been called so: one of several is no one's any more, and each of them has a number.
    private readonly Dictionary<string, List<string>> _given = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _order = new();
    private readonly Dictionary<string, (string Name, string Called)> _now = new();

    /// <summary>What a player is called, or null for one who isn't among them.</summary>
    public string? Called(string id) => _now.TryGetValue(id, out var now) ? now.Called : null;

    /// <summary>Those who have been called this, as they're called now; null if no one has.</summary>
    public IReadOnlyList<string>? Whose(string name) =>
        _given.TryGetValue(name, out var ids) ? ids.Select(Called).OfType<string>().ToList() : null;

    /// <summary>A player of this name is among them: what they're called.</summary>
    public string Name(string id, string name)
    {
        if (_now.TryGetValue(id, out var now) && now.Name == name)
            return now.Called;
        string called = name;
        if (EndsLikeMore(name))
            called = Numbered(id, name);
        else if (!_given.TryGetValue(name, out var ids))
            Give(id, name);
        else if (ids.Count > 1 || ids[0] != id)
        {
            if (ids.Count == 1 && _now.TryGetValue(ids[0], out var other) && other.Called.Equals(name, StringComparison.OrdinalIgnoreCase))
                _now[ids[0]] = (other.Name, Numbered(ids[0], other.Name));
            if (!ids.Contains(id) && ids.Count < MostHolders)
                ids.Add(id);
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
            if (!_given.TryGetValue(called, out var ids))
                Give(id, called);
            else if (ids[0] != id)
                continue;
            return called;
        }
    }

    private void Give(string id, string called)
    {
        _given.Add(called, new List<string> { id });
        _order.Enqueue(called);
    }

    // The oldest go, but for what someone is called now, and the name itself of one who has a number.
    private void Trim()
    {
        for (int tries = _order.Count; tries > 0 && _order.Count > MostKept; --tries)
        {
            string name = _order.Dequeue();
            if (_given[name].Any(id => _now.TryGetValue(id, out var now)
                && (now.Called.Equals(name, StringComparison.OrdinalIgnoreCase) || now.Name.Equals(name, StringComparison.OrdinalIgnoreCase))))
                _order.Enqueue(name);
            else
                _given.Remove(name);
        }
    }
}
