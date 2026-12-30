// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>
/// A player's side of the chat (docs/plans/chat.md): the line being typed,
/// the messages that have come and which of them show, and those to send.
/// It outlives a load in the session (the same players go on).
/// </summary>
public sealed class PlayerChat
{
    /// <summary>How long a message shows with the line closed.</summary>
    public const double ShownSeconds = 10;

    /// <summary>The most messages that show at once, with the line closed and with it open; and the most kept.</summary>
    public const int MostShown = 5, MostShownOpen = 10, MostKept = 100;

    /// <summary>How many messages the player's own game lets go at once, and how many a second after that.</summary>
    public const int Burst = 5;
    public const double PerSecond = 1;

    /// <summary>What's said while the line is open, of T with no one else in the game, and of an Enter too soon after others.</summary>
    public const string Keys = "Enter: send; Esc: close", Alone = "There's no one else in the game to write to.",
        TooSoon = "Not so fast: wait a second and press Enter again.";

    private readonly List<(ChatMessage Message, double Until)> _messages = new();
    private readonly Queue<string> _toSend = new();
    private readonly ChatRate _rate = new(Burst, PerSecond);
    private double _time;

    /// <summary>The line being typed, or null while it's closed.</summary>
    public TextEntry? Entry { get; private set; }

    /// <summary>The messages kept, oldest first.</summary>
    public IReadOnlyList<ChatMessage> Messages => _messages.Select(m => m.Message).ToList();

    /// <summary>The messages that show now, oldest first: the newest few that came lately, or with the line open the last ones however old.</summary>
    public IReadOnlyList<ChatMessage> Shown =>
        (Entry is not null ? _messages.TakeLast(MostShownOpen) : _messages.Where(m => _time < m.Until).TakeLast(MostShown))
        .Select(m => m.Message).ToList();

    /// <summary>Time in which the messages could be read passes (not while something hides them).</summary>
    public void Advance(double seconds) => _time += seconds;

    /// <summary>Opens the line, empty; one open already stays as it is.</summary>
    public void Open() =>
        Entry ??= new TextEntry("", ChatMessage.MostChars * 4 + 1, joystick: null) { Changed = e => e.Length <= ChatMessage.MostChars };

    /// <summary>Closes the line, what was typed gone.</summary>
    public void Close() => Entry = null;

    /// <summary>What a key did to the line.</summary>
    public enum Pressed
    {
        /// <summary>Typed or moved in it, or nothing.</summary>
        Typing,
        /// <summary>Something that didn't fit.</summary>
        Refused,
        /// <summary>Enter: closed, and its text sent (nothing if there was none).</summary>
        Sent,
        /// <summary>Enter, but too soon after the messages before it: still open, its text kept.</summary>
        TooFast,
        /// <summary>Esc: closed, nothing sent.</summary>
        Closed,
    }

    /// <summary>A key, and the characters typed with it, for the line; nothing while it's closed.</summary>
    public Pressed Press(TextKey? key, string? typed)
    {
        if (Entry is not { } entry)
            return Pressed.Typing;
        // The characters first, then the key: with an Enter of the same frame the entry wouldn't measure them.
        if (key is not null && !string.IsNullOrEmpty(typed) && Press(null, typed) == Pressed.Refused)
            return Pressed.Refused;
        var step = entry.Step(key is null ? typed : null, key);
        if ((step & TextEntryStep.Done) != 0)
        {
            if (!Say(entry.Text))
                return Pressed.TooFast;
            Close();
            return Pressed.Sent;
        }
        if ((step & TextEntryStep.Cancelled) != 0)
        {
            Close();
            return Pressed.Closed;
        }
        return (step & TextEntryStep.Refused) != 0 ? Pressed.Refused : Pressed.Typing;
    }

    /// <summary>A text to send, cleaned (one with nothing to say is let go). False, nothing sent, if it's too soon after those before it.</summary>
    public bool Say(string text)
    {
        if (ChatMessage.Clean(text) is not { } clean)
            return true;
        if (!_rate.Take(_time))
            return false;
        _toSend.Enqueue(clean);
        return true;
    }

    /// <summary>The texts to send to the host, once each, in order.</summary>
    public IReadOnlyList<string> TakeSent()
    {
        var all = _toSend.ToList();
        _toSend.Clear();
        return all;
    }

    /// <summary>A message came from the host (the player's own too): kept and shown, cleaned again. Null if there's nothing in it.</summary>
    public ChatMessage? Show(ChatMessage message)
    {
        if (message.Cleaned() is not { } clean)
            return null;
        _messages.Add((clean, _time + ShownSeconds));
        if (_messages.Count > MostKept)
            _messages.RemoveAt(0);
        return clean;
    }
}
