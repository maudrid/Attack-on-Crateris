// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The join screen's model (stage 6a item 6): UQM's netplay connect
/// dialog's lines and keys (cnctdlg.c: the focus wrapping, Cancel to the
/// last line, Select typing in a text entry with the cursor at its end,
/// Cancel putting the text back), Connect's checks of what was typed, the
/// connecting popup and its Cancel, and a refusal said until its Select or
/// Cancel leaves.
/// </summary>
[Trait("Topic", "world")]
public class JoinScreenTests
{
    private static JoinScreen Screen(string address = "127.0.0.1", string port = "24642", string name = "Ann") =>
        new(address, port, name);

    private static void To(JoinScreen s, JoinWidget widget)
    {
        while (s.Focus != widget)
            s.Press(TextKey.Down);
    }

    [Fact]
    public void TheFocusStartsOnTheFirstLineAndUpAndDownWrapRoundTheFive()
    {
        var s = Screen();
        Assert.Equal((JoinState.Lines, JoinWidget.Host), (s.State, s.Focus));
        var seen = new List<JoinWidget>();
        for (int i = 0; i < 5; ++i)
        {
            Assert.Equal(JoinPress.Changed, s.Press(TextKey.Down));
            seen.Add(s.Focus);
        }
        Assert.Equal(new[] { JoinWidget.Port, JoinWidget.Name, JoinWidget.Connect, JoinWidget.Cancel, JoinWidget.Host }, seen);
        s.Press(TextKey.Up);
        Assert.Equal(JoinWidget.Cancel, s.Focus);
        // Left, Right, the page keys and the text entry's own do nothing on the lines; nor do characters typed.
        foreach (var k in new[] { TextKey.Left, TextKey.Right, TextKey.PageUp, TextKey.PageDown, TextKey.Home, TextKey.End,
                     TextKey.Delete, TextKey.Backspace })
            Assert.Equal(JoinPress.None, s.Press(k));
        Assert.Equal(JoinPress.None, s.Press(null, "x"));
        Assert.Equal(("127.0.0.1", JoinWidget.Cancel), (s.Address, s.Focus));
    }

    [Fact]
    public void CancelGoesToTheLastLineAndLeavesAsDoesSelectOnCancel()
    {
        var s = Screen();
        Assert.Equal(JoinPress.Leave, s.Press(TextKey.Cancel));
        Assert.Equal(JoinWidget.Cancel, s.Focus);   // Widget_HandleEventMenuScreen's cancel
        var t = Screen();
        t.Press(TextKey.Up);
        Assert.Equal(JoinPress.Leave, t.Press(TextKey.Select));
    }

