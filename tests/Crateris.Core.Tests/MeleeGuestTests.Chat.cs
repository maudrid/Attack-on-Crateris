// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Melee;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.World;
using Xunit;

namespace Crateris.Core.Tests;

// The chat in Super Melee (docs/plans/chat.md, item 3): the host's melee and its guests' together.
public sealed partial class MeleeGuestTests
{
    // What the Godot layer does each frame with what's been written: how many messages went to everyone.
    private static int Relay(Table t)
    {
        foreach (var g in t.Guests.Where(g => !g.Gone))
            foreach (string text in g.Melee.Chat.TakeSent())
                t.Host.GuestChat(g.Peer, text);
        foreach (string text in t.Host.Chat.TakeSent())
            t.Host.OwnChat(text);
        var messages = t.Host.TakeChat();
        foreach (var message in messages)
        {
            t.Host.ShowChat(message);
            foreach (long peer in t.Host.GuestPeers)
                t.Guests.Single(g => g.Peer == peer && !g.Gone).Melee.ShowChat(message);
        }
        return messages.Count;
    }

    private static void Write(MeleeSession melee, string text)
    {
        melee.OpenChat();
        Assert.NotNull(melee.Chat.Entry);
        melee.PressChat(null, text);
        melee.PressChat(TextKey.Select, null);
        Assert.Null(melee.Chat.Entry);
    }

    private static string[] Read(MeleeSession melee) => melee.Chat.Messages.Select(m => $"{m.From}: {m.Text}").ToArray();

    [Fact]
    public void AMeleesHostSetsHowManyMayBeInIt()
    {
        var t = new Table();
        var commands = new ChatCommands(t.Host);
        Assert.Equal(new[] { "players" }, t.Host.Settings.Select(s => s.Name));
        t.Join("Ann");
        Assert.Equal("Up to 2 may be in the game now.", Assert.Single(commands.Run("/set players 2").Lines));
        Assert.Equal((2, 2), (t.Host.Listed!.Players, t.Host.Listed.Seats));
        Assert.StartsWith("There's no such setting", Assert.Single(commands.Run("/set day 60").Lines));
        // One in it keeps their place on a new connection for a dead one; no one else gets in.
        Assert.Equal(JoinResult.Full, t.Hello(20, "bob", "Bob").Result);
        commands.Run("/set players 3");
        Assert.Equal(JoinResult.Joined, t.Hello(20, "bob", "Bob").Result);
        commands.Run("/set players 1");
        t.Clock += HostConnections.SilentSeconds + 1;
        Assert.Equal(JoinResult.Joined, t.Hello(21, "bob", "Bob").Result);
        Assert.Equal(JoinResult.Full, t.Hello(22, "cy", "Cy").Result);
        // Nothing's left to set where no one can join.
        t.Host.HostScreen = new HostScreen(24642, "InUse", Array.Empty<string>(), false, again: true);
        Assert.Equal("There's nothing to set: friends can't join this game.", Assert.Single(commands.Run("/set").Lines));
        Assert.Equal("There's nothing to set: friends can't join this game.", Assert.Single(commands.Run("/set players 2").Lines));
    }

    [Fact]
    public void EveryoneInAMeleeReadsWhatAnyoneWritesOnTheSetupScreenInABattleAndUnderThePause()
    {
        var (t, ann) = InPick();
        var bob = t.Join("Bob", second: "Beth");   // watching, and nothing said to him of what was written before
        t.Settle();
        Write(ann.Melee, " good  luck ");
        Assert.Equal(1, Relay(t));
        t.Play("fire,until:battle,none:20", "right,fire,until:battle,none:20");
        Write(t.Host, "you too");
        Relay(t);
        Assert.True(t.Host.TogglePause());
        t.Settle();
        Assert.True(ann.Melee.Paused);
        Write(bob.Melee, "a pause?");
        Write(ann.Melee, "yes");
        Relay(t);
        var said = new[] { "Ann: good luck", "Hal: you too", "Bob: a pause?", "Ann: yes" };
        Assert.Equal(said.Order(), Read(t.Host).Order());   // (those of one frame in the order they came)
        Assert.Equal(Read(t.Host), Read(ann.Melee));
        Assert.Equal(Read(t.Host), Read(bob.Melee));
        Assert.Contains("Chat: Hal: you too", ann.Log);
        Assert.Equal(new[] { "ann", "the-host" }, ann.Melee.Chat.Messages.Take(2).Select(m => m.FromId));
        // One who joins later doesn't get them, and one gone gets no more.
        t.Host.TogglePause();
        t.Leave(ann);
        var cid = t.Join("Cid");
        Write(t.Host, "hello Cid");
        Relay(t);
        Assert.Equal(new[] { "Hal: hello Cid" }, Read(cid.Melee));
        Assert.Equal(4, ann.Melee.Chat.Messages.Count);
    }

