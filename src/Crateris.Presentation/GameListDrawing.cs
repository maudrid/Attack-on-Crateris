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
/// The list of open games (<see cref="GameList"/>, docs/plans/online-lobby.md,
/// "Joining: Join a game") in the join screen's look: a wider box, its lines
/// closer, the games in columns.
/// </summary>
public sealed class GameListDrawing(UqmFont player, UqmFont starCon)
{
    /// <summary>The box's width, what's left free at its sides, and a line's height.</summary>
    public const int Width = 304, Side = 10, LineHeight = 10;

    /// <summary>Where each column starts from the lines' left, and the password's mark after them.</summary>
    public static readonly IReadOnlyList<int> ColumnX = new[] { 0, 88, 158, 198, 228 };
    public const int MarkX = 279;

    // Where the name typed in starts from the lines' left.
    private const int ValueX = 88;

    /// <summary>A game that can't be joined.</summary>
    public static readonly Rgb Dimmed = Rgb.From15(0x0E, 0x0E, 0x0E);

    /// <summary>The screen as it stands.</summary>
    public DrawnMenu Dialog(JoinScreen screen)
    {
        var list = screen.List!;
        var texts = new List<DrawnText>();
        int left = (UqmCanvas.ScreenWidth - Width) / 2 + Side, room = Width - 2 * Side, middle = UqmCanvas.ScreenWidth / 2;
        bool own = list.Service != Crateris.Core.Net.LobbyAddress.Default;
        int height = (own ? 12 : 11) * LineHeight + 44, top = (UqmCanvas.ScreenHeight - height) / 2, y = top + 16;
        var rects = OrbitScreenText.ShadowedBox((UqmCanvas.ScreenWidth - Width) / 2, top, Width, height, OrbitScreenText.ShadowBoxBackground,
            OrbitScreenText.ShadowBoxDark, OrbitScreenText.ShadowBoxMedium);
        Rgb Color(bool lit) => lit ? OrbitScreenText.ConfirmHighlight : OrbitScreenText.ConfirmText;
        void At(string text, int x, int most, Rgb color) => texts.Add(new DrawnText(player, player.Layout(JoinScreenDrawing.Fitting(player, text, most), left + x, y), color));
        texts.Add(new DrawnText(starCon, starCon.Layout(GameList.Title.ToUpperInvariant(), middle, y, TextAlign.Center), OrbitScreenText.ConfirmText));
        if (own)
        {   // whose list it is
            y += LineHeight;
            texts.Add(new DrawnText(player, player.Layout(JoinScreenDrawing.Fitting(player, list.Service.ToString(), room), middle, y, TextAlign.Center), OrbitScreenText.ConfirmText));
        }
        y += LineHeight + 4;
        At(GameList.CodeLabel, 0, room, Color(list.Focus == ListLine.Code));
        y += LineHeight;
        At(GameList.NameLabel, 0, ValueX, Color(list.Focus == ListLine.Name));
        if (screen.Entry is { } entry && screen.State == JoinState.Editing)
            JoinScreenDrawing.Editing(player, entry, left + ValueX, y, room - ValueX, rects, texts);
        else if (screen.Name.Length > 0)
            At(screen.Name, ValueX, room - ValueX, Color(list.Focus == ListLine.Name));
        y += LineHeight + 5;
        int games = y;
        if (list.Instead is { } instead)
        {
            y += LineHeight;
            foreach (string line in HostScreenDrawing.Wrapped(player, instead, room))
                texts.Add(new DrawnText(player, player.Layout(line, middle, y += LineHeight, TextAlign.Center), OrbitScreenText.ConfirmText));
        }
        else
        {
            for (int c = 0; c < ColumnX.Count; ++c)
                At(GameList.Columns[c], ColumnX[c], room, OrbitScreenText.ConfirmText);
            if (list.Pages > 1)
                texts.Add(new DrawnText(player, player.Layout($"{list.Page + 1}/{list.Pages}", left + room, y, TextAlign.Right), OrbitScreenText.ConfirmText));
            foreach (var game in list.Shown)
            {
                y += LineHeight;
                var color = ReferenceEquals(game, list.Lit) ? OrbitScreenText.ConfirmHighlight : game.Joinable ? OrbitScreenText.ConfirmText : Dimmed;
                var cells = GameList.Cells(game);
                for (int c = 0; c < cells.Count; ++c)
                    At(cells[c], ColumnX[c], (c + 1 < ColumnX.Count ? ColumnX[c + 1] : MarkX) - ColumnX[c] - 4, color);
                if (game.Game.Password)
                    At("*", MarkX, room, color);
            }
        }
        y = games + (GameList.PerPage + 1) * LineHeight + 4;
        if (list.Under.Length > 0)
            At(list.Under, 0, room, OrbitScreenText.ConfirmText);
        if (list.Shown.Any(g => g.Game.Password) && player.TextRectDeltas(list.Under).Width + 6 + player.TextRectDeltas(GameList.PasswordMark).Width <= room)
            texts.Add(new DrawnText(player, player.Layout(GameList.PasswordMark, left + room, y, TextAlign.Right), OrbitScreenText.ConfirmText));
        y += LineHeight + 5;
        texts.Add(new DrawnText(starCon, starCon.Layout(GameList.RefreshLabel.ToUpperInvariant(), middle - Width / 6, y, TextAlign.Center), Color(list.Focus == ListLine.Refresh)));
        texts.Add(new DrawnText(starCon, starCon.Layout(GameList.CancelLabel.ToUpperInvariant(), middle + Width / 6, y, TextAlign.Center), Color(list.Focus == ListLine.Cancel)));
        return new DrawnMenu(rects, texts);
    }
}