    [Fact]
    public void SelectTypesInATextEntryFromItsEndSelectKeepsTheTextCancelPutsItBack()
    {
        var s = Screen("10.0.0.1");
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
        Assert.Equal(JoinState.Editing, s.State);
        Assert.Equal(8, s.Entry!.Cursor);   // the cursor at the text's end
        s.Press(TextKey.Backspace);
        s.Press(null, "2");
        Assert.Equal("10.0.0.2", s.Value(JoinWidget.Host));   // as it's typed
        Assert.Equal("10.0.0.1", s.Address);   // kept only on Select
        Assert.Equal(JoinPress.None, s.Press(TextKey.End));   // nothing to move
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
        Assert.Equal((JoinState.Lines, "10.0.0.2"), (s.State, s.Address));
        Assert.Null(s.Entry);
        // Cancel: the text as it was.
        s.Press(TextKey.Select);
        s.Press(TextKey.Home);
        s.Press(null, "x");
        Assert.Equal("x10.0.0.2", s.Value(JoinWidget.Host));
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Cancel));
        Assert.Equal((JoinState.Lines, "10.0.0.2", JoinWidget.Host), (s.State, s.Address, s.Focus));
        // Up and Down while typing are the text entry's (the joystick alphabet), not the focus's.
        s.Press(TextKey.Select);
        s.Press(TextKey.Down);
        Assert.Equal((JoinState.Editing, JoinWidget.Host), (s.State, s.Focus));
        s.Press(TextKey.Cancel);
        // The port and the name are typed in the same way.
        To(s, JoinWidget.Name);
        s.Press(TextKey.Select);
        s.Press(TextKey.Backspace);
        s.Press(TextKey.Backspace);
        s.Press(null, "dy");
        s.Press(TextKey.Select);
        Assert.Equal("Ady", s.Name);
    }

    [Fact]
    public void ATextEntryHoldsUnderItsBufferOfFortyNineBytes()
    {
        var s = Screen(port: new string('a', 60));
        Assert.Equal(48, s.PortText.Length);   // strncpy'd into the widget's buffer
        To(s, JoinWidget.Port);
        s.Press(TextKey.Select);
        s.Press(null, "b");
        Assert.Equal(new string('a', 48), s.Value(JoinWidget.Port));   // no room
        s.Press(TextKey.Backspace);
        s.Press(null, "é");   // two bytes: 47 + 2 is 49, not under it
        Assert.Equal(new string('a', 47), s.Value(JoinWidget.Port));
        s.Press(null, "b");
        Assert.Equal(new string('a', 47) + "b", s.Value(JoinWidget.Port));
        // A default cut on a whole character.
        Assert.Equal(new string('a', 47), Screen(port: new string('a', 47) + "é").PortText);
    }

    // Review round 1: a name given longer than the buffer (--name's or the system's, a player's up to 64 characters)
    // shows cut, but connects whole while its line is as it started; changed, the line's text is the name.
    [Fact]
    public void ANameGivenLongerThanTheBufferConnectsWholeUnlessItsLineIsChanged()
    {
        string longName = new string('n', 50), cyrillic = new string('Ж', 25);   // 50 bytes each
        foreach (string given in new[] { longName, cyrillic })
        {
            var s = Screen(name: given);
            Assert.True(given.StartsWith(s.Name) && s.Name.Length < given.Length, s.Name);
            Assert.Equal(given, s.NameKept);
            // Typed in and kept as it was: still the name given.
            To(s, JoinWidget.Name);
            s.Press(TextKey.Select);
            s.Press(TextKey.Select);
            Assert.Equal(given, s.NameKept);
            To(s, JoinWidget.Connect);
            Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
            Assert.Equal(given, s.Target!.Name);
        }
        var changed = Screen(name: longName);
        To(changed, JoinWidget.Name);
        changed.Press(TextKey.Select);
        changed.Press(TextKey.Backspace);
        changed.Press(TextKey.Select);
        Assert.Equal(new string('n', 47), changed.NameKept);
        To(changed, JoinWidget.Connect);
        changed.Press(TextKey.Select);
        Assert.Equal(new string('n', 47), changed.Target!.Name);
        Assert.Equal("Ann", Screen().NameKept);
    }

    [Fact]
    public void ConnectChecksWhatWasTypedSayingAProblemInAPopup()
    {
        JoinScreen At(string address, string port, string name)
        {
            var s = Screen(address, port, name);
            To(s, JoinWidget.Connect);
            Assert.Equal(JoinPress.Changed, s.Press(TextKey.Select));
            Assert.Equal(JoinState.Problem, s.State);
            return s;
        }
        Assert.Equal(JoinScreen.NoAddress, At("  ", "24642", "Ann").Message);
        Assert.Equal("The host's address \"[::1\" has no closing ]", At("[::1", "24642", "Ann").Message);
        Assert.Equal("The host's port is a number from 1 to 65535, not \"x\"", At("10.0.0.1:x", "24642", "Ann").Message);
        Assert.Equal("The host's port is a number from 1 to 65535, not \"0\"", At("10.0.0.1", "0", "Ann").Message);
        Assert.Equal("The host's port is a number from 1 to 65535, not \"\"", At("10.0.0.1", "", "Ann").Message);
        Assert.Equal(JoinScreen.NoName, At("10.0.0.1", "24642", " ").Message);
        Assert.Equal("A player id or name has a control character.", At("10.0.0.1", "24642", "A\u0001").Message);
        // The popup's Select or Cancel goes back to the lines, the focus where it was; other keys do nothing.
        var p = At("", "24642", "Ann");
        Assert.Equal(JoinPress.None, p.Press(TextKey.Down));
        Assert.Equal(JoinPress.None, p.Press(null, "x"));
        Assert.Equal(JoinPress.Changed, p.Press(TextKey.Cancel));
        Assert.Equal((JoinState.Lines, JoinWidget.Connect, (string?)null), (p.State, p.Focus, p.Message));
        Assert.Null(p.Target);
    }

    [Fact]
    public void ConnectToAnAddressWithAPortTakesThatPortIntoThePortLine()
    {
        var s = Screen(" [::1]:5000 ", "24642", " Ann ");
        To(s, JoinWidget.Connect);
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.Equal(new JoinTarget("::1", 5000, "Ann"), s.Target);
        Assert.Equal("[::1]:5000", s.Target!.ToString());
        Assert.Equal("5000", s.PortText);
        Assert.Equal("Connecting to [::1]:5000...\n" + JoinScreen.CancelHint, s.Message);
        var bare = Screen("fe80::1", "7", "B");
        To(bare, JoinWidget.Connect);
        bare.Press(TextKey.Select);
        Assert.Equal(new JoinTarget("fe80::1", 7, "B"), bare.Target);
    }

    [Fact]
    public void ConnectingTakesOnlyCancelWhichGivesItUpAndARefusalLeavesOnSelectOrCancel()
    {
        var s = Screen();
        To(s, JoinWidget.Connect);
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.True(s.Connecting);
        foreach (var k in new[] { TextKey.Select, TextKey.Up, TextKey.Down, TextKey.Backspace })
            Assert.Equal(JoinPress.None, s.Press(k));
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
        Assert.Equal((JoinState.Lines, JoinWidget.Connect, (string?)null), (s.State, s.Focus, s.Message));
        Assert.False(s.Failed("late"));   // not connecting: nothing
        Assert.Equal(JoinState.Lines, s.State);
        // Again, refused.
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.True(s.Failed(Protocol.VersionMismatch(51, 1)));
        Assert.Equal((JoinState.Refused, "Version mismatch: host 51, you 1."), (s.State, s.Message));
        Assert.False(s.Failed("The host closed the game."));   // the first said stays
        Assert.Equal("Version mismatch: host 51, you 1.", s.Message);
        Assert.Equal(JoinPress.None, s.Press(TextKey.Down));
        Assert.Equal(JoinPress.Leave, s.Press(TextKey.Select));
        var t = Screen();
        To(t, JoinWidget.Connect);
        t.Press(TextKey.Select);
        t.Failed("Could not reach 127.0.0.1:24642.");
        Assert.Equal(JoinPress.Leave, t.Press(TextKey.Cancel));
    }

    [Fact]
    public void TheScreenAsWordsMarksTheFocusAndTheLineTypedIn()
    {
        var s = Screen();
        Assert.Equal("> Code or address: 127.0.0.1 <  Port: 24642  Name: Ann  Connect to remote host  Cancel", s.Describe());
        s.Press(TextKey.Down);
        s.Press(TextKey.Select);
        Assert.Equal("Code or address: 127.0.0.1  > Port: 24642_ <  Name: Ann  Connect to remote host  Cancel", s.Describe());
        Assert.Equal(new[] { "Code or address", "Port", "Name", "Connect to remote host", "Cancel" }, JoinScreen.Widgets.Select(JoinScreen.Label));
        Assert.Null(s.Value(JoinWidget.Connect));
    }

    private static JoinPress Connect(JoinScreen s)
    {
        To(s, JoinWidget.Connect);
        return s.Press(TextKey.Select);
    }

    private static readonly LobbyUse Own = new(LobbyAddress.TryParse("lobby.example.org"));

    [Fact]
    public void ACodeOfThePlayersOwnServiceIsJoinedByWhateverThePortLineSays()
    {
        var s = new JoinScreen("k7m-2qx@Lobby.example.org", "no port", "Ann", lobby: Own);
        Assert.Equal(JoinPress.Connect, Connect(s));
        Assert.Equal(new JoinTarget("", 0, "Ann", JoinCode.TryParse("K7M2QX@lobby.example.org")), s.Target);
        Assert.Equal("Connecting to K7M 2QX@lobby.example.org...\nPress Esc to cancel.", s.Message);
        // The name is looked at as with an address.
        var nameless = new JoinScreen("k7m-2qx@lobby.example.org", "", " ", lobby: Own);
        Assert.Equal((JoinPress.Changed, JoinScreen.NoName), (Connect(nameless), nameless.Message));
    }

    [Fact]
    public void AStrangersServiceIsAskedAboutFirstTheLightOnNo()
    {
        var s = new JoinScreen("K7M 2QX@other.example.org", "24642", "Ann", lobby: Own);
        Assert.Equal(JoinPress.Changed, Connect(s));
        Assert.Equal((JoinState.Asking, false, MenuPair.Menu), (s.State, s.YesLit, s.SoundPair));
        Assert.Equal("This code uses the lobby service at other.example.org, which will see your internet address. Go on?   Yes   > No <", s.Describe());
        Assert.Equal(JoinPress.None, s.Press(TextKey.Home));
        Assert.Equal((JoinPress.Changed, JoinState.Lines, (string?)null), (s.Press(TextKey.Select), s.State, s.Message));   // No
        Connect(s);
        Assert.Equal(JoinPress.Changed, s.Press(TextKey.Left));
        Assert.True(s.YesLit);
        Assert.Equal((JoinPress.Changed, JoinState.Lines), (s.Press(TextKey.Cancel), s.State));
        Connect(s);
        Assert.False(s.YesLit);   // each time anew
        s.Press(TextKey.Right);
        Assert.Equal((JoinPress.Connect, true), (s.Press(TextKey.Select), s.Connecting));
        Assert.Equal("K7M 2QX@other.example.org", s.Target!.ToString());
    }

    [Fact]
    public void ABareCodeIsTheGamesOwnServicesWhateverThePlayerHasSetAndIsntAskedAbout()
    {
        foreach (var lobby in new[] { new LobbyUse(), Own })
        {
            var s = new JoinScreen("k7m 2qx", "24642", "Ann", lobby: lobby);
            Assert.Equal((JoinPress.Connect, true), (Connect(s), s.Connecting));
            Assert.Equal((new JoinCode("K7M2QX", LobbyAddress.Default), "K7M 2QX"), (s.Target!.Code, s.Target.ToString()));
        }
    }

    [Theory]
    [InlineData("K7M2QX", LobbyUse.OffInSetup, LobbyUse.OffInSetup)]
    [InlineData("K7M2QX@other.example.org", LobbyUse.OffInSetup, LobbyUse.OffInSetup)]
    [InlineData("K7M2QX@lobby.example.org", LobbyUse.OffForRun, LobbyUse.OffForRun)]
    [InlineData("K7M2QA@lobby.example.org", null, "\"K7M2QA@lobby.example.org\" isn't a code: six letters and numbers, and after the @ its lobby service's address.")]
    public void ACodeThatCantBeAskedForSaysWhy(string typed, string? off, string why)
    {
        var s = new JoinScreen(typed, "24642", "Ann", lobby: Own with { Off = off });
        Assert.Equal(JoinPress.Changed, Connect(s));
        Assert.Equal((JoinState.Problem, why), (s.State, s.Message));
    }

    [Fact]
    public void AComputerNamedAsACodeIsReachedWithItsPort()
    {
        var s = new JoinScreen("htpc22:24642", "", "Ann", lobby: Own);
        Assert.Equal(JoinPress.Connect, Connect(s));
        Assert.Equal(new JoinTarget("htpc22", 24642, "Ann"), s.Target);
    }

    [Fact]
    public void TheFirstLineHoldsTheLongestServicesCode()
    {
        string longest = "K7M 2QX@http://" + new string('a', 60) + ".example/" + new string('b', LobbyAddress.MostChars - 69);
        Assert.NotNull(JoinCode.TryParse(longest));
        var s = new JoinScreen(longest, "24642", "Ann");
        Assert.Equal(longest, s.Address);
        s.Press(TextKey.Select);
        s.Press(null, "x");
        s.Press(TextKey.Select);
        Assert.Equal(longest + "x", s.Address);
    }

    [Fact]
    public void AGamesPasswordIsTypedInAPopupAndAWrongOnePutRight()
    {
        var s = Screen();
        Assert.False(s.AskPassword("The game has a password."));   // (not while it isn't connecting)
        Assert.Equal(JoinPress.Connect, Connect(s));
        Assert.True(s.AskPassword("The game has a password."));
        Assert.Equal((JoinState.Password, "The game has a password.", ""), (s.State, s.Message, s.Entry!.Text));
        Assert.Equal(JoinPress.None, s.Press(TextKey.Select));   // nothing to try
        Assert.Equal(JoinPress.Changed, s.Press(null, "correct house"));
        Assert.DoesNotContain("correct", s.Describe());
        Assert.Equal(JoinPress.Connect, s.Press(TextKey.Select));
        Assert.Equal((JoinState.Connecting, "correct house", "127.0.0.1"), (s.State, s.Target!.Password, s.Target.Address));
        Assert.DoesNotContain("correct", s.Message);
        s.AskPassword("Wrong password.");
        Assert.Equal(("Wrong password.", "correct house"), (s.Message, s.Entry!.Text));
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
        Assert.Equal((JoinState.Lines, null, null), (s.State, s.Message, s.Entry));
        // The next join starts without it.
        s.Press(TextKey.Select);
        Assert.Null(s.Target!.Password);
    }

    [Fact]
    public void WhatsWaitedForIsSaidTillItsGivenUp()
    {
        var s = Screen();
        Assert.False(s.Waits("Waiting for the host to start..."));
        Connect(s);
        Assert.True(s.Waits("Waiting for the host to start..."));
        Assert.Equal("Waiting for the host to start...\nPress Esc to cancel.", s.Message);
        Assert.True(s.Connecting);
        Assert.Equal(JoinPress.GaveUp, s.Press(TextKey.Cancel));
    }

    [Fact]
    public void AFullGamesWordsSayTheHostsMaxPlayers()
    {
        Assert.Equal("The game is full (4 players).", Protocol.Describe(JoinResult.Full));
        Assert.Equal("The game is full (2 players).", Protocol.Describe(JoinResult.Full, maxPlayers: 2));
        Assert.Equal("The game is full (1 player).", Protocol.Full(1));
    }
}
