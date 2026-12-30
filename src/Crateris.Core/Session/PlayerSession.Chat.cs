// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>The chat between the players of a story game (docs/plans/chat.md), the local player's side.</summary>
public sealed partial class PlayerSession
{
    /// <summary>The player's chat: kept through a load in the session (<see cref="ForLoadedGame"/>).</summary>
    public PlayerChat Chat { get; private init; } = new();

    /// <summary>What the message strip says while the chat's line is open, with a message in it.</summary>
    public const string ChatKeys = PlayerChat.Keys;

    /// <summary>What Enter on a message says with no one else in the game.</summary>
    public const string ChatAlone = PlayerChat.Alone;

    /// <summary>
    /// Whether T is the chat's: not while a name or the star map's search is
    /// typed (it's a letter there), nor under "Really Quit?", the save screen, the
    /// intro or the game over, which have the keys.
    /// </summary>
    public bool ChatHasKey => Chat.Entry is null && NameEntry is null && QuitBox is null && !SaveScreenUp
        && !(StarMapHasKeys && _map!.Screen.Searching) && Screen is not (PlayerScreen.Intro or PlayerScreen.GameOver);

    /// <summary>
    /// How many others read what the host writes, set by the host's game: the
    /// guests in the game, one watching the intro not yet (<see cref="GuestCount"/>
    /// counts them). None if not set: a guest, who always has the host.
    /// </summary>
    public Func<int>? ChatReaders { get; set; }

    private bool Alone => ChatReaders?.Invoke() == 0;

    /// <summary>
    /// T: the chat's line opens, whatever the player is doing, over what's
    /// there (<see cref="ChatHasKey"/>). While it's open it has the keys, the
    /// ship and the menus none. For a host who's alone too, for the commands
    /// (<see cref="ChatCommands"/>): a message is then refused in words.
    /// </summary>
    public void OpenChat()
    {
        if (!ChatHasKey)
            return;
        StarMapLetGo();   // a key held on the map mustn't scroll it on while its coming up goes unseen
        Chat.Open();
    }

    /// <summary>A key for the chat's line, and the characters typed with it (<see cref="PlayerChat.Press"/>).</summary>
    public void PressChat(TextKey? key, string? typed)
    {
        switch (Chat.Press(key, typed, Alone))
        {
            case PlayerChat.Pressed.Refused:
                Sound(MenuSound.Failure);
                break;
            case PlayerChat.Pressed.TooFast:
                Refused(PlayerChat.TooSoon);
                break;
            case PlayerChat.Pressed.NoOne:
                Refused(ChatAlone);
                break;
        }
    }

    /// <summary>A message came from the host, the player's own too, or a command's answer: shown, and logged.</summary>
    public void ShowChat(ChatMessage message)
    {
        if (Chat.Show(message) is { } shown)
            Log(shown.IsNotice ? $"Chat: {shown.Text}" : $"Chat: {shown.From}: {shown.Text}");
    }
}
