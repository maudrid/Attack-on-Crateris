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
    /// <summary>The chat at this computer: one line for all who play at it, with the commands of a story game's (but for a ship's, as a melee keeps none).</summary>
    public PlayerChat Chat { get; } = new();

    /// <summary>
    /// Whether T is the chat's: anywhere in the melee, the host's pause and
    /// the game over too (its keys are Enter and Esc), but not while a team's name is typed (it's a
    /// letter there), nor under "Really Quit?", F10 pressed for it a moment ago too
    /// (but in a pause, where the box waits for its end, under the line if it's still open).
    /// </summary>
    public bool ChatHasKey => Open && Phase != MeleePhase.Closed && Chat.Entry is null && Quit is null
        && (Paused || !(_exitKey || Pick is { QuitDue: true }))
        && !(Phase == MeleePhase.Setup && Setup.State == MeleeSetupState.Name);

    /// <summary>T: the chat's line opens (<see cref="ChatHasKey"/>), and has the keys till it closes; for a host who's alone too, for the commands (a message's Enter then says there's no one to write to).</summary>
    public void OpenChat()
    {
        if (ChatHasKey)
            Chat.Open();
    }

    /// <summary>A key for the chat's line, and the characters typed with it (<see cref="PlayerChat.Press"/>).</summary>
    public void PressChat(TextKey? key, string? typed)
    {
        switch (Chat.Press(key, typed, alone: !Hosted))
        {
            case PlayerChat.Pressed.Refused:
                FailureSound();
                break;
            case PlayerChat.Pressed.TooFast:
                RefuseChat(PlayerChat.TooSoon);
                break;
            case PlayerChat.Pressed.NoOne:
                RefuseChat(PlayerChat.Alone);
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

    // (Not in the host's pause, where it would wait for its end; nor in a pick or before a battle, which waits for the menus' sounds to be over. Nor at the game over, for simplicity.)
    private void FailureSound()
    {
        if (!Paused && (Phase == MeleePhase.Setup || Fighting))
            Heard.Menu(MenuSound.Failure);
    }

    /// <summary>A message came from the host, this player's own too: shown, and logged.</summary>
    public void ShowChat(ChatMessage message)
    {
        if (Chat.Show(message) is { } shown)
            Log(shown.IsNotice ? $"Chat: {shown.Text}" : $"Chat: {shown.From}: {shown.Text}");
    }
}
