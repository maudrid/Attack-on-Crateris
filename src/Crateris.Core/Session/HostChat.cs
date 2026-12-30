// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

namespace Crateris.Core.Session;

/// <summary>
/// The host's side of the chat (docs/plans/chat.md), a story game's and a
/// melee's alike: the messages to send on to everyone, cleaned, and how
/// fast each guest's connection may send them. Who is in the game, and
/// under which name, is the game's to say (<see cref="IHosted.GuestChat"/>).
/// </summary>
public sealed class HostChat
{
    /// <summary>
    /// How many messages the host takes from a guest at once, and how many a
    /// second after that: twice what the guest's own game lets go
    /// (<see cref="PlayerChat.Burst"/>), as the network can bunch them.
    /// </summary>
    public const int Burst = 2 * PlayerChat.Burst;
    public const double PerSecond = 2 * PlayerChat.PerSecond;

    private readonly List<ChatMessage> _messages = new();
    // How fast each guest's connection sends them, with whether it's over that (said in the log once each time).
    private readonly Dictionary<long, (ChatRate Rate, bool Over)> _rates = new();

    /// <summary>What a guest wrote, taken as <see cref="Say"/> does unless it's too soon after its others (<paramref name="now"/> in seconds; <paramref name="log"/> told once each time that begins): whether it goes to everyone.</summary>
    public bool Take(long peer, string id, string name, string text, double now, Action<string> log)
    {
        var (rate, over) = _rates.TryGetValue(peer, out var known) ? known : (new ChatRate(Burst, PerSecond), false);
        bool goes = rate.Take(now);
        _rates[peer] = (rate, !goes);
        if (!goes && !over)
            log($"{id} writes too fast: messages dropped");
        return goes && Say(id, name, text);
    }

    /// <summary>What a player in the game wrote, the host's own too, for everyone: false if there's nothing in it, or it's a command's line (<see cref="ChatCommands.Is"/>), which is never a message.</summary>
    public bool Say(string id, string name, string text)
    {
        if (new ChatMessage(id, name, text).Cleaned() is not { } message || ChatCommands.Is(message.Text))
            return false;
        _messages.Add(message);
        return true;
    }

    /// <summary>Something the game itself tells everyone in the chat.</summary>
    public void Tell(string text)
    {
        if (ChatMessage.Notice(text).Cleaned() is { } notice)
            _messages.Add(notice);
    }

    /// <summary>The messages written since the last call, in order.</summary>
    public IReadOnlyList<ChatMessage> TakeAll()
    {
        var all = _messages.ToList();
        _messages.Clear();
        return all;
    }

    /// <summary>A guest's connection has gone.</summary>
    public void Forget(long peer) => _rates.Remove(peer);
}
