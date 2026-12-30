// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;
using System.Text;

namespace Crateris.Core.Session;

/// <summary>
/// Something a player wrote to everyone in the game (docs/plans/chat.md), as
/// the host sends it on: who wrote it (their player id, and their name as
/// the host has it) and the text, cleaned (<see cref="Clean"/>). One with no
/// writer (<see cref="Notice"/>) is the game's own: a player removed, a command's answer.
/// </summary>
public sealed record ChatMessage(string FromId, string From, string Text)
{
    /// <summary>The most characters (code points) a message has.</summary>
    public const int MostChars = 200;

    /// <summary>The most characters a writer's name has in the chat: what a player's name may have (<see cref="Net.Protocol.MostNameChars"/>).</summary>
    public const int MostNameChars = Net.Protocol.MostNameChars;

    /// <summary>A line of the game's own, with no writer (a player's id is never empty).</summary>
    public static ChatMessage Notice(string text) => new("", "", text);

    /// <summary>Whether it's the game's own (<see cref="Notice"/>).</summary>
    public bool IsNotice => FromId.Length == 0;

    /// <summary>A player's name as the chat shows it: cleaned, one with nothing in it "?".</summary>
    public static string NameOf(string? name) => Clean(name, MostNameChars) ?? "?";

    /// <summary>The message with its text and its writer's name cleaned (<see cref="NameOf"/>); null if the text has nothing to say.</summary>
    public ChatMessage? Cleaned() =>
        Clean(Text) is { } text ? this with { From = IsNotice ? "" : NameOf(From), Text = text } : null;

    // The zero-width joiner and non-joiner: format characters some scripts and emoji are written with.
    private const int NonJoiner = 0x200C, Joiner = 0x200D;

    /// <summary>
    /// A text as a message has it, whoever sent it: one line of at most
    /// <paramref name="most"/> characters, each run of spaces, line breaks and
    /// control characters one space and none at the ends; format characters
    /// (those that turn a line's direction round among them) but the two
    /// joiners, and private and unassigned ones, left out. Null if nothing is
    /// left to say.
    /// </summary>
    public static string? Clean(string? text, int most = MostChars)
    {
        var clean = new StringBuilder();
        int count = 0;
        bool space = false, said = false;
        foreach (var ch in (text ?? "").EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(ch);
            if (Rune.IsWhiteSpace(ch) || category == UnicodeCategory.Control)
            {
                space = count > 0;
                continue;
            }
            bool joiner = ch.Value is Joiner or NonJoiner;
            if (category is UnicodeCategory.Format && !joiner
                    || category is UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate)
                continue;
            if (count + (space ? 2 : 1) > most)
                break;
            if (space)
            {
                clean.Append(' ');
                ++count;
                space = false;
            }
            clean.Append(ch.ToString());
            ++count;
            said |= !joiner;
        }
        return said ? clean.ToString() : null;
    }
}

/// <summary>
/// How often messages may go: <paramref name="burst"/> at once, and then
/// <paramref name="perSecond"/> a second (each one that goes is owed back in time).
/// </summary>
public sealed class ChatRate(int burst, double perSecond)
{
    private double _left = burst;
    private double _at = double.NegativeInfinity;

    /// <summary>Whether one may go now (<paramref name="now"/> in seconds, by any clock that only goes on), counted if so.</summary>
    public bool Take(double now)
    {
        if (now > _at)
        {
            _left = double.IsNegativeInfinity(_at) ? burst : Math.Min(burst, _left + (now - _at) * perSecond);
            _at = now;
        }
        if (_left < 1)
            return false;
        --_left;
        return true;
    }
}
