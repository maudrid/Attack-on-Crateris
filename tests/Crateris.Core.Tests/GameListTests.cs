// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Content;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;
using Crateris.Presentation;

namespace Crateris.Core.Tests;

/// <summary>Join a game's list of open games (docs/plans/online-lobby.md, "Joining: Join a game"): when it's asked for, its keys, what a game picked does, and how it's drawn.</summary>
[Trait("Topic", "world")]
public class GameListTests
{
    private static readonly LobbyAddress Service = LobbyAddress.TryParse("lobby.example.org")!;

    private static OpenGame Game(string name, int? ping = 30, int players = 1, bool password = false, int protocol = Protocol.Version, GameMode mode = GameMode.Story, string? continent = "EU") =>
        new($"id-{name}", new LobbyGame(name, mode, mode == GameMode.Story ? 2156 : 0, players, 4, password, protocol), continent, ping);

    // A service's answers, given by hand.
    private sealed class Lobby
    {
        public List<TaskCompletionSource<IReadOnlyList<OpenGame>>> Asked { get; } = new();
        public GameList List { get; }
        public double Now { get; set; } = 1000;

        public Lobby() => List = new GameList(Service, service =>
        {
            Assert.Same(Service, service);
            Asked.Add(new());
            return Asked[^1].Task;
        });

        public void Answer(params OpenGame[] games)
        {
            Asked[^1].SetResult(games);
            Assert.True(List.Tick(Now));
        }
    }

    private static JoinScreen Screen(Lobby lobby, string name = "Gus") => new("K7M 2QX@lobby.example.org", "24642", name, null, new LobbyUse(Service), lobby.List);

    private static void To(JoinScreen s, string host)
    {
        for (int i = 0; s.List!.Lit?.Game.Name != host; ++i)
        {
            Assert.True(i < 200, $"no game of {host}'s");
            s.Press(TextKey.Down);
        }
    }

    [Fact]
    public void ItsAskedForAsItOpensEveryFifteenSecondsAndNoMoreAfterTwoMinutesWithoutAKey()
    {
        var lobby = new Lobby();
        Assert.Equal(GameList.Looking, lobby.List.Instead);
        Assert.False(lobby.List.Tick(lobby.Now));
        Assert.Single(lobby.Asked);
        lobby.Now += 60;
        Assert.False(lobby.List.Tick(lobby.Now));
        Assert.Single(lobby.Asked);   // (one at a time)
        lobby.Answer();
        Assert.Equal(GameList.None, lobby.List.Instead);
        Assert.Equal(2, lobby.Asked.Count);   // (it was time to again)
        lobby.Answer();
        lobby.Now += GameList.Every - 0.1;
        lobby.List.Tick(lobby.Now);
        Assert.Equal(2, lobby.Asked.Count);
        lobby.List.Refresh();
        lobby.List.Tick(lobby.Now);
        Assert.Equal(3, lobby.Asked.Count);
        lobby.Answer();
        // Idle from the first frame on; a key, and it goes on at once.
        lobby.Now = 1000 + GameList.Idle;
        lobby.List.Tick(lobby.Now);
        Assert.Equal(3, lobby.Asked.Count);
        lobby.List.Heard();
        lobby.List.Tick(lobby.Now, shown: false);
        Assert.Equal(3, lobby.Asked.Count);   // (not under the lines, or while joining)
        lobby.List.Tick(lobby.Now);
        Assert.Equal(4, lobby.Asked.Count);
    }

    [Fact]
    public void ThoseThatCanBeJoinedComeFirstAndTheLightStaysOnItsGame()
    {
        var lobby = new Lobby();
        var s = Screen(lobby);
        s.Tick(lobby.Now);
        var full = Game("Talana", players: 4);
        var other = Game("Burton", protocol: Protocol.Version + 1);
        lobby.Answer(full, other, Game("Zelnick"), Game("Hayes", 110));
        Assert.Equal(new[] { "Zelnick", "Hayes", "Talana", "Burton" }, s.List!.Games.Select(g => g.Game.Name));
        To(s, "Hayes");
        Assert.Equal("Hayes, about 110 ms away.", s.List.Under);
        s.List.Refresh();
        s.Tick(lobby.Now);
        lobby.Answer(Game("Fwiffo", 10), Game("Zelnick"), Game("Hayes", 160), full);
        Assert.Equal(("Hayes", "Hayes, about 160 ms away: battles will lag."), (s.List.Lit!.Game.Name, s.List.Under));
        // Its game gone, it isn't on another: an Enter just coming would join that.
        s.List.Refresh();
        s.Tick(lobby.Now);
        lobby.Answer(Game("Fwiffo", null));
        Assert.Equal(ListLine.Refresh, s.List.Focus);
        s.Press(TextKey.Up);
        Assert.Equal("Fwiffo, no telling how far away.", s.List.Under);
        // Not reached once more: the games stay, and it's said.
        s.List.Refresh();
        s.Tick(lobby.Now);
        lobby.Asked[^1].SetException(new LobbyException(LobbyTrouble.NoAnswer, "x"));
        Assert.True(s.Tick(lobby.Now));
        s.Press(TextKey.Down);
        Assert.Equal(("Couldn't get the list. A code or an address may still work.", null), (s.List.Under, s.List.Instead));
    }

