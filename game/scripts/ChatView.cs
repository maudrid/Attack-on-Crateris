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
using Crateris.Presentation;
using Godot;

namespace Crateris.Game;

/// <summary>
/// The chat (docs/plans/chat.md), over whatever screen the player is on: the
/// messages that show and the line being typed (<see cref="ChatLayout"/>),
/// growing up from the message strip; on the communication screen from
/// the foot of the alien's picture, clear of the replies under it; in Super
/// Melee from its own line at the foot (<see cref="MeleeView.ChatFoot"/>).
/// </summary>
public partial class ChatView : Control
{
    private const int FontSize = 14, LineHeight = 18, Margin = 8;
    // Clear of the battle's minimap, in the space window's bottom right corner.
    private const float MostWidth = 580;
    private static readonly Color Writer = Colors.LightSkyBlue, Said = Colors.White, Dim = Colors.DarkGray, Wrong = Colors.Tomato, Lit = Colors.Khaki, Back = new(0, 0, 0, 0.75f);
    private IReadOnlyList<ChatLine> _lines = Array.Empty<ChatLine>();
    private float _foot;

    public ChatView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    private static float WidthOf(string s) => ThemeDB.FallbackFont.GetStringSize(s, HorizontalAlignment.Left, -1, FontSize).X;

    /// <summary>Shows the chat (null for none), its lowest line ending at <paramref name="foot"/> (the window's pixels).</summary>
    public void Show(PlayerChat? chat, float foot)
    {
        Visible = chat is not null && (chat.Entry is not null || chat.Shown.Count > 0);
        if (!Visible)
            return;
        var lines = ChatLayout.Of(chat!, s => WidthOf(s) <= MostWidth);
        if (foot == _foot && lines.SequenceEqual(_lines))
            return;
        (_lines, _foot) = (lines, foot);
        QueueRedraw();
    }

    private static char InkOf(ChatLine line, int at) => line.Inks.Length > at ? line.Inks[at] : ChatInk.Usual;

    public override void _Draw()
    {
        if (_lines.Count == 0)
            return;
        var font = ThemeDB.FallbackFont;
        float left = SisScreen.ScreenAt.X, height = _lines.Count * LineHeight + 4, top = _foot - height;
        DrawRect(new Rect2(left, top, _lines.Max(l => WidthOf(l.Text)) + 2 * Margin, height), Back);
        for (int i = 0; i < _lines.Count; ++i)
        {
            var line = _lines[i];
            var at = new Vector2(left + Margin, top + 2 + i * LineHeight + 14);
            string name = line.Text[..line.Name];
            DrawString(font, at, name, HorizontalAlignment.Left, -1, FontSize, line.Typed ? Colors.Khaki : Writer);
            // The rest, a run of one ink at a time.
            float x = WidthOf(name);
            for (int from = line.Name, to; from < line.Text.Length; from = to)
            {
                char ink = InkOf(line, from);
                for (to = from + 1; to < line.Text.Length && InkOf(line, to) == ink; ++to) { }
                string run = line.Text[from..to];
                DrawString(font, at + new Vector2(x, 0), run, HorizontalAlignment.Left, -1, FontSize,
                    ink switch { ChatInk.Dim => Dim, ChatInk.Wrong => Wrong, ChatInk.Lit => Lit, _ => Said });
                x += WidthOf(run);
            }
        }
    }
}
