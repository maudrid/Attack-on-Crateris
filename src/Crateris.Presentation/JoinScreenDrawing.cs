// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
// Follows The Ur-Quan Masters 0.8.0 (src/uqm/cnctdlg.c DrawConnectDialog,
// MCD_DrawMenuScreen, MCD_DrawButton and MCD_DrawTextEntry), Copyright
// Michael Martin 2006 and the UQM contributors.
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
/// The join screen (stage 6a item 6) as UQM draws its netplay connect
/// dialog (cnctdlg.c), in the 320 by 240 screen's pixels: the shadowed box,
/// MCD_WIDTH by MCD_HEIGHT in the screen's middle; its lines from 10 in and
/// 18 down, 16 apart (each a line of 8 and 8 between); a text entry's
/// category at the left in PlayerFont and its text centred on the screen,
/// both lit while it has the focus; being typed in, the text left at 90 in
/// on a lit box with the cursor in white, as MCD_DrawTextEntry has it, but
/// that a text too long for its box scrolls with the cursor, and otherwise
/// shows its start (UQM's runs over); a
/// button's name centred in StarConFont, lit with the focus. The words
/// are the game strings UQM's dialog uses, but "Code or address", which
/// takes a code too, and "Name", the port's lines.
/// A popup over it (a problem, "Connecting to ...", a refusal) is the main
/// menu's (<see cref="MainMenuDrawing.Popup"/>), but the password's
/// (<see cref="PasswordBox"/>).
/// </summary>
public sealed class JoinScreenDrawing
{
    /// <summary>MCD_WIDTH and MCD_HEIGHT.</summary>
    public const int Width = 260, Height = 110;

    /// <summary>The box's corner (in the screen's middle).</summary>
    public const int BoxX = (UqmCanvas.ScreenWidth - Width) >> 1, BoxY = (UqmCanvas.ScreenHeight - Height) >> 1;

    /// <summary>Widget_HeightOneLine, and the 8 MCD_DrawMenuScreen leaves between lines.</summary>
    public const int LineHeight = 8, LineGap = 8;

    /// <summary>A text entry's text being typed in starts this far right of the line's left (x + 90).</summary>
    public const int EditX = 90;

    /// <summary>BOX_VERT_OFFSET.</summary>
    private const int BoxVertOffset = 2;

    /// <summary>The game strings' numbers of UQM's words, from NETMELEE_STRING_BASE: Connect, Cancel, Port.</summary>
    public const int ConnectString = 19, CancelString = 21, PortString = 23;

    /// <summary>MENU_CURSOR_COLOR (WHITE_COLOR).</summary>
    public static readonly Rgb Cursor = Rgb.From15(0x1F, 0x1F, 0x1F);

    private readonly Func<int, string>? _gameString;

    /// <param name="player">PlayerFont (font.player): the text entries'.</param>
    /// <param name="starCon">StarConFont: the buttons'.</param>
    /// <param name="gameString">GAME_STRING, for UQM's words (none: the port's copies of them, <see cref="JoinScreen"/>'s).</param>
    public JoinScreenDrawing(UqmFont player, UqmFont starCon, Func<int, string>? gameString = null) =>
        (Player, StarCon, _gameString) = (player, starCon, gameString);

    public UqmFont Player { get; }
    public UqmFont StarCon { get; }

    /// <summary>A line's words: UQM's game string for its three, the port's "Code or address" and "Name".</summary>
    public string Label(JoinWidget widget) => _gameString is { } gs && widget switch
    {
        JoinWidget.Port => (int?)PortString,
        JoinWidget.Connect => ConnectString,
        JoinWidget.Cancel => CancelString,
        _ => null,
    } is int n ? gs(GameStrings.NetMeleeBase + n) : JoinScreen.Label(widget);

    /// <summary>A line's baseline (MCD_DrawMenuScreen: from the menu's y, 10 in, plus 8, then a line and a gap each).</summary>
    public static int LineY(JoinWidget widget) => BoxY + 10 + LineGap + (int)widget * (LineHeight + LineGap);