    [Theory]
    [InlineData(LobbyTrouble.NoAnswer, "Couldn't get the list. A code or an address may still work.")]
    [InlineData(LobbyTrouble.OtherVersion, "Its own words. A code or an address may still work.")]
    public void AListThatCantBeHadIsSaidInItsPlace(LobbyTrouble trouble, string said)
    {
        var lobby = new Lobby();
        lobby.List.Tick(lobby.Now);
        lobby.Asked[0].SetException(new LobbyException(trouble, "Its own words."));
        Assert.True(lobby.List.Tick(lobby.Now));
        Assert.Equal(said, lobby.List.Instead);
    }

    [Fact]
    public void WhatMayBeBehindTheListNotComingIsSaidInItsPlace()
    {
        var asked = new TaskCompletionSource<IReadOnlyList<OpenGame>>();
        var network = new NetworkUse("tun0", new[] { new NetworkCard("tun0", new[] { "10.8.0.5" }) });
        var menu = MainMenu.AfterGame(null);
        (menu.Lobby, menu.AskList, menu.ListHint) = (() => new LobbyUse(Service), _ => asked.Task, network.HintAt);
        for (int i = 0; menu.Phase != MainMenuPhase.Menu && i < 1000; ++i)
            menu.Advance(14);
        foreach (var key in new[] { MenuKey.Select, MenuKey.Right, MenuKey.Select })
            menu.Press(key);
        var list = menu.Join!.List!;
        list.Tick(0);
        asked.SetException(new LobbyException(LobbyTrouble.NoAnswer, "x"));
        Assert.True(list.Tick(1));
        Assert.Equal("Couldn't get the list. Only the network tun0 is used, as chosen in Setup: Automatic there may do better.", list.Instead);
    }

    [Fact]
    public void TheKeysGoThroughTheLinesAndThePages()
    {
        var lobby = new Lobby();
        var list = lobby.List;
        list.Tick(lobby.Now);
        // Without games: the lines alone, round.
        Assert.Equal(new[] { ListLine.Name, ListLine.Refresh, ListLine.Cancel, ListLine.Code }, Enumerable.Range(0, 4).Select(_ => { list.Move(TextKey.Down); return list.Focus; }));
        Assert.Equal(new[] { ListLine.Cancel, ListLine.Refresh, ListLine.Name, ListLine.Code }, Enumerable.Range(0, 4).Select(_ => { list.Move(TextKey.Up); return list.Focus; }));
        Assert.False(list.Move(TextKey.PageDown));
        lobby.Answer(Enumerable.Range(0, 8).Select(i => Game($"H{i}")).ToArray());
        Assert.Equal((0, 2, 6), (list.Page, list.Pages, list.Shown.Count));
        list.Move(TextKey.Down);
        for (int i = 0; i < 8; ++i)
        {
            list.Move(TextKey.Down);
            Assert.Equal($"H{i}", list.Lit!.Game.Name);
            Assert.Contains(list.Lit, list.Shown);
        }
        Assert.Equal((1, 2), (list.Page, list.Shown.Count));
        list.Move(TextKey.Down);
        Assert.Equal((ListLine.Refresh, 1), (list.Focus, list.Page));
        list.Move(TextKey.Right);
        Assert.Equal(ListLine.Cancel, list.Focus);
        list.Move(TextKey.Left);
        list.Move(TextKey.Up);
        Assert.Equal("H7", list.Lit!.Game.Name);
        list.Move(TextKey.PageUp);
        Assert.Equal("H0", list.Lit!.Game.Name);
        list.Move(TextKey.PageDown);
        Assert.Equal("H6", list.Lit!.Game.Name);
        list.Move(TextKey.PageDown);
        Assert.Equal("H7", list.Lit!.Game.Name);
        Assert.False(list.Move(TextKey.Left));
    }

