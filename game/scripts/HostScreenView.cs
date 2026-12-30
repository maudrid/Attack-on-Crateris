// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Presentation;
using Godot;

namespace Crateris.Game;

/// <summary>The host screen opened again during a game (docs/plans/online-lobby.md), over a story's menus or Super Melee's setup screen, as the main menu shows it before one (<see cref="MainMenuView"/>).</summary>
public partial class HostScreenView : Control
{
    private HostScreen? _screen;

    public HostScreenView()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>How it's drawn (set once the content is open).</summary>
    public HostScreenDrawing? Look { get; set; }

    /// <summary>Shows the screen as it stands while it's up (null: none).</summary>
    public void Show(HostScreen? screen)
    {
        _screen = screen is { Up: true } ? screen : null;
        Visible = _screen is not null;
        if (Visible)
            QueueRedraw();
    }

    public override void _Draw()
    {
        if (_screen is not { } screen || Look is null)
            return;
        var size = GetViewportRect().Size;
        float px = Mathf.Max(1, Mathf.Floor(Mathf.Min(size.X / UqmCanvas.ScreenWidth, size.Y / UqmCanvas.ScreenHeight)));
        DrawSetTransform(((size - new Vector2(UqmCanvas.ScreenWidth, UqmCanvas.ScreenHeight) * px) / 2).Floor(), 0, new Vector2(px, px));
        UqmText.Draw(this, Look.Dialog(screen), Vector2.Zero, 1);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