    [Fact]
    public void TIsTheChatsAnywhereInAMeleeButInATeamsNameAndUnderReallyQuit()
    {
        var t = new Table();
        // Nobody else in it: the line opens, for the commands, and a message's Enter is told so, its text kept.
        Assert.True(t.Host.ChatHasKey);
        t.Host.OpenChat();
        t.Host.PressChat(null, "hello?");
        t.Host.PressChat(TextKey.Select, null);
        Assert.Equal("hello?", t.Host.Chat.Entry?.Text);
        Assert.Equal(PlayerChat.Alone, t.Host.Line);
        t.Host.PressChat(TextKey.Cancel, null);
        var ann = t.Join("Ann");
        Assert.False(ann.Melee.ChatHasKey);   // black: nothing's known of the melee yet
        ann.Melee.OpenChat();
        Assert.Null(ann.Melee.Chat.Entry);
        t.Settle();
        Assert.True(ann.Melee.ChatHasKey);
        // A team's name being typed: a letter.
        t.Play("cancel,down,down,down,down,down,select", (string?)null);
        Assert.Equal(MeleeSetupState.Name, t.Host.Setup.State);
        Assert.False(t.Host.ChatHasKey);
        t.Host.OpenChat();
        Assert.Null(t.Host.Chat.Entry);
        t.Play("select,none:3", (string?)null);
        Assert.True(t.Host.ChatHasKey);
        // "Really Quit?".
        t.Host.AskQuit();
        for (int i = 0; i < 4; ++i)
        {
            Assert.False(t.Host.ChatHasKey);   // from the F10 on, the box not up yet
            t.Step();
        }
        Assert.NotNull(t.Host.Quit);
        t.Host.Close();
        Assert.False(t.Host.ChatHasKey);
    }

    [Fact]
    public void ALineOpenGoesOnFromTheSetupScreenIntoTheBattleAndCanOpenAtItsGameOver()
    {
        var t = new Table(Opened with { Top = Opened.Top with { Team = Team("One", MeleeShip.Shofixti) } });
        var ann = t.Join("Ann");
        t.Play("until:ready", TakeTop + ",until:playing,select");
        ann.Melee.OpenChat();
        ann.Melee.PressChat(null, "wait");
        t.Play("select,until:pick,fire", "until:pick,right,fire,until:battle");
        Assert.Equal("wait", ann.Melee.Chat.Entry!.Text);
        ann.Melee.PressChat(TextKey.Cancel, null);
        Assert.Equal(0, Relay(t));
        t.Kill(Top);
        t.Until(() => t.Host.Pick!.State == MeleePickState.Over && ann.Melee.Pick!.State == MeleePickState.Over);
        Write(ann.Melee, "gg");
        Write(t.Host, "gg");
        Assert.Equal(2, Relay(t));
        t.Run(24);
        Assert.Equal((MeleePickState.Over, MeleePickState.Over), (t.Host.Pick!.State, ann.Melee.Pick!.State));   // still up: what's typed is none of its keys
    }

    [Fact]
    public void TheLineBesideTheScreenSaysTheChatsKeysWhileItIsOpenAndAnEnterTooSoonIsSaidOnce()
    {
        var t = new Table();
        var ann = t.Join("Ann");
        t.Settle();
        string sides = ann.Melee.Line!;
        for (int i = 0; i < PlayerChat.Burst; ++i)
            Write(ann.Melee, $"{i}");
        ann.Melee.OpenChat();
        Assert.Equal(PlayerChat.Keys, ann.Melee.Line);
        ann.Melee.PressChat(null, "/h");
        Assert.Equal(PlayerChat.CommandKeys, ann.Melee.Line);
        ann.Melee.PressChat(TextKey.Backspace, null);
        ann.Melee.PressChat(TextKey.Backspace, null);
        ann.Melee.PressChat(null, "more");
        ann.Melee.Heard.Take();
        ann.Melee.PressChat(TextKey.Select, null);
        ann.Melee.PressChat(TextKey.Select, null);
        Assert.Equal(PlayerChat.TooSoon, ann.Melee.Line);
        Assert.Equal("more", ann.Melee.Chat.Entry!.Text);
        Assert.Equal(2, ann.Melee.Heard.Take().Count(c => c.Kind == SoundCueKind.Menu));
        t.Run(24);   // a second on, one more goes
        ann.Melee.PressChat(TextKey.Select, null);
        Assert.Null(ann.Melee.Chat.Entry);
        t.Run(24 * 20);
        Assert.Equal(sides, ann.Melee.Line);
        Assert.Equal(PlayerChat.Burst + 1, Relay(t));
        // Shown for as long as in a story game.
        Assert.Equal(PlayerChat.MostShown, ann.Melee.Chat.Shown.Count);
        t.Run(24 * 9);
        Assert.NotEmpty(ann.Melee.Chat.Shown);
        t.Run(24 * 2);
        Assert.Empty(ann.Melee.Chat.Shown);
    }

