// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System;
using System.Collections.Generic;
using System.Linq;
using Crateris.Core.Session;
using Crateris.Core.World;

namespace Crateris.Presentation;

/// <summary>A line of the chat as drawn: its text, how many characters at its start are the writer's name (0 for none), and whether it's of the line being typed.</summary>
public sealed record ChatLine(string Text, int Name = 0, bool Typed = false);

/// <summary>
/// The chat's lines (docs/plans/chat.md): each message after its writer's
/// name, wrapped as the message strip's texts are, and under them the line
/// being typed, its cursor in it.
/// </summary>
public static class ChatLayout
{
    /// <summary>The most lines the messages take, with the line closed and with it open: the oldest lines are left out.</summary>
    public const int MostLines = 8, MostLinesOpen = 16;

    /// <summary>What the line being typed starts with, and its cursor.</summary>
    public const string Prompt = "Say:", Cursor = "|";

    /// <param name="messages">The messages shown, oldest first (<see cref="PlayerChat.Shown"/>).</param>
    /// <param name="entry">The line being typed, or null.</param>
    /// <param name="fits">Whether a line is no wider than the chat's place.</param>
    public static IReadOnlyList<ChatLine> Of(IEnumerable<ChatMessage> messages, TextEntry? entry, Func<string, bool> fits)
    {
        var lines = messages.SelectMany(m => Named(m.From + ":", m.Text, typed: false, fits)).TakeLast(entry is null ? MostLines : MostLinesOpen);
        if (entry is null)
            return lines.ToList();
        var typed = entry.Text.EnumerateRunes().Select(r => r.ToString()).ToList();
        typed.Insert(entry.Cursor, Cursor);
        return lines.Concat(Named(Prompt, string.Concat(typed), typed: true, fits)).ToList();
    }

    // A name and what's said, wrapped; the name marked if it's whole on the first line (a very long one may be broken).
    private static IEnumerable<ChatLine> Named(string name, string text, bool typed, Func<string, bool> fits) =>
        GivingScreen.Wrap(name + " " + text, int.MaxValue, fits)
            .Select((l, i) => new ChatLine(l, i == 0 && l.StartsWith(name, StringComparison.Ordinal) ? name.Length : 0, typed));
}