    [Fact]
    public void AGameIsJoinedByEnterAndWhatComesOfItGoesBackToTheList()
    {
        var lobby = new Lobby();
        var s = Screen(lobby);
        Assert.Equal((JoinState.List, true), (s.State, s.Listing));
        s.Tick(lobby.Now);
        lobby.Answer(Game("Zelnick"), Game("Talana", players: 4), Game("Burton", protocol: 1));
        To(s, "Zelnick");
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.Equal((Game("Zelnick"), Service, "Gus", null), (s.Target!.Listed, s.Target.Service, s.Target.Name, s.Target.Password));
        Assert.True(s.Target.ByLobby);
        Assert.Equal($"Joining Zelnick's game...\n{JoinScreen.CancelHint}", s.Message);
        Assert.Equal("Zelnick's game", s.Target.Game);
        lobby.Now += 60;
        s.Tick(lobby.Now);
        Assert.Single(lobby.Asked);   // (not meanwhile)
        // Given up; then refused, the list asked for again after.
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
        Assert.Equal((JoinState.List, "Zelnick"), (s.State, s.List!.Lit!.Game.Name));
        s.Press(TextKey.Select);
        Assert.True(s.Failed("The game has closed."));
        Assert.Equal(JoinPress.None, s.Press(TextKey.Down));
        Assert.Equal(JoinPress.Back, s.Press(TextKey.Select));
        Assert.Equal((JoinState.List, null), (s.State, s.Message));
        s.Tick(lobby.Now);
        Assert.Equal(2, lobby.Asked.Count);
        // One that can't be joined says why.
        foreach (var (host, why) in new[] { ("Talana", "Talana's game is full."), ("Burton", "Burton plays another version of the game.") })
        {
            To(s, host);
            Assert.Equal(why, s.List.Under);
            Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
            Assert.Equal((JoinState.Problem, why), (s.State, s.Message));
            s.Press(TextKey.Cancel);
            Assert.Equal(JoinState.List, s.State);
        }
        Assert.Equal(JoinPress.Leave, s.Press(TextKey.Cancel));
    }

