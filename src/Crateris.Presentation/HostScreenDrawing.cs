// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Content;
using Crateris.Core.Session;
using Crateris.Core.Systems;

namespace Crateris.Presentation;

/// <summary>
/// The host screen (<see cref="HostScreen"/>) in the look of the join screen
/// (<see cref="JoinScreenDrawing"/>): the shadowed box in the screen's
/// middle, as high as it needs; the title and Play in StarConFont;
/// the lines in PlayerFont, their labels at the left and what's said there
/// beside them, on as many lines as it takes, the password's last, typed in
/// as the join screen's lines are; the one with the light in the highlight
/// colour; under Play what's to be known besides.
/// </summary>
public sealed class HostScreenDrawing(UqmFont player, UqmFont starCon)
{
    /// <summary>The box's width, what's left free at its sides, where a line's words start from its label's, and a line's height.</summary>
    public const int Width = 284, Side = 10, ValueX = 92, LineHeight = 11;

    /// <summary>The screen as it stands (with a service whose address takes most of it, without the last of what's to be known besides).</summary>
    public DrawnMenu Dialog(HostScreen screen)
    {
        var notes = screen.Notes();
        var drawn = Dialog(screen, notes);
        for (int n = notes.Count - 1; n >= 0 && drawn.Rects[^1].Y < 4; --n)
            drawn = Dialog(screen, notes.Take(n));
        return drawn;
    }

    private DrawnMenu Dialog(HostScreen screen, IEnumerable<string> notes)
    {
        var texts = new List<(UqmFont Font, string Text, int X, int Y, TextAlign Align, Rgb Color)>();
        int password = 0;
        int left = (UqmCanvas.ScreenWidth - Width) / 2 + Side, room = Width - 2 * Side, y = 0;   // (from the first baseline, the box being put round them after)
        void Middle(string text, Rgb color) => texts.Add((starCon, text, UqmCanvas.ScreenWidth / 2, y, TextAlign.Center, color));
        Middle(HostScreen.Title.ToUpperInvariant(), OrbitScreenText.ConfirmText);
        y += LineHeight + 3;
        foreach (var (label, values) in screen.Rows())
        {
            texts.Add((player, label, left, y, TextAlign.Left, OrbitScreenText.ConfirmText));
            foreach (var line in values.SelectMany(v => Wrapped(player, v, room - ValueX)))
            {
                texts.Add((player, line, left + ValueX, y, TextAlign.Left, label == HostScreen.CodeLabel ? MainMenuDrawing.White : OrbitScreenText.ConfirmText));
                y += LineHeight;
            }
            y += 2;
        }
        y += 2;
        if (screen.ServerProblem is null)
        {
            var color = screen.Focus == HostWidget.Password ? OrbitScreenText.ConfirmHighlight : OrbitScreenText.ConfirmText;
            texts.Add((player, HostScreen.PasswordLabel, left, y, TextAlign.Left, color));
            if (screen.Entry is null)
                texts.Add((player, JoinScreenDrawing.Fitting(player, screen.PasswordText, room - ValueX), left + ValueX, y, TextAlign.Left, color));
            password = y;
            y += LineHeight + 3;
        }
        Middle(screen.Button.ToUpperInvariant(), screen.Focus == HostWidget.Play ? OrbitScreenText.ConfirmHighlight : OrbitScreenText.ConfirmText);
        foreach (var note in notes)
        {
            y += 5;
            foreach (var line in Wrapped(player, note, room))
                texts.Add((player, line, left, y += LineHeight, TextAlign.Left, OrbitScreenText.ConfirmText));
        }
        int height = y + 16 + 10, top = (UqmCanvas.ScreenHeight - height) / 2;
        var rects = OrbitScreenText.ShadowedBox((UqmCanvas.ScreenWidth - Width) / 2, top, Width, height, OrbitScreenText.ShadowBoxBackground, OrbitScreenText.ShadowBoxDark, OrbitScreenText.ShadowBoxMedium);
        var drawn = texts.Select(t => new DrawnText(t.Font, t.Font.Layout(t.Text, t.X, top + 16 + t.Y, t.Align), t.Color)).ToList();
        if (screen.Entry is { } entry)
            JoinScreenDrawing.Editing(player, entry, left + ValueX, top + 16 + password, room - ValueX, rects, drawn);
        return new DrawnMenu(rects, drawn);
    }

    /// <summary>A text on lines of so many pixels, broken at its spaces, or within a word too long for one.</summary>
    public static IReadOnlyList<string> Wrapped(UqmFont font, string text, int width)
    {
        var lines = new List<string>();
        string line = "";
        bool Fits(string s) => font.TextRectDeltas(s).Width <= width;
        foreach (var given in text.Split(' '))
        {
            string word = given;
            if (line.Length > 0 && Fits($"{line} {word}"))
            {
                line += $" {word}";
                continue;
            }
            if (line.Length > 0)
                lines.Add(line);
            while (!Fits(word))
            {
                int n = word.Length - 1;
                while (n > 1 && !Fits(word[..n]))
                    --n;
                lines.Add(word[..n]);
                word = word[n..];
            }
            line = word;
        }
        lines.Add(line);
        return lines;
    }
}
