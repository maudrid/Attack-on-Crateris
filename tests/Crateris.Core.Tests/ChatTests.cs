// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The chat (docs/plans/chat.md): what a message may be, how often they go,
/// the player's line and the messages shown, and the host sending each on to
/// everyone under its writer's own name.
/// </summary>
[Trait("Topic", "world")]
public class ChatTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly SystemCatalog Systems = SystemCatalog.Load(DataDir);

    private static HostSession NewHost() =>
        HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Map), "host", "Host", Systems, TestContent.Shapes);

    private static ChatMessage From(string name, string text) => new(name.ToLowerInvariant(), name, text);

    private static string[] Texts(IEnumerable<ChatMessage> messages) => messages.Select(m => m.Text).ToArray();

    // ------------------------------------------------------------ a message

    [Theory]
    [InlineData("Hello there", "Hello there")]
    [InlineData("  spaces   at\tboth ends\r\n", "spaces at both ends")]
    [InlineData("two\nlines\u2028three", "two lines three")]
    [InlineData("bell\a and nul\0!", "bell and nul !")]
    [InlineData("\u202Eturned\u202C \uFEFFround\u200B", "turned round")]
    [InlineData("na\u200Cme \U0001F469\u200D\U0001F680", "na\u200Cme \U0001F469\u200D\U0001F680")]   // the joiners stay
    [InlineData("Ünï ελ 星", "Ünï ελ 星")]
    [InlineData("a\uE000b", "ab")]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData(" \n\t ", null)]
    [InlineData("\u202E\u200B", null)]
    [InlineData("\u200D\u200C", null)]   // joiners with nothing to join
    public void AMessageIsOneLineWithNothingUnseenInIt(string? text, string? clean) => Assert.Equal(clean, ChatMessage.Clean(text));

    [Fact]
    public void AMessageHasAtMostTwoHundredCharactersWholeOnes()
    {
        Assert.Equal(new string('a', 200), ChatMessage.Clean(new string('a', 5000)));
        string rockets = string.Concat(Enumerable.Repeat("\U0001F680", 201));
        Assert.Equal(200, ChatMessage.Clean(rockets)!.EnumerateRunes().Count());
        Assert.Equal(rockets[..400], ChatMessage.Clean(rockets));
        // A writer's name is cleaned too, to a name's length, and never nothing.
        Assert.Equal(new ChatMessage("a", "Ann x", "Hi"), new ChatMessage("a", "\u202EAnn\u2028x\u200B", " Hi").Cleaned());
        Assert.Equal(new string('n', ChatMessage.MostNameChars), new ChatMessage("a", new string('n', 500), "Hi").Cleaned()!.From);
        Assert.Equal("?", new ChatMessage("a", "\u200B", "Hi").Cleaned()!.From);
        Assert.Equal("Ann", new PlayerChat().Show(new ChatMessage("a", "Ann\u200B", "Hi"))!.From);
        // A space that would be the last one isn't left at the end.
        Assert.Equal(new string('a', 199), ChatMessage.Clean(new string('a', 199) + " b"));
        Assert.Equal(new string('a', 198) + " b", ChatMessage.Clean(new string('a', 198) + " bc"));
        // Cleaned again, it's the same.
        string odd = ChatMessage.Clean("  a\u202E  b \n c ")!;
        Assert.Equal(odd, ChatMessage.Clean(odd));
    }

    [Fact]
    public void SoManyGoAtOnceThenOneAsEachIsOwed()
    {
        var rate = new ChatRate(3, 0.5);
        Assert.Equal(new[] { true, true, true, false, false }, Enumerable.Range(0, 5).Select(_ => rate.Take(100)));
        Assert.False(rate.Take(101.9));
        Assert.True(rate.Take(102));
        Assert.False(rate.Take(102));
        // However long the wait, no more than so many are owed.
        Assert.Equal(new[] { true, true, true, false }, Enumerable.Range(0, 4).Select(_ => rate.Take(10_000)));
        // A time before the last (none should come) owes nothing.
        Assert.False(rate.Take(5));
    }

    // ------------------------------------------------------------ the player's side

    [Fact]
    public void TheLineTypesSendsAndCloses()
    {
        var chat = new PlayerChat();
        Assert.Null(chat.Entry);
        Assert.Equal(PlayerChat.Pressed.Typing, chat.Press(TextKey.Select, "x"));   // closed: nothing
        Assert.Empty(chat.TakeSent());
        chat.Open();
        Assert.Equal(PlayerChat.Pressed.Typing, chat.Press(null, "Hi  al"));
        chat.Open();   // open already: as it was
        Assert.Equal("Hi  al", chat.Entry!.Text);
        chat.Press(null, "l");
        Assert.Equal(PlayerChat.Pressed.Sent, chat.Press(TextKey.Select, null));
        Assert.Null(chat.Entry);
        Assert.Equal(new[] { "Hi all" }, chat.TakeSent());
        Assert.Empty(chat.TakeSent());   // once
        // Esc sends nothing, nor does Enter on an empty line; both close it.
        chat.Open();
        Assert.Equal("", chat.Entry!.Text);
        chat.Press(null, "never mind");
        Assert.Equal(PlayerChat.Pressed.Closed, chat.Press(TextKey.Cancel, null));
        Assert.Null(chat.Entry);
        chat.Open();
        chat.Press(null, "  ");
        Assert.Equal(PlayerChat.Pressed.Sent, chat.Press(TextKey.Select, null));
        Assert.Null(chat.Entry);
        Assert.Empty(chat.TakeSent());
    }

    [Fact]
    public void TheLineTakesTwoHundredCharactersOfAnyScript()
    {
        var chat = new PlayerChat();
        chat.Open();
        for (int i = 0; i < 200; ++i)
            Assert.Equal(PlayerChat.Pressed.Typing, chat.Press(null, "\U0001F680"));
        Assert.Equal(PlayerChat.Pressed.Refused, chat.Press(null, "a"));
        Assert.Equal(200, chat.Entry!.Length);
        Assert.Equal(PlayerChat.Pressed.Refused, chat.Press(TextKey.Select, "a"));   // with an Enter too: not sent cut short
        Assert.Equal(200, chat.Entry!.Length);
        chat.Press(TextKey.Backspace, null);
        Assert.Equal(PlayerChat.Pressed.Typing, chat.Press(null, "a"));
        chat.Press(TextKey.Select, null);
        Assert.Equal(200, chat.TakeSent().Single().EnumerateRunes().Count());
    }

    [Fact]
    public void TooFastTheLineKeepsItsTextTillTheNextCanGo()
    {
        var chat = new PlayerChat();
        for (int i = 0; i < PlayerChat.Burst; ++i)
            Assert.True(chat.Say($"{i}"));
        Assert.False(chat.Say("one too many"));
        Assert.True(chat.Say(" "));   // nothing to send: never too fast
        chat.Open();
        chat.Press(null, "wait");
        Assert.Equal(PlayerChat.Pressed.TooFast, chat.Press(TextKey.Select, null));
        Assert.Equal("wait", chat.Entry!.Text);
        chat.Press(null, "!");
        chat.Advance(1 / PlayerChat.PerSecond);
        Assert.Equal(PlayerChat.Pressed.Sent, chat.Press(TextKey.Select, null));
        Assert.Equal(new[] { "0", "1", "2", "3", "4", "wait!" }, chat.TakeSent());
    }

    [Fact]
    public void AMessageShowsForAWhileAndWithTheLineOpenTheLastOnesDo()
    {
        var chat = new PlayerChat();
        Assert.Null(chat.Show(From("A", "\u202E")));
        Assert.Empty(chat.Messages);
        Assert.Equal(From("A", "one two"), chat.Show(From("A", "one\ntwo")));   // cleaned, whatever the host did
        chat.Advance(PlayerChat.ShownSeconds / 2);
        chat.Show(From("B", "three"));
        Assert.Equal(new[] { "one two", "three" }, Texts(chat.Shown));
        chat.Advance(PlayerChat.ShownSeconds / 2);
        Assert.Equal(new[] { "three" }, Texts(chat.Shown));
        chat.Advance(PlayerChat.ShownSeconds);
        Assert.Empty(chat.Shown);
        chat.Open();
        Assert.Equal(new[] { "one two", "three" }, Texts(chat.Shown));
        chat.Close();
        Assert.Empty(chat.Shown);
        // Many at once: the newest few, more of them with the line open, and so many kept.
        for (int i = 0; i < PlayerChat.MostKept + 7; ++i)
            chat.Show(From("A", $"{i}"));
        string[] Last(int n) => Enumerable.Range(PlayerChat.MostKept + 7 - n, n).Select(i => $"{i}").ToArray();
        Assert.Equal(Last(PlayerChat.MostShown), Texts(chat.Shown));
        chat.Open();
        Assert.Equal(Last(PlayerChat.MostShownOpen), Texts(chat.Shown));
        Assert.Equal(Last(PlayerChat.MostKept), Texts(chat.Messages));
    }

    // ------------------------------------------------------------ the session

    [Fact]
    public void AScriptsChatStepWritesOnceAndASaveLoadedKeepsTheChat()
    {
        var script = InputScript.Parse("none:1,chat:Hello all,thrust:2");
        var me = new PlayerSession(Systems, null, "me", 32, script);
        var log = new List<string>();
        me.Logged += log.Add;
        for (int i = 0; i < 4; ++i)
            me.NextInput(ShipInput.None);
        Assert.True(script.Done);
        Assert.Equal(new[] { "Hello all" }, me.Chat.TakeSent());
        foreach (var bad in new[] { "chat:", "chat: ", "chat", "chat:a:b" })
            Assert.Throws<ArgumentException>(() => InputScript.Parse(bad));

        me.ShowChat(From("Ann", "Hi"));
        me.ShowChat(From("Ann", " "));
        Assert.Equal(new[] { "Chat: Ann: Hi" }, log);
        me.Chat.Say("on its way");
        me.Chat.Open();
        me.Chat.Press(null, "half a l");
        var fresh = me.ForLoadedGame(1);
        Assert.Equal(new[] { "Hi" }, Texts(fresh.Chat.Shown));
        Assert.Equal("half a l", fresh.Chat.Entry!.Text);
        Assert.Equal(new[] { "on its way" }, fresh.Chat.TakeSent());
        // The time a message shows stands still while something hides the messages.
        fresh.Chat.Close();
        fresh.MessagesHidden = true;
        fresh.Advance(PlayerChat.ShownSeconds);
        Assert.Single(fresh.Chat.Shown);
        fresh.MessagesHidden = false;
        fresh.Advance(PlayerChat.ShownSeconds);
        Assert.Empty(fresh.Chat.Shown);
    }

    // A guest flying in hyperspace beside the host.
    private static PlayerSession Flying(HostSession host)
    {
        host.Hello(1, "a", "Ann", Protocol.Version);
        host.World.UndockShown("a");
        host.World.PutInHyperspace("a");
        var me = new PlayerSession(Systems, null, "a", 32);
        me.Observe(host.World.Snapshot());
        return me;
    }

    [ContentFact]
    public void WithTheLineOpenTheShipTakesNoKeysAndTheWorldGoesOn()
    {
        var host = NewHost();
        var me = Flying(host);
        Assert.Equal(ShipInput.Thrust, me.NextInput(ShipInput.Thrust));
        Assert.Contains("T: write to the other players", me.StatusLines());
        Assert.DoesNotContain(PlayerSession.ChatKeys, me.MessageLines());
        me.OpenChat();
        Assert.NotNull(me.Chat.Entry);
        Assert.Equal(ShipInput.None, me.NextInput(ShipInput.Thrust | ShipInput.Fire));
        Assert.Contains(PlayerSession.ChatKeys, me.MessageLines());
        Assert.False(host.World.HostPaused || host.World.StoryPaused);
        me.PressChat(null, "Hello");
        me.PressChat(TextKey.Select, null);
        Assert.Null(me.Chat.Entry);
        Assert.Equal(new[] { "Hello" }, me.Chat.TakeSent());
        Assert.Equal(ShipInput.Thrust, me.NextInput(ShipInput.Thrust));
    }

    [ContentFact]
    public void TIsALetterWhereTextIsTypedAndNothingUnderReallyQuit()
    {
        var me = Flying(NewHost());
        Assert.True(me.ChatHasKey);
        me.AskQuit();
        Assert.False(me.ChatHasKey);
        me.OpenChat();
        Assert.Null(me.Chat.Entry);
        me.PressMenu(MenuKey.Cancel);
        Assert.Null(me.QuitBox);
        // Over the flight menu it opens, and the menu's still there after.
        me.PressMenu(MenuKey.Cancel);
        Assert.NotNull(me.FlightMenu);
        me.OpenChat();
        Assert.NotNull(me.Chat.Entry);
        me.PressChat(TextKey.Cancel, null);
        Assert.NotNull(me.FlightMenu);
        // The game menu's Settings, its captain's name being typed.
        foreach (var key in new[] { MenuKey.Down, MenuKey.Down, MenuKey.Select, MenuKey.Down, MenuKey.Down, MenuKey.Down, MenuKey.Select,
                     MenuKey.Down, MenuKey.Down, MenuKey.Select })
            me.PressMenu(key);
        Assert.NotNull(me.NameEntry);
        Assert.False(me.ChatHasKey);
        me.PressName(TextKey.Cancel, null);
        Assert.True(me.ChatHasKey);
        // The intro has the keys, and a line open as it starts closes, as under the game over.
        me.OpenChat();
        me.Advance(0.1);
        Assert.NotNull(me.Chat.Entry);
        me.PlayIntro();
        me.Advance(0.1);
        Assert.Null(me.Chat.Entry);
        Assert.False(me.ChatHasKey);
    }

    [ContentFact]
    public void ALineOpenAsTheGameEndsClosesSoTheGameOverHasTheKeys()
    {
        var me = Flying(NewHost());
        me.OpenChat();
        me.ShowBattleNotice(new BattleNotice(BattleNoticeKind.GameOver));
        Assert.Equal(PlayerScreen.GameOver, me.Screen);
        me.Advance(0.1);
        Assert.Null(me.Chat.Entry);
        me.OpenChat();
        Assert.Null(me.Chat.Entry);
    }

    [ContentFact]
    public void AloneTheHostIsToldThereIsNoOneToWriteTo()
    {
        var host = NewHost();
        var me = new PlayerSession(Systems, null, "host", 32) { GuestCount = () => host.Guests, ChatReaders = () => host.GuestPeers.Count() };
        me.Observe(host.World.Snapshot());
        // The line opens (for the commands: CommandTests), but a message goes nowhere, kept in it.
        void Write(bool goes)
        {
            me.OpenChat();
            me.PressChat(null, "Hi");
            me.PressChat(TextKey.Select, null);
            Assert.Equal(goes, me.Chat.Entry is null);
            Assert.Equal(goes ? 1 : 0, me.Chat.TakeSent().Count);
            me.Chat.Close();
        }
        Write(goes: false);
        Assert.Equal(PlayerSession.ChatAlone, me.Notice);
        Assert.DoesNotContain("T: write to the other players", me.StatusLines());
        // One watching the intro reads nothing yet.
        Assert.Equal(JoinResult.Intro, host.Hello(1, "a", "Ann", Protocol.Version, intro: true).Result);
        Assert.Equal(1, me.GuestCount!());
        Write(goes: false);
        Assert.NotNull(host.GuestIntroShown(1));
        Write(goes: true);
        Assert.Equal(1, me.ForLoadedGame(1).ChatReaders!());
    }

    [ContentFact]
    public void WithTheLineOpenTheArrowsDontMoveTheLandingSite()
    {
        var host = NewHost();
        host.Hello(1, "a", "Ann", Protocol.Version);
        host.World.PutInOrbit("a", 82, 2, 1);
        var me = new PlayerSession(Systems, null, "a", 32);
        me.Observe(host.World.Snapshot());
        me.NextInput(ShipInput.None);
        me.PressMenu(MenuKey.Select);   // Scan
        for (int i = 0; i < 8 && me.OrbitMenu!.Selected != OrbitMenuItem.DispatchLander; ++i)
            me.PressMenu(MenuKey.Down);
        me.PressMenu(MenuKey.Select);
        Assert.True(me.OrbitMenu!.Picking);
        (int, int) Site() => (me.OrbitMenu!.Site!.X, me.OrbitMenu.Site.Y);
        var start = Site();
        me.OpenChat();
        me.Advance(0.5, HeldKeys.Right);
        Assert.Equal(start, Site());
        me.PressChat(TextKey.Cancel, null);
        me.Advance(0.5, HeldKeys.Right);
        Assert.NotEqual(start, Site());
    }

    [ContentFact]
    public void TooFastIsSaidAndTheTextKept()
    {
        var me = Flying(NewHost());
        for (int i = 0; i < PlayerChat.Burst; ++i)
            me.Chat.Say("x");
        me.OpenChat();
        me.PressChat(null, "more");
        me.PressChat(TextKey.Select, null);
        Assert.Equal("more", me.Chat.Entry!.Text);
        Assert.StartsWith("Not so fast", me.Notice);
    }

    // ------------------------------------------------------------ the host

    [ContentFact]
    public void TheHostSendsEachOnUnderItsWritersNameWhateverTheWorldIsDoing()
    {
        var host = NewHost();
        host.Hello(1, "a", "Ann", Protocol.Version);
        Assert.Equal(JoinResult.Intro, host.Hello(2, "b", "Bob", Protocol.Version, intro: true).Result);
        Assert.True(host.GuestChat(1, " Hello\nall "));
        Assert.True(host.OwnChat("Hi Ann"));
        Assert.Equal(new[] { new ChatMessage("a", "Ann", "Hello all"), new ChatMessage("host", "Host", "Hi Ann") }, host.TakeChat());
        Assert.Empty(host.TakeChat());   // once
        // Not from one watching the intro, a stranger or a player gone, nor with nothing in it.
        Assert.False(host.GuestChat(2, "early"));
        Assert.False(host.GuestChat(7, "who?"));
        Assert.False(host.GuestChat(1, "\u202E "));
        Assert.False(host.GuestChat(1, null!));
        Assert.Empty(host.TakeChat());
        // Under the host's pause and a story pause too.
        Assert.True(host.TogglePause());
        Assert.True(host.GuestChat(1, "paused?"));
        host.TogglePause();
        Assert.NotNull(host.World.StartStoryPause(host.World.Host, "a test's skip", 1));
        Assert.True(host.GuestChat(1, "a talk"));
        Assert.Equal(new[] { "paused?", "a talk" }, Texts(host.TakeChat()));
        host.GuestLeft(1);
        Assert.False(host.GuestChat(1, "gone"));
        Assert.Empty(host.TakeChat());
    }

    [ContentFact]
    public void AfterALoadInTheSessionAGuestWritesAgainOnceBackInTheGame()
    {
        var host = NewHost();
        host.Hello(1, "a", "\u202EAnn", Protocol.Version);
        string saved = host.SaveJson()!;
        Assert.True(host.GuestChat(1, "before"));
        Assert.Equal(new[] { 1L }, host.LoadInSession(saved, Systems, TestContent.Shapes));
        Assert.Equal(new[] { new ChatMessage("a", "Ann", "before") }, host.TakeChat());   // taken before the load: still sent on
        Assert.False(host.GuestChat(1, "between"));
        Assert.Empty(host.TakeChat());
        Assert.True(Protocol.Accepted(host.Hello(1, Protocol.EncodeHandshake(new Protocol.Hello("a", "Ann", false, host.Game)))!.Result));
        Assert.True(host.GuestChat(1, "after"));
        Assert.Equal(new[] { "after" }, Texts(host.TakeChat()));
    }

    [ContentFact]
    public void AGuestWritingTooFastIsCutShortAloneAndOnlySaidOnce()
    {
        double now = 50;
        var host = NewHost();
        host.Clock = () => now;
        var log = new List<string>();
        host.Logged += log.Add;
        host.Hello(1, "a", "Ann", Protocol.Version);
        host.Hello(2, "b", "Bob", Protocol.Version);
        Assert.Equal(HostChat.Burst, Enumerable.Range(0, 40).Count(i => host.GuestChat(1, $"{i}")));
        Assert.Equal(HostChat.Burst, host.TakeChat().Count);
        Assert.Single(log, l => l == "a writes too fast: messages dropped");
        Assert.True(host.GuestChat(2, "me too"));   // each has a rate of their own
        now += 1 / HostChat.PerSecond;
        Assert.True(host.GuestChat(1, "again"));
        Assert.False(host.GuestChat(1, "and again"));
        Assert.Equal(2, log.Count(l => l == "a writes too fast: messages dropped"));
        // Forgotten as they go.
        host.GuestLeft(1);
        host.Hello(1, "a", "Ann", Protocol.Version);
        Assert.Equal(HostChat.Burst, Enumerable.Range(0, 40).Count(i => host.GuestChat(1, $"{i}")));
        // What a player's own game lets go is never too fast for the host, bunched on the way or not.
        now += 60;
        var chat = new PlayerChat();
        for (int second = 0; second < 5; ++second)
        {
            while (chat.Say("x"))
            {
            }
            chat.Advance(1);
        }
        var sent = chat.TakeSent();
        Assert.Equal(PlayerChat.Burst + 4, sent.Count);
        Assert.All(sent, s => Assert.True(host.GuestChat(1, s)));
    }
}
