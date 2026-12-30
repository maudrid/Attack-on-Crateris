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

/// <summary>
/// A line of the chat as drawn: its text, how many characters at its start
/// are the writer's name (0 for none), and whether it's of the line being
/// typed. <paramref name="Inks"/>: how each of its characters is drawn
/// (<see cref="ChatInk"/>), where not all are as usual; else empty.
/// </summary>
public sealed record ChatLine(string Text, int Name = 0, bool Typed = false, string Inks = "");

/// <summary>How a character of a <see cref="ChatLine"/> is drawn.</summary>
public static class ChatInk
{
    /// <summary>As usual; dimmed (what's still to come, what a choice is); one that can't be right; the lit choice.</summary>
    public const char Usual = ' ', Dim = 'd', Wrong = 'w', Lit = 'l';
}

/// <summary>
/// The chat's lines (docs/plans/chat.md): each message after its writer's
/// name, wrapped as the message strip's texts are, and under them the line
/// being typed, its cursor in it. While that's a command, what completes it
/// (<see cref="PlayerChat.Look"/>) is between them, a choice a line, the lit
/// one marked; what's still to come follows the cursor, dimmed.
/// </summary>
public static class ChatLayout
{
    /// <summary>The most lines the messages take, with the line closed and with it open: the oldest lines are left out.</summary>
    public const int MostLines = 8, MostLinesOpen = 16;

    /// <summary>What the line being typed starts with, and its cursor.</summary>
    public const string Prompt = "Say:", Cursor = "|";

    /// <summary>The most choices that show at once: the others come as the light moves on.</summary>
    public const int MostChoices = 8;

    /// <summary>What the lit choice's line starts with, and the others'.</summary>
    public const string LitMark = "> ", Unlit = "  ";

    /// <summary>The chat as it stands.</summary>
    public static IReadOnlyList<ChatLine> Of(PlayerChat chat, Func<string, bool> fits)
    {
        var look = chat.Look;
        return Of(chat.Shown, chat.Entry, fits, look, chat.Lit(look));
    }

    /// <param name="messages">The messages shown, oldest first (<see cref="PlayerChat.Shown"/>).</param>
    /// <param name="entry">The line being typed, or null.</param>
    /// <param name="fits">Whether a line is no wider than the chat's place.</param>
    /// <param name="look">What completes a command being typed, or null.</param>
    /// <param name="lit">The lit one of its choices.</param>
    public static IReadOnlyList<ChatLine> Of(IEnumerable<ChatMessage> messages, TextEntry? entry, Func<string, bool> fits, CommandLook? look = null, int lit = -1)
    {
        look ??= CommandLook.Nothing;
        var choices = entry is null ? new List<ChatLine>() : Choices(look.Choices, lit, fits);
        var lines = messages.SelectMany(m => m.IsNotice ? Plain(m.Text, fits) : Named(m.From + ":", m.Text, typed: false, fits))
            .TakeLast(entry is null ? MostLines : MostLinesOpen - choices.Count).Concat(choices);
        if (entry is null)
            return lines.ToList();
        var typed = entry.Text.EnumerateRunes().Select(r => r.ToString()).ToList();
        typed.Insert(entry.Cursor, Cursor);
        if (look.Hint.Length == 0 && look.Wrong is null)
            return lines.Concat(Named(Prompt, string.Concat(typed), typed: true, fits)).ToList();
        // The cursor's at the end (PlayerChat.Look): what's typed, the cursor, what's to come.
        string text = entry.Text, start = Prompt + " ";
        int wrong = look.Wrong ?? text.Length;
        string inks = new string(ChatInk.Usual, start.Length + wrong) + new string(ChatInk.Wrong, text.Length - wrong)
            + ChatInk.Usual + new string(ChatInk.Dim, look.Hint.Length);
        return lines.Concat(Inked(start + text + Cursor + look.Hint, inks, fits)).ToList();
    }

    // The choices around the lit one, a line each: what it is left out if it doesn't fit, then a long one cut.
    private static List<ChatLine> Choices(IReadOnlyList<CommandChoice> all, int lit, Func<string, bool> fits)
    {
        int from = Math.Clamp(lit - MostChoices / 2, 0, Math.Max(0, all.Count - MostChoices));
        var lines = new List<ChatLine>();
        for (int i = from; i < all.Count && i < from + MostChoices; ++i)
        {
            string text = (i == lit ? LitMark : Unlit) + all[i].Text;
            string about = all[i].About is { Length: > 0 } a && fits(text + "  " + a) ? "  " + a : "";
            while (!fits(text) && text.Length > LitMark.Length + 1)
                text = text[..^(char.IsLowSurrogate(text[^1]) ? 2 : 1)];
            lines.Add(new ChatLine(text + about, 0, false, new string(i == lit ? ChatInk.Lit : ChatInk.Usual, text.Length) + new string(ChatInk.Dim, about.Length)));
        }
        if (all.Count > MostChoices)
            lines.Add(new ChatLine($"{Unlit}({lit + 1} of {all.Count})", 0, false, new string(ChatInk.Dim, $"{Unlit}({lit + 1} of {all.Count})".Length)));
        return lines;
    }

    private static IEnumerable<ChatLine> Plain(string text, Func<string, bool> fits) =>
        GivingScreen.Wrap(text, int.MaxValue, fits).Select(l => new ChatLine(l));

    // The line being typed, wrapped, each character with its ink: wrapping only leaves out spaces.
    private static IEnumerable<ChatLine> Inked(string text, string inks, Func<string, bool> fits)
    {
        int at = 0, line = 0;
        foreach (string wrapped in GivingScreen.Wrap(text, int.MaxValue, fits))
        {
            var ink = new System.Text.StringBuilder();
            foreach (char c in wrapped)
            {
                if (c != ' ')
                    while (at < text.Length && text[at] == ' ')
                        ++at;
                ink.Append(c == ' ' || at >= inks.Length ? ChatInk.Usual : inks[at++]);
            }
            yield return new ChatLine(wrapped, line++ == 0 && wrapped.StartsWith(Prompt, StringComparison.Ordinal) ? Prompt.Length : 0, true, ink.ToString());
        }
    }

    // A name and what's said, wrapped; the name marked if it's whole on the first line (a very long one may be broken).
    private static IEnumerable<ChatLine> Named(string name, string text, bool typed, Func<string, bool> fits) =>
        GivingScreen.Wrap(name + " " + text, int.MaxValue, fits)
            .Select((l, i) => new ChatLine(l, i == 0 && l.StartsWith(name, StringComparison.Ordinal) ? name.Length : 0, typed));
}