    [Fact]
    public void MessagesPassInTheHostsPauseTooAndARefusalMakesNoSoundThere()
    {
        var (t, ann) = InBattle();
        Write(ann.Melee, "hi");
        Relay(t);
        t.Host.TogglePause();
        t.Leave(ann);
        t.Host.Heard.Take();
        t.Host.OpenChat();
        t.Host.PressChat(null, "gone?");
        t.Host.PressChat(TextKey.Select, null);
        Assert.StartsWith(PlayerChat.Alone, t.Host.Line!.Split('\n')[^1]);
        t.Host.PressChat(TextKey.Cancel, null);
        Assert.Empty(t.Host.Heard.Take());   // else it would sound as the pause ends
        Assert.NotEmpty(t.Host.Chat.Shown);
        t.Run(24 * 11);
        Assert.True(t.Host.Paused);
        Assert.Empty(t.Host.Chat.Shown);
    }

    [Fact]
    public void ACharacterTooManyIsRefusedWithASoundButNotWhereTheGameWaitsForThem()
    {
        var (t, ann) = InPick();
        int Refused(MeleeSession melee)
        {
            melee.OpenChat();
            melee.PressChat(null, new string('x', ChatMessage.MostChars));
            melee.Heard.Take();
            melee.PressChat(null, "y");
            Assert.Equal(ChatMessage.MostChars, melee.Chat.Entry!.Text.Length);
            melee.PressChat(TextKey.Cancel, null);
            return melee.Heard.Take().Count(c => c.Kind == SoundCueKind.Menu);
        }
        Assert.Equal(0, Refused(t.Host));   // a battle starts, and goes on after a pick, once the menus' sounds are over
        // F10 in a battle: T isn't the chat's before the box is up either.
        t.Play("fire,until:battle,none:20", "right,fire,until:battle,none:20");
        Assert.Equal((1, 1), (Refused(t.Host), Refused(ann.Melee)));
        t.Host.AskQuit();
        Assert.False(t.Host.ChatHasKey);
        t.Run(3);
        Assert.NotNull(t.Host.Quit);
        Assert.False(t.Host.ChatHasKey);
        t.Play("select", (string?)null);   // No
        t.Run(3);
        Assert.True(t.Host.ChatHasKey);
    }

    [Fact]
    public void APauseRightAfterF10LeavesTheChatItsKey()
    {
        var (t, _) = InBattle();
        t.Host.AskQuit();
        Assert.False(t.Host.ChatHasKey);
        Assert.True(t.Host.TogglePause());   // the box not up yet: it waits for the pause's end
        t.Run(24);
        Assert.Null(t.Host.Quit);
        Assert.True(t.Host.ChatHasKey);
        t.Host.OpenChat();
        t.Host.TogglePause();
        t.Until(() => t.Host.Quit is not null, 48);
        t.Host.PressChat(TextKey.Cancel, null);   // the line, over the box, has the keys first
        Assert.NotNull(t.Host.Quit);
        Assert.False(t.Host.ChatHasKey);
    }

    [Fact]
    public void AScriptWaitsForThePause()
    {
        var (t, ann) = InBattle();
        ann.Script = MeleeScript.Parse("until:paused,chat:paused?");
        t.Run(20);
        Assert.Equal(0, Relay(t));
        t.Host.TogglePause();
        t.Run(5);
        Assert.Equal(1, Relay(t));
    }

