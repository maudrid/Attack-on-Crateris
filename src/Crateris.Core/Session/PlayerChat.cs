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

    /// <summary>What's said while the line is open, with a command in it too, of T with no one else in the game, and of an Enter too soon after others.</summary>
    public const string Keys = "Enter: send; Esc: close", CommandKeys = "Tab: complete; Enter: do it; Esc: close", Alone = "There's no one else in the game to write to.",
        TooSoon = "Not so fast: wait a second and press Enter again.";

    private readonly List<(ChatMessage Message, double Until)> _messages = new();
    private readonly Queue<string> _toSend = new();
    private readonly Queue<ChatMessage> _answers = new();
    private readonly ChatRate _rate = new(Burst, PerSecond);
    private double _time;

    /// <summary>The line being typed, or null while it's closed.</summary>
    public TextEntry? Entry { get; private set; }

    /// <summary>The commands this chat has (<see cref="ChatCommands"/>): a guest's, unless the host's game gives its own.</summary>
    public ChatCommands Commands { get; set; } = ChatCommands.Guest;

    /// <summary>What the line's keys do now.</summary>
    public string KeysNow => Entry is not null && ChatCommands.Is(Entry.Text) ? CommandKeys : Keys;

    /// <summary>The messages kept, oldest first.</summary>
    public IReadOnlyList<ChatMessage> Messages => _messages.Select(m => m.Message).ToList();

    /// <summary>The messages that show now, oldest first: the newest few that came lately, or with the line open the last ones however old.</summary>
    public IReadOnlyList<ChatMessage> Shown =>
        (Entry is not null ? _messages.TakeLast(MostShownOpen) : _messages.Where(m => _time < m.Until).TakeLast(MostShown))
        .Select(m => m.Message).ToList();

    /// <summary>Time in which the messages could be read passes (not while something hides them).</summary>
    public void Advance(double seconds) => _time += seconds;

    /// <summary>Opens the line, empty; one open already stays as it is.</summary>
    public void Open() => Entry ??= Line("");

    private static TextEntry Line(string text) =>
        new(text, ChatMessage.MostChars * 4 + 1, joystick: null) { Changed = e => e.Length <= ChatMessage.MostChars };

    /// <summary>Closes the line, what was typed gone.</summary>
    public void Close()
    {
        Entry = null;
        Typed();
    }

    // ------------------------------------------------------------ a command being typed

    // The choices Tab goes through, from its first press until something else is typed; the light, by its choice's
    // place and text (they can change as players come and go).
    private IReadOnlyList<CommandChoice>? _offered;
    private int _lit;
    private string? _litText;
    private bool _put;   // the lit choice is in the line

    private void Typed() => (_offered, _lit, _litText, _put) = (null, 0, null, false);

    /// <summary>
    /// What completes the command being typed, and what's wrong with it
    /// (nothing in a message, or with the cursor not at the line's end).
    /// </summary>
    public CommandLook Look
    {
        get
        {
            if (Entry is not { } entry || entry.Cursor != entry.Length)
                return CommandLook.Nothing;
            var look = Commands.Look(entry.Text);
            return _offered is { } offered ? look with { Choices = offered } : look;
        }
    }

    /// <summary>Which of the <see cref="Look"/>'s choices is lit, the one Tab puts in: the first to begin with; -1 with none.</summary>
    public int Lit(CommandLook look)
    {
        if (look.Choices.Count == 0)
            return -1;
        if (_litText is { } text)
            for (int i = 0; i < look.Choices.Count; ++i)
                if (look.Choices[i].Text == text)
                    return i;
        return Math.Min(_lit, look.Choices.Count - 1);
    }

    // The light on by some, round from the last to the first.
    private CommandChoice? Light(CommandLook look, int by)
    {
        if (look.Choices.Count == 0)
            return null;
        _lit = (Lit(look) + by + look.Choices.Count) % look.Choices.Count;
        _litText = look.Choices[_lit].Text;
        return look.Choices[_lit];
    }

    /// <summary>
    /// Tab: the lit choice put in the line in place of the word being typed;
    /// again, the next one (<paramref name="back"/>, Shift+Tab: the one
    /// before). Nothing in a message.
    /// </summary>
    public void Complete(bool back = false)
    {
        if (Entry is null)
            return;
        var look = Look;
        if (Light(look, back ? -1 : _put ? 1 : 0) is not { } choice)
            return;
        string line = Entry.Text[..choice.From] + choice.Text;
        if (line.EnumerateRunes().Count() > ChatMessage.MostChars)
            return;
        (_offered, _put) = (look.Choices, true);
        Entry = Line(line);
    }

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
        /// <summary>Enter on a command: done, and answered (<see cref="TakeAnswers"/>); the line closed, or still open, empty, to read a long answer.</summary>
        Done,
        /// <summary>Enter on a message with no one to read it: still open, its text kept.</summary>
        NoOne,
    }

    /// <summary>A key, and the characters typed with it, for the line; nothing while it's closed. In a command Up and Down move the choices' light.</summary>
    /// <param name="alone">Whether no one else would read a message.</param>
    public Pressed Press(TextKey? key, string? typed, bool alone = false)
    {
        if (Entry is not { } entry)
            return Pressed.Typing;
        // The characters first, then the key: with an Enter of the same frame the entry wouldn't measure them.
        if (key is not null && !string.IsNullOrEmpty(typed) && Press(null, typed) == Pressed.Refused)
            return Pressed.Refused;
        if (key is TextKey.Up or TextKey.Down && Look is { Choices.Count: > 0 } look)
        {
            Light(look, key == TextKey.Up ? -1 : 1);
            _put = false;
            return Pressed.Typing;
        }
        var step = entry.Step(key is null ? typed : null, key);
        if ((step & (TextEntryStep.Changed | TextEntryStep.Done)) != 0)
            Typed();
        if ((step & TextEntryStep.Done) != 0)
        {
            if (ChatMessage.Clean(entry.Text) is { } clean)
            {
                if (ChatCommands.Is(clean))
                {
                    Close();
                    if (Do(clean))
                        Open();
                    return Pressed.Done;
                }
                if (alone)
                    return Pressed.NoOne;
            }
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

    // A command done, its answers to be shown; whether the line stays open for them.
    private bool Do(string line)
    {
        var answer = Commands.Run(line);
        foreach (var said in answer.Lines)
            _answers.Enqueue(ChatMessage.Notice(said));
        return answer.StayOpen;
    }

    /// <summary>Something the game itself tells this player alone.</summary>
    public void Tell(string text) => _answers.Enqueue(ChatMessage.Notice(text));

    /// <summary>What this player's commands have answered, or the game has told them, for them alone, once each.</summary>
    public IReadOnlyList<ChatMessage> TakeAnswers()
    {
        var all = _answers.ToList();
        _answers.Clear();
        return all;
    }

    /// <summary>A text to send, cleaned (one with nothing to say is let go); a command's line is done instead, never sent. False, nothing sent, if it's too soon after those before it.</summary>
    public bool Say(string text)
    {
        if (ChatMessage.Clean(text) is not { } clean)
            return true;
        if (ChatCommands.Is(clean))
        {
            Do(clean);
            return true;
        }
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
