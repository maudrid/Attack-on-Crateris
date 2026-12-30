// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

namespace Crateris.Core.Session;

/// <summary>The chat between the players of a story game (docs/plans/chat.md), the local player's side.</summary>
public sealed partial class PlayerSession
{
    /// <summary>The player's chat: kept through a load in the session (<see cref="ForLoadedGame"/>).</summary>
    public PlayerChat Chat { get; private init; } = new();

    /// <summary>A message came from the host, the player's own too: shown, and logged.</summary>
    public void ShowChat(ChatMessage message)
    {
        if (Chat.Show(message) is { } shown)
            Log($"Chat: {shown.From}: {shown.Text}");
    }
}