    [Fact]
    public void TheHostTakesNothingFromStrangersNorTooMuchFromAGuest()
    {
        var t = new Table();
        t.Join("\u202EAnn");
        t.Join("Bob");
        Assert.False(t.Host.GuestChat(999, "who?"));
        Assert.False(t.Host.GuestChat(100, " \n "));
        Assert.False(t.Host.GuestChat(100, null!));
        Assert.False(t.Host.OwnChat(""));
        Assert.True(t.Host.GuestChat(100, "one"));
        Assert.Equal(new[] { "Ann" }, t.Host.TakeChat().Select(m => m.From));   // cleaned
        t.Clock += 60;
        Assert.Equal(HostChat.Burst, Enumerable.Range(0, 40).Count(i => t.Host.GuestChat(100, $"{i}")));
        Assert.Single(t.Log, l => l.EndsWith("writes too fast: messages dropped", StringComparison.Ordinal));
        Assert.True(t.Host.GuestChat(101, "me too"));
        Assert.Equal(HostChat.Burst + 1, t.Host.TakeChat().Count);
        t.Host.GuestLeft(101);
        Assert.False(t.Host.GuestChat(101, "gone"));
        Assert.Equal(new[] { 100L }, t.Host.GuestPeers);
        // How fast one wrote is forgotten as they go.
        Assert.False(t.Host.GuestChat(100, "more"));
        t.Host.GuestLeft(100);
        Assert.Equal(JoinResult.Joined, t.Hello(100, "ann", "Ann").Result);
        Assert.True(t.Host.GuestChat(100, "back"));
    }

    [Fact]
    public void AScriptWritesWithoutTheLine()
    {
        var t = new Table();
        var ann = t.Join("Ann");
        t.Play("until:joined,chat:hello  Ann ,none:1", "none:2,chat:hi: you");
        Assert.Equal(2, Relay(t));
        Assert.Equal(new[] { "Ann: hi: you", "Hal: hello Ann" }, Read(ann.Melee).Order());
        Assert.Throws<ArgumentException>(() => MeleeScript.Parse("chat:"));
    }

    [Fact]
    public void TheHostKicksAndBansInAMeleeInABattleToo()
    {
        var (t, ann) = InPick();
        var bob = t.Join("Bob");
        t.Settle();
        Assert.Equal(new LobbyGame("Hal", GameMode.Melee, 0, 3, t.Host.MaxPlayers, false, Protocol.Version), t.Host.Listed);
        Assert.DoesNotContain(new ChatCommands(t.Host).Run("/help").Lines, l => l.StartsWith("/allow"));   // (no one's ship is kept)
        Write(ann.Melee, "/kick Hal");
        Assert.Equal(new[] { ChatMessage.Notice("Only the host can use /kick.") }, ann.Melee.Chat.TakeAnswers());

        // Ann, who has the top side: out as one who left, her side the computer's, and everyone's told.
        t.Play("fire,until:battle,none:20", "right,fire,until:battle,none:20");
        Write(t.Host, "/kick ann");
        ann.Gone = true;
        Assert.Equal(1, Relay(t));
        Assert.Equal(new[] { ": Ann was removed by the host." }, Read(bob.Melee));
        Assert.Equal(new[] { new PutOutGuest(ann.Peer, false, null) }, t.Host.TakePutOut());
        Assert.False(t.Host.InGame(ann.Peer));
        Assert.True(t.Host.Battle!.Sides[Top].Computer);
        // Nothing more is taken from her connection; closed, she may come back on another.
        Assert.Null(t.Host.Greeted(ann.Peer, new Protocol.Hello("ann", "Ann", false)));
        t.Host.GuestLeft(ann.Peer);
        Assert.Equal(JoinResult.Joined, t.Hello(300, "ann", "Ann").Result);

        // Bob for good, and once he has left Ann too.
        Write(t.Host, "/ban Bob");
        bob.Gone = true;
        Assert.Equal(new[] { new PutOutGuest(bob.Peer, true, null) }, t.Host.TakePutOut());
        t.Host.GuestLeft(bob.Peer);
        t.Host.GuestLeft(300);
        Write(t.Host, "/ban Ann 2h");
        foreach (var (id, name) in new[] { ("bob", "Bob"), ("ann", "Ann") })
        {
            var refused = t.Hello(400, id, name);
            Assert.Equal((JoinResult.Banned, GameMode.Melee), (refused.Result, refused.Mode));
        }
        Assert.Equal(2, t.Host.BanLines.Count);
        Write(t.Host, "/unban Bob");
        Assert.Equal(JoinResult.Joined, t.Hello(500, "bob", "Bob").Result);
    }
}