    /// <summary>The dialog as it stands: the box, then each line (DrawConnectDialog).</summary>
    public DrawnMenu Dialog(JoinScreen screen)
    {
        var rects = OrbitScreenText.ShadowedBox(BoxX, BoxY, Width, Height, OrbitScreenText.ShadowBoxBackground,
            OrbitScreenText.ShadowBoxDark, OrbitScreenText.ShadowBoxMedium);
        var texts = new List<DrawnText>();
        int x = BoxX + 10;
        foreach (var w in JoinScreen.Widgets)
        {
            int y = LineY(w);
            bool focus = screen.Focus == w;
            var color = focus ? OrbitScreenText.ConfirmHighlight : OrbitScreenText.ConfirmText;
            if (screen.Value(w) is not { } value)
            {   // MCD_DrawButton: the name centred at 160 in StarConFont
                texts.Add(new DrawnText(StarCon, StarCon.Layout(Label(w), 160, y, TextAlign.Center), color));
                continue;
            }
            // MCD_DrawTextEntry: the category at the left in PlayerFont, then the text.
            texts.Add(new DrawnText(Player, Player.Layout(Label(w), x, y), color));
            if (screen.State == JoinState.Editing && focus && screen.Entry is { } entry)
                // r.extent.width = MCD_WIDTH - r.corner.x - 10: UQM takes the box's width less the screen's x (its quirk, kept).
                Editing(Player, entry, x + EditX, y, Width - (x + EditX - 1) - 10, rects, texts);
            else if (value.Length > 0)
            {
                // Centred on the screen if that leaves the category clear, else from where it's typed in, as much as fits.
                int room = BoxX + Width - 10 - (x + EditX);
                texts.Add(new DrawnText(Player, Player.TextRectDeltas(value).Width <= 2 * (160 - (x + EditX))
                    ? Player.Layout(value, 160, y, TextAlign.Center) : Player.Layout(Fitting(Player, value, room), x + EditX, y), color));
            }
        }
        return new DrawnMenu(rects, texts);
    }

    /// <summary>The game's password being typed, a box in the screen's middle: what's said of it, its line, typed in as the dialog's are, and the keys.</summary>
    public DrawnMenu PasswordBox(JoinScreen screen)
    {
        // (A host's name can take a line of its own.)
        var said = HostScreenDrawing.Wrapped(StarCon, screen.Message ?? "", Width - 20);
        int more = (said.Count - 1) * LineHeight, height = 58 + more;
        int top = (UqmCanvas.ScreenHeight - height) / 2;
        var rects = OrbitScreenText.ShadowedBox(BoxX, top, Width, height, OrbitScreenText.ShadowBoxBackground,
            OrbitScreenText.ShadowBoxDark, OrbitScreenText.ShadowBoxMedium);
        var texts = said.Select((line, i) => new DrawnText(StarCon, StarCon.Layout(line, UqmCanvas.ScreenWidth / 2, top + 16 + i * LineHeight, TextAlign.Center), OrbitScreenText.ConfirmText)).ToList();
        top += more;
        texts.AddRange(new DrawnText[]
        {
            new(Player, Player.Layout(JoinScreen.PasswordLabel, BoxX + 10, top + 32), OrbitScreenText.ConfirmHighlight),
            new(StarCon, StarCon.Layout(JoinScreen.PasswordHint, UqmCanvas.ScreenWidth / 2, top + 48, TextAlign.Center), OrbitScreenText.ConfirmText),
        });
        if (screen.Entry is { } entry)
            Editing(Player, entry, BoxX + 10 + EditX, top + 32, Width - EditX - 20, rects, texts);
        return new DrawnMenu(rects, texts);
    }

    // As much of a text's start as fits so many pixels, with what says there's more.
    internal static string Fitting(UqmFont font, string text, int room, string more = "...")
    {
        if (font.TextRectDeltas(text).Width <= room)
            return text;
        var runes = text.EnumerateRunes().ToList();
        int n = runes.Count;
        while (n > 0 && font.TextRectDeltas(string.Concat(runes.Take(n)) + more).Width > room)
            --n;
        return string.Concat(runes.Take(n)) + more;
    }

    // MCD_DrawTextEntry's editing state: the lit box, the cursor (a block over a character after a joystick change),
    // the text at tx in a box rw wide.
    internal static void Editing(UqmFont font, Crateris.Core.World.TextEntry entry, int tx, int y, int rw, List<DrawnRect> rects, List<DrawnText> texts)
    {
        int rx = tx - 1, ry = y - font.Leading + BoxVertOffset;
        int rh = font.Leading + 2;
        rects.Add(new DrawnRect(rx, ry, rw, rh, OrbitScreenText.ConfirmHighlight));
        // The part of the text that's shown: from as near its start as keeps the cursor in the box.
        var runes = entry.Text.EnumerateRunes().ToList();
        var all = font.TextRectDeltas(entry.Text).Deltas;
        int from = 0;
        for (int before = all.Take(entry.Cursor).Sum(d => d); before > rw - 4; before -= all[from++]) { }
        string text = string.Concat(runes.Skip(from));
        if (font.TextRectDeltas(text).Width > rw - 2)
            text = Fitting(font, text, rw - 2, "");
        var (_, _, _, _, count, deltas) = font.TextRectDeltas(text);
        int cursor = entry.Cursor - from;
        int cx = rx, k = 0;
        for (int i = cursor; i > 0; --i)
            cx += k < deltas.Length ? deltas[k++] : 0;
        if (cursor < count)
            --cx;   // cursor mid-line
        int cw = 1;
        if (entry.JoystickMode && cursor != count)
            cw = (k < deltas.Length ? deltas[k] : 0) + (cursor + 1 == count ? 2 : 1);
        rects.Add(new DrawnRect(cx + 1, ry + 1, cw, rh - 2, Cursor));
        if (text.Length > 0)
            texts.Add(new DrawnText(font, font.Layout(text, tx, y), OrbitScreenText.ConfirmText));
    }
}
