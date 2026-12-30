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

    private static readonly CommandChoice[] Some = Enumerable.Range(0, 12).Select(i => new CommandChoice($"P{i}", 6, i == 1 ? "has left" : i == 2 ? "a very long thing to say" : null)).ToArray();

    [Fact]
    public void ACommandsChoicesAreOverTheLineTheLitOneMarked()
    {
        var look = new CommandLook(Some[..3], "NAME");
        var lines = ChatLayout.Of(new[] { ChatMessage.Notice("Done.") }, Typed("/kick "), Fits, look, 1);
        Assert.Equal(new[]
        {
            new ChatLine("Done."),   // no writer
            new ChatLine("  P0", Inks: "    "),
            new ChatLine("> P1  has left", Inks: "lllldddddddddd"),
            new ChatLine("  P2", Inks: "    "),   // what it is doesn't fit
            new ChatLine("Say: /kick |NAME", 4, true, "            dddd"),
        }, lines);
        // Eight at a time, round the lit one, and how many there are; the messages give them their room.
        look = new CommandLook(Some);
        var first = ChatLayout.Of(Array.Empty<ChatMessage>(), Typed("/"), Fits, look, 0);
        Assert.Equal((10, "> P0", "  P7", "  (1 of 12)"), (first.Count, first[0].Text, first[7].Text, first[8].Text));
        var end = ChatLayout.Of(Array.Empty<ChatMessage>(), Typed("/"), Fits, look, 11);
        Assert.Equal((10, "> P11", "  (12 of 12)"), (end.Count, end[7].Text, end[8].Text));
        var many = Enumerable.Range(0, 30).Select(i => new ChatMessage("a", "Ann", $"{i}"));
        Assert.Equal(ChatLayout.MostLinesOpen + 1, ChatLayout.Of(many, Typed("/"), Fits, look, 0).Count);
        // A name wider than the place is cut.
        Assert.Equal("> " + new string('N', 18), ChatLayout.Of(Array.Empty<ChatMessage>(), Typed("/"), Fits, new CommandLook(new[] { new CommandChoice(new string('N', 40), 1) }), 0)[0].Text);
    }

    [Fact]
    public void WhatCantBeRightIsMarkedOverTheLinesItWrapsTo()
    {
        var lines = ChatLayout.Of(Array.Empty<ChatMessage>(), Typed("/kick someone  not here"), Fits, new CommandLook(Array.Empty<CommandChoice>(), Wrong: 6));
        Assert.Equal(new[] { new ChatLine("Say: /kick someone", 4, true, "           wwwwwww"), new ChatLine("not here|", 0, true, "www wwww ") }, lines);
    }
}
