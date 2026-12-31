// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Net;

namespace Crateris.Core.Session;

/// <summary>
/// Who may come into what this program hosts: whether it has started, and its
/// password. The host screen sets both; they hold for those who join from
/// then on.
/// </summary>
public sealed class HostDoor
{
    /// <summary>How many wrong passwords an internet address may try, and within how many seconds. (Nothing's counted for all of them together: a stranger could then keep friends out.)</summary>
    public const int MostWrong = 10;
    public const double WrongFor = 600;

    private readonly Dictionary<string, (double Since, int Times)> _wrong = new();   // by address

    /// <summary>The time in seconds (tests set their own).</summary>
    public Func<double> Clock { get; set; } = () => Environment.TickCount64 / 1000.0;

    /// <summary>Whether players may join yet: not while the host screen is up for the first time.</summary>
    public bool Open { get; set; } = true;

    /// <summary>Whether the game is to be in its lobby service's list of open games, once players may join.</summary>
    public bool Advertised { get; set; }

    /// <summary>The password, or null for none.</summary>
    public GamePassword? Password { get; private set; }

    /// <summary>The lobby service the game's code is of, as text; empty without one.</summary>
    public string Service { get; set; } = "";

    /// <summary>Sets the password, or none for an empty word: whether that changed it.</summary>
    public bool Lock(string word)
    {
        word = word.Trim();
        if (word == (Password?.Word ?? ""))
            return false;
        Password = word.Length == 0 ? null : new GamePassword(word);
        return true;
    }

    /// <summary>Whether too many wrong ones came from an address (as the network says it) for another to be looked at.</summary>
    public bool Shut(string? address) =>
        _wrong.TryGetValue(BanAddress.Of(address) ?? "", out var tried) && Clock() - tried.Since < WrongFor && tried.Times >= MostWrong;

    /// <summary>Whether an answer is right; a wrong one is counted against its address.</summary>
    public bool Takes(GamePassword password, string answer, string number, string token, string who, string? address)
    {
        string from = BanAddress.Of(address) ?? "";
        if (password.Takes(answer, number, token, token.Length > 0 ? Service : "", who))
        {
            _wrong.Remove(from);
            return true;
        }
        double now = Clock();
        foreach (var (old, tried) in _wrong.ToList())
            if (now - tried.Since >= WrongFor)
                _wrong.Remove(old);
        _wrong[from] = _wrong.TryGetValue(from, out var before) ? before with { Times = before.Times + 1 } : (now, 1);
        return false;
    }
}
