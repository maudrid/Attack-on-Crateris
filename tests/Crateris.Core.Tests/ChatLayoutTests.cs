// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Session;
using Crateris.Core.World;
using Crateris.Presentation;

namespace Crateris.Core.Tests;

/// <summary>The chat's lines as drawn (docs/plans/chat.md, <see cref="ChatLayout"/>): names, wrapping, the line being typed and its cursor.</summary>
[Trait("Topic", "drawing")]
public class ChatLayoutTests
{
    private static bool Fits(string line) => line.Length <= 20;

    private static TextEntry Typed(string text, int back = 0)
    {
        var entry = new TextEntry(text, 1000, joystick: null);
        for (int i = 0; i < back; ++i)
            entry.Step(null, TextKey.Left);
        return entry;
    }

    [Fact]
    public void EachMessageStartsWithItsWritersNameAndWraps()
    {
        var lines = ChatLayout.Of(new[] { new ChatMessage("a", "Ann", "Meet me at Sol by the Moon"), new ChatMessage("b", "Bob", "OK") }, null, Fits);
        Assert.Equal(new[] { new ChatLine("Ann: Meet me at Sol", 4), new ChatLine("by the Moon"), new ChatLine("Bob: OK", 4) }, lines);
        Assert.Empty(ChatLayout.Of(Array.Empty<ChatMessage>(), null, Fits));
        // A name too long for a line is broken over them, unmarked.
        var broken = ChatLayout.Of(new[] { new ChatMessage("a", new string('N', 30), "Hi") }, null, Fits);
        Assert.Equal(new[] { new ChatLine(new string('N', 20)), new ChatLine(new string('N', 10) + ": Hi") }, broken);
    }

    [Fact]
    public void TheLineBeingTypedIsUnderTheMessagesItsCursorInIt()
    {
        Assert.Equal(new[] { new ChatLine("Say: |", 4, Typed: true) }, ChatLayout.Of(Array.Empty<ChatMessage>(), Typed(""), Fits));
        var lines = ChatLayout.Of(new[] { new ChatMessage("a", "Ann", "Hi") }, Typed("Hello\U0001F680", back: 1), Fits);
        Assert.Equal(new[] { new ChatLine("Ann: Hi", 4), new ChatLine("Say: Hello|\U0001F680", 4, Typed: true) }, lines);
        Assert.All(ChatLayout.Of(Array.Empty<ChatMessage>(), Typed("a line that is longer than one"), Fits), l => Assert.True(l.Typed));
    }

    [Fact]
    public void TheOldestLinesGoWhenThereAreTooManyNeverTheTypedOnes()
    {
        var many = Enumerable.Range(0, 30).Select(i => new ChatMessage("a", "Ann", $"{i}")).ToList();
        var closed = ChatLayout.Of(many, null, Fits);
        Assert.Equal((ChatLayout.MostLines, "Ann: 29"), (closed.Count, closed[^1].Text));
        var open = ChatLayout.Of(many, Typed("a line that is longer than one"), Fits);
        Assert.Equal((ChatLayout.MostLinesOpen, 2), (open.Count(l => !l.Typed), open.Count(l => l.Typed)));
    }
}