    [Fact]
    public void AGamesPasswordIsAskedForBeforeItsJoinedAndAgainIfItsWrong()
    {
        var lobby = new Lobby();
        var s = Screen(lobby);
        s.Tick(lobby.Now);
        lobby.Answer(Game("Zelnick", password: true));
        To(s, "Zelnick");
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
        Assert.Equal((JoinState.Password, "Zelnick's game has a password."), (s.State, s.Message));
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
        Assert.Equal(JoinState.List, s.State);
        s.Press(TextKey.Select);
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select, "swordfish"));
        Assert.Equal("swordfish", s.Target!.Password);
        Assert.True(s.AskPassword("Wrong password."));
        Assert.Equal("swordfish", s.Entry!.Text);
        Assert.NotNull(s.Target.Listed);
    }

    [Fact]
    public void TheLinesOfACodeAndTheNameAreOpenedFromIt()
    {
        var lobby = new Lobby();
        var s = Screen(lobby);
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
        Assert.Equal((JoinState.Lines, false, JoinWidget.Host), (s.State, s.Listing, s.Focus));
        s.Tick(lobby.Now);
        Assert.Empty(lobby.Asked);
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Cancel));   // back to the list, not to the menu
        Assert.Equal((JoinState.List, true), (s.State, s.Listing));
        s.Press(TextKey.Select);
        s.Press(TextKey.Up);
        Assert.Equal((JoinPress.Changed, JoinWidget.Cancel), (s.Press(TextKey.Select), s.Focus));
        Assert.Equal(JoinState.List, s.State);
        // What's wrong with a code is put right on its lines; a join refused goes back to the list.
        s.Press(TextKey.Select);
        for (int i = 0; s.Focus != JoinWidget.Connect; ++i)
        {
            Assert.True(i < 10);
            s.Press(TextKey.Down);
        }
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
        Assert.Equal(JoinState.Lines, s.State);
        s.Press(TextKey.Select);
        s.Failed("No game has that code.");
        Assert.Equal((JoinPress.Back, JoinState.List), (s.Press(TextKey.Cancel), s.State));
        // The name.
        s.Press(TextKey.Down);
        s.Press(TextKey.Select);
        Assert.Equal((JoinState.Editing, true, "Gus"), (s.State, s.Listing, s.Entry!.Text));
        s.Press(TextKey.Select, "tav");
        Assert.Equal((JoinState.List, "Gustav", ListLine.Name), (s.State, s.Name, s.List!.Focus));
        Assert.Contains("> Your name: Gustav <", s.Describe());
    }

    [Fact]
    public void TheMainMenuShowsTheListOnlyWithAServiceToAsk()
    {
        foreach (var (lobby, listed) in new[] { (new LobbyUse(Service), true), (new LobbyUse(), true), (new LobbyUse(Service, LobbyUse.OffInSetup), false) })
        {
            var menu = MainMenu.AfterGame(null);
            menu.Lobby = () => lobby;
            menu.AskList = _ => new TaskCompletionSource<IReadOnlyList<OpenGame>>().Task;
            for (int i = 0; menu.Phase != MainMenuPhase.Menu; ++i)
            {
                Assert.True(i < 1000);
                menu.Advance(14);
            }
            menu.Press(MenuKey.Select);
            menu.Press(MenuKey.Right);
            menu.Press(MenuKey.Select);
            Assert.Equal(listed, menu.Join!.List is not null);
            Assert.Equal(JoinPress.Leave, menu.PressJoin(TextKey.Cancel));
        }
    }

    // ------------------------------------------------------------ how it's drawn

    private static string Words(DrawnText d) => string.Concat(d.Layout.Glyphs.Select(g => char.ConvertFromUtf32(g.Glyph.Char)));

    [ContentFact]
    public void ItsDrawnInItsBoxWhateverTheGamesSay()
    {
        var d = TestContent.With(p => new GameListDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")));
        var lobby = new Lobby();
        var s = Screen(lobby, new string('w', 40));
        DrawnMenu Inside()
        {
            var drawn = d.Dialog(s);
            Assert.All(drawn.Rects, r => Assert.True(r.X >= 0 && r.X + r.Width <= 320 && r.Y >= 0 && r.Y + r.Height <= 240, $"{r}"));
            Assert.All(drawn.Texts.Where(t => t.Layout.Glyphs.Count > 0), t => Assert.True(t.Layout.X >= 8 + 5 && t.Layout.X + t.Layout.Width <= 8 + GameListDrawing.Width - 5, $"{Words(t)}: {t.Layout}"));
            return drawn;
        }
        Assert.Contains(GameList.Looking, Inside().Texts.Select(Words));
        s.Tick(lobby.Now);
        lobby.Answer(Enumerable.Range(0, 5).Select(i => Game(new string('w', 31) + i, 9990, password: true, mode: i == 1 ? GameMode.Melee : GameMode.Story, continent: "AN"))
            .Append(Game("Hayes", null, continent: null)).Append(Game("Zelnick")).Append(Game("Talana", players: 4)).ToArray());
        var texts = Inside().Texts.Select(Words).ToList();
        Assert.Contains("JOIN A GAME", texts);
        Assert.Contains("lobby.example.org", texts);
        Assert.Contains("Super Melee", texts);
        Assert.Contains("Antarctica", texts);
        Assert.Contains("1/2", texts);
        Assert.Contains(GameList.PasswordMark, texts);
        Assert.Equal(5, texts.Count(t => t == "*"));
        s.Press(TextKey.Down);
        s.Press(TextKey.Down);
        Assert.Contains(Inside().Texts, t => t.Color == OrbitScreenText.ConfirmHighlight && Words(t) == "~9990");
        s.Press(TextKey.PageDown);
        s.Press(TextKey.PageDown);
        var last = Inside();
        Assert.DoesNotContain(GameList.PasswordMark, last.Texts.Select(Words));
        Assert.Contains("Talana's game is full.", last.Texts.Select(Words));
        s.Press(TextKey.Up);
        Assert.Contains(d.Dialog(s).Texts, t => t.Color == GameListDrawing.Dimmed && Words(t) == "Talana");
        // What's asked and said over it, of any host.
        var over = TestContent.With(p => (new JoinScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")), new MainMenuDrawing(UqmFont.Load(p, "font.starcon"), UqmFont.Load(p, "font.tiny"))));
        foreach (string name in new[] { "Zelnick", "Captain Zelnick of the Vindicato", new string('W', 32), new string('W', 20), new string('M', 16), "COMMANDER MCWHAMMO", string.Join(' ', Enumerable.Repeat("WWWWWWW", 4)) })
        {
            var one = new Lobby();
            var join = Screen(one);
            join.Tick(one.Now);
            one.Answer(Game(name, password: true), Game(name + "2", protocol: 1));
            To(join, name);
            join.Press(TextKey.Select);
            foreach (var drawn in new[] { over.Item1.PasswordBox(join), over.Item2.Popup(GameList.WhyNot(one.List.Games[1])!), over.Item2.Popup(GameList.WhyNot(one.List.Games[1])!.Replace("plays another version of the game", "'s game is full")) })
            {
                int left = drawn.Rects.Min(r => r.X), right = drawn.Rects.Max(r => r.X + r.Width);
                Assert.True(left >= 0 && right <= 320, $"{left} {right}");
                Assert.All(drawn.Texts.Where(t => t.Layout.Glyphs.Count > 0), t => Assert.True(t.Layout.X >= left + 3 && t.Layout.X + t.Layout.Width <= right - 3, $"{Words(t)}: {t.Layout.X} {t.Layout.Width} in {left} {right}"));
            }
            Assert.True(over.Item1.PasswordBox(join).Texts.All(t => t.Layout.X >= JoinScreenDrawing.BoxX && t.Layout.X + t.Layout.Width <= JoinScreenDrawing.BoxX + JoinScreenDrawing.Width));
        }
        // The name typed in it.
        s.Press(TextKey.PageUp);
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        Assert.Equal(JoinState.Editing, s.State);
        Inside();
    }
}
