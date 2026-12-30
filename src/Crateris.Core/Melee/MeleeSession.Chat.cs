// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Session;
using Crateris.Core.World;

namespace Crateris.Core.Melee;

// The chat between a melee's players (docs/plans/chat.md, item 3), this computer's side: a story game's own (PlayerChat).
public abstract partial class MeleeSession
{
    /// <summary>The chat at this computer: one line for all who play at it.</summary>
    public PlayerChat Chat { get; } = new();

    /// <summary>
    /// Whether T is the chat's: anywhere in the melee, the host's pause and
    /// the game over too (its keys are Enter and Esc), but not while a team's name is typed (it's a
    /// letter there), nor under "Really Quit?".
    /// </summary>
    public bool ChatHasKey => Open && Phase != MeleePhase.Closed && Chat.Entry is null && Quit is null
        && !(Phase == MeleePhase.Setup && Setup.State == MeleeSetupState.Name);

    /// <summary>T: the chat's line opens (<see cref="ChatHasKey"/>), and has the keys till it closes. Refused in words with no one else in the melee.</summary>
    public void OpenChat()
    {
        if (!ChatHasKey)
            return;
        if (Hosted)
            Chat.Open();
        else
            RefuseChat(PlayerChat.Alone);
    }

    /// <summary>A key for the chat's line, and the characters typed with it (<see cref="PlayerChat.Press"/>).</summary>
    public void PressChat(TextKey? key, string? typed)
    {
        switch (Chat.Press(key, typed))
        {
            case PlayerChat.Pressed.Refused:
                FailureSound();
                break;
            case PlayerChat.Pressed.TooFast:
                RefuseChat(PlayerChat.TooSoon);
                break;
        }
    }

    // (Said once however often it's pressed.)
    private void RefuseChat(string why)
    {
        FailureSound();
        Unsay(why);
        Notify(why);
    }

    // (Not in the host's pause, whose sounds would wait for its end.)
    private void FailureSound()
    {
        if (!Paused)
            Heard.Menu(MenuSound.Failure);
    }

    /// <summary>A message came from the host, this player's own too: shown, and logged.</summary>
    public void ShowChat(ChatMessage message)
    {
        if (Chat.Show(message) is { } shown)
            Log($"Chat: {shown.From}: {shown.Text}");
    }
}
