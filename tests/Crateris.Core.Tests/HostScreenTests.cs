// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The host screen's model (stage 6a item 6): the port, the addresses worth
/// sharing, what the router said to UPnP (taken only while asking), the
/// join code as it comes and goes, and a port that couldn't be opened.
/// </summary>
[Trait("Topic", "world")]
public class HostScreenTests
{
    [Fact]
    public void TheAddressesSharedAreAHomeNetworksFirstThenIpv4ThenIpv6WithoutLoopbackOrLinkLocalAtMostThree()
    {
        Assert.Equal(new[] { "192.168.1.5", "10.0.0.7", "2001:db8::5" }, HostScreen.Shareable(new[]
        {
            "127.0.0.1", "::1", "fe80::1%eth0", "2001:db8::5", "169.254.3.4", "192.168.1.5", "0.0.0.0", "::", "not an address",
            "192.168.1.5", "10.0.0.7", "224.0.0.1", "ff02::1", "::ffff:10.0.0.9",
        }));
        Assert.Equal(new[] { "10.1.1.1", "1.2.3.4", "5.6.7.8" }, HostScreen.Shareable(new[] { "1.2.3.4", "5.6.7.8", "9.9.9.9", "10.1.1.1" }));
        // A home network's first, container bridges' (172.16/12) after the other IPv4 ones.
        Assert.Equal(new[] { "192.168.49.1", "172.15.0.1", "172.20.0.1" },
            HostScreen.Shareable(new[] { "172.20.0.1", "172.17.0.1", "192.168.49.1", "172.15.0.1" }));
        Assert.Equal(new[] { "2001:db8::5" }, HostScreen.Shareable(new[] { "2001:db8::5%3", "fe80::2" }));
        Assert.Empty(HostScreen.Shareable(new[] { "127.0.0.1", "::1" }));
    }

    private const string JustAddress = "Only friends with your address can join.", CodeOrAddress = "Only friends with the code or your address can join.";

    private static readonly LobbyUse Own = new(LobbyAddress.TryParse("lobby.example.org"));

    [Fact]
    public void TheLinesSayTheAddressesAndTheRoutersAnswerAsItComes()
    {
        var s = new HostScreen(24642, null, new[] { "::1", "192.168.1.5", "2001:db8::5" }, upnp: true);
        Assert.Equal(UpnpState.Asking, s.Upnp);
        Assert.Equal(new[]
        {
            "Hosting your game", "Code: asking for one...", "On your network: 192.168.1.5:24642, [2001:db8::5]:24642",
            "On the internet: asking the router...", "Advertise: no", "Password: none", "Play", CodeOrAddress,
        }, s.Lines());
        s.UpnpAnswered(UpnpState.Opened, "203.0.113.9");
        Assert.Equal((UpnpState.Opened, "203.0.113.9"), (s.Upnp, s.ExternalAddress));
        Assert.Equal("On the internet: 203.0.113.9:24642", s.Lines()[3]);
        Assert.Equal(new[] { CodeOrAddress }, s.Notes());
        // Taken only while asking: a second answer changes nothing.
        s.UpnpAnswered(UpnpState.Refused);
        Assert.Equal(UpnpState.Opened, s.Upnp);
        Assert.Equal(string.Join("\n", s.Lines()), s.Text());
    }

    [Fact]
    public void EachAnswerOfTheRouterHasItsWords()
    {
        Assert.Equal("No UPnP router found; forward the port by hand if friends can't connect.", HostScreen.UpnpText(1, UpnpState.NoRouter, null));
        Assert.Equal("The router refused to open the port; forward it by hand.", HostScreen.UpnpText(1, UpnpState.Refused, null));
        Assert.Equal("Couldn't ask the router to open the port; forward it by hand.", HostScreen.UpnpText(1, UpnpState.Failed, null));
        Assert.Equal("Port 7 opened on the router.", HostScreen.UpnpText(7, UpnpState.Opened, ""));
        Assert.Equal("Port 7 opened on the router. Friends join with 203.0.113.9:7", HostScreen.UpnpText(7, UpnpState.Opened, "203.0.113.9"));
        Assert.Equal("Port 7 opened on the router. Friends join with [2001:db8::1]:7", HostScreen.UpnpText(7, UpnpState.Opened, "2001:db8::1"));
        Assert.StartsWith("UPnP is off", HostScreen.UpnpText(7, UpnpState.Off, null));
        var off = new HostScreen(7, null, Array.Empty<string>(), upnp: false);
        Assert.Equal(UpnpState.Off, off.Upnp);
        off.UpnpAnswered(UpnpState.Opened, "1.2.3.4");   // not asked: nothing
        Assert.Equal(UpnpState.Off, off.Upnp);
        Assert.Equal(new[] { "Hosting your game", "Code: asking for one...", "On your network: no address found", "On the internet: UPnP is off", "Advertise: no", "Password: none", "Play", CodeOrAddress,
            "If friends can't join by the code, forward UDP port 7 on your router by hand." }, off.Lines());
        var asking = new HostScreen(7, null, Array.Empty<string>(), upnp: true);
        asking.UpnpAnswered(UpnpState.Asking);   // not an answer
        asking.UpnpAnswered(UpnpState.Off);
        Assert.Equal(UpnpState.Asking, asking.Upnp);
        asking.UpnpAnswered(UpnpState.NoRouter);
        Assert.Equal((UpnpState.NoRouter, (string?)null), (asking.Upnp, asking.ExternalAddress));
        Assert.Contains("On the internet: no UPnP router found", asking.Lines());
    }

    [Theory]
    [InlineData("192.168.0.2")]    // another router before this one
    [InlineData("100.64.3.4")]     // shared by the provider
    public void ARouterWhoseOwnAddressIsntOnTheInternetIsNoWayInByAddress(string external)
    {
        string said = $"The router opened port 7, but its own address ({external}) isn't one on the internet: another router or your provider is before it.";
        Assert.Equal(said, HostScreen.UpnpText(7, UpnpState.Opened, external));
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: true, Own);
        s.UpnpAnswered(UpnpState.Opened, external);
        Assert.Equal(new[] { "On the internet: not by address", "Advertise: no", "Password: none", "Play", CodeOrAddress, $"{said} Friends there need the code, or Tailscale or ZeroTier." }, s.Lines().Skip(3));
        s.CodeIs(LobbyState.None, null, "Why not.", false);
        Assert.Equal(new[] { JustAddress, "Why not.", $"{said} Friends there need Tailscale or ZeroTier." }, s.Notes());
    }

    [Fact]
    public void TheCodeShowsAsItComesWithItsServiceAndWhatsWrongWithIt()
    {
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own);
        const string byHand = "If friends can't join by the code, forward UDP port 7 on your router by hand.";
        Assert.Equal(("asking for one...", byHand), (s.CodeText, Assert.Single(s.Notes().Skip(1))));
        Assert.True(s.CodeIs(LobbyState.Asking, null, null, false));
        Assert.False(s.CodeIs(LobbyState.Asking, null, null, false));
        Assert.True(s.CodeIs(LobbyState.Open, "K7M2QX", null, false));
        Assert.Equal(("K7M 2QX@lobby.example.org", byHand), (s.CodeText, Assert.Single(s.Notes().Skip(1))));
        Assert.Contains("Code: K7M 2QX@lobby.example.org", s.Lines());
        s.CodeIs(LobbyState.Lost, "K7M2QX", null, true);
        Assert.Equal("K7M 2QX@lobby.example.org", s.CodeText);
        Assert.Contains("till it's back", s.Notes()[1]);
        s.CodeIs(LobbyState.Open, "K7M2QX", null, true);
        Assert.Contains("may no longer work", s.Notes()[1]);
        s.CodeIs(LobbyState.None, null, "Your internet address has changed.", true);
        Assert.Equal("none", s.CodeText);
        Assert.Equal(new[] { JustAddress, "Your internet address has changed.", "For friends on the internet, forward UDP port 7 on your router by hand." }, s.Notes());
    }

    [Fact]
    public void ANetworkChosenThatIsntThereOrMayBeBehindAFailureIsSaid()
    {
        var cards = new[] { new NetworkCard("eth0", new[] { "192.168.1.20" }), new NetworkCard("tun0", new[] { "10.8.0.5", "fe80::1" }) };
        HostScreen On(string? chosen)
        {
            var use = new NetworkUse(chosen, cards);
            return new HostScreen(7, null, use.Addresses, upnp: true, Own) { Network = use };
        }
        Assert.Contains("On your network: 10.8.0.5:7", On("tun0").Lines());
        Assert.Equal(new[] { CodeOrAddress }, On("tun0").Notes());
        Assert.Equal(new[] { CodeOrAddress, "The network chosen in Setup, wlan0, isn't there now: any is used." }, On("wlan0").Notes());
        Assert.Contains("On your network: 192.168.1.20:7, 10.8.0.5:7", On("wlan0").Lines());
        var s = On("tun0");
        s.CodeIs(LobbyState.None, null, "Why not.", false);
        Assert.Equal("Why not. Only the network tun0 is used, as chosen in Setup: Automatic there may do better.", s.Notes()[1]);
        s = On(null);
        s.CodeIs(LobbyState.None, null, "Why not.", false);
        Assert.Equal("Why not.", s.Notes()[1]);
    }

    [Fact]
    public void WithoutAServiceForFriendsThereIsNoCode()
    {
        HostScreen With(LobbyUse lobby)
        {
            var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, lobby);
            s.CodeIs(LobbyState.Open, "K7M2QX", null, false);
            return s;
        }
        Assert.Equal("K7M 2QX", With(new LobbyUse()).CodeText);   // (the game's own service goes without saying)
        Assert.Equal("off (Setup, Network)", With(new LobbyUse(Own.Own, LobbyUse.OffInSetup)).CodeText);
        Assert.Equal("off (--no-lobby)", With(new LobbyUse(null, LobbyUse.OffForRun)).CodeText);
        var here = With(new LobbyUse(LobbyAddress.TryParse("http://localhost:8787")));
        Assert.Equal("none", here.CodeText);
        Assert.Contains("Friends can't reach a lobby service at localhost", here.Notes()[1]);
        Assert.StartsWith("For friends on the internet", here.Notes()[2]);
    }

    [Fact]
    public void APortThatCouldntBeOpenedIsSaidAndTheRouterIsntAsked()
    {
        var s = new HostScreen(24642, "CantCreate", new[] { "192.168.1.5" }, upnp: true, Own);
        Assert.Equal(UpnpState.Off, s.Upnp);
        Assert.Equal(new[] { "Hosting your game", "Play", "Could not open port 24642 (CantCreate). Playing solo: friends can't join." }, s.Lines());
    }

    [Fact]
    public void APortThatCantBeOpenedAfterAllIsSaidOnceTheScreenIsUp()
    {
        var s = new HostScreen(24642, null, new[] { "192.168.1.5" }, upnp: true, Own);
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        s.CantListen("CantCreate");
        Assert.Equal((UpnpState.Off, null, HostWidget.Play), (s.Upnp, s.Entry, s.Focus));
        s.UpnpAnswered(UpnpState.Opened, "203.0.113.9");
        Assert.Equal(new[] { "Hosting your game", "Play", "Could not open port 24642 (CantCreate). Playing solo: friends can't join." }, s.Lines());
        Assert.Equal(HostPress.None, s.Press(TextKey.Up));
        Assert.Equal(HostPress.Leave, s.Press(TextKey.Cancel));
    }

    // ------------------------------------------------------------ what's chosen

    [Fact]
    public void ThePasswordHoldsOncePlayIsChosenAndNoOneJoinsBefore()
    {
        var door = new HostDoor();
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, door);
        Assert.Equal((true, false, HostWidget.Play, false), (s.Up, s.Again, s.Focus, door.Open));
        Assert.Equal(HostPress.Changed, s.Press(TextKey.Up));
        Assert.Equal((HostWidget.Password, "none"), (s.Focus, s.PasswordText));
        s.Press(TextKey.Select);
        Assert.Equal(HostScreen.PasswordHint, Assert.Single(s.Notes()));
        // A short one is refused, the line still open.
        s.Press(null, "correct");
        var heard = new List<MenuSound>();
        Assert.Equal(HostPress.Changed, s.Press(TextKey.Select, null, heard.Add));
        Assert.Equal(new[] { MenuSound.Success, MenuSound.Failure }, heard);
        Assert.Equal("A password has at least 8 characters. Don't use one you use elsewhere.", Assert.Single(s.Notes()));
        s.Press(null, " horse");
        Assert.Equal(HostScreen.PasswordHint, Assert.Single(s.Notes()));
        s.Press(TextKey.Select);
        // Shown whole while it's lit, and never in the words for the log.
        Assert.Equal((null, "correct horse"), (s.Entry, s.PasswordText));
        Assert.Equal("Only friends with the code or your address can join, and only if they know the password.", s.Notes()[0]);
        Assert.Null(door.Password);
        Assert.Equal(HostPress.Changed, s.Press(TextKey.Cancel));   // only the light goes to Play
        Assert.Equal((HostWidget.Play, HostScreen.Stars, true), (s.Focus, s.PasswordText, s.Up));
        Assert.Contains("Password: set", s.Lines());
        Assert.DoesNotContain("correct", s.Text());
        Assert.Equal(HostPress.None, s.Press(TextKey.Cancel));
        Assert.False(door.Open);
        Assert.Equal(HostPress.Leave, s.Press(TextKey.Select));
        Assert.Equal((true, "correct horse", false), (door.Open, door.Password?.Word, s.Up));
        Assert.Equal(HostPress.None, s.Press(TextKey.Select));
    }

    [Fact]
    public void WhatsTypedOnAsTheScreenClosesByItselfIsStillThePasswords()
    {
        double now = 100;
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, again: true) { Clock = () => now };
        s.Reopen();
        s.Close();
        Assert.False(s.TypesOn(true, false));   // (nothing was being typed)
        s.Reopen();
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        s.Close();
        Assert.True(s.TypesOn(true, false));
        now += HostScreen.TypesOnFor - 0.1;
        Assert.False(s.TypesOn(false, false));   // an arrow is the game's
        Assert.True(s.TypesOn(true, false));
        now += 0.1;
        Assert.False(s.TypesOn(true, false));    // however much was typed meanwhile: Space fires again
        s.Reopen();
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        s.Close();
        Assert.True(s.TypesOn(false, true));     // Enter ends it
        Assert.False(s.TypesOn(true, false));
        s.Reopen();
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        s.Close();
        now += HostScreen.TypesOnFor;
        Assert.False(s.TypesOn(true, false));
    }

    [Fact]
    public void OpenedAgainEscLeavesEverythingAsItWas()
    {
        var door = new HostDoor();
        door.Lock("correct horse");
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, door, again: true);
        Assert.Equal((false, true), (s.Up, door.Open));
        s.Reopen();
        Assert.Equal(("Back to the game", HostWidget.Play, HostScreen.Stars), (s.Button, s.Focus, s.PasswordText));
        void None()
        {
            s.Press(TextKey.Up);
            s.Press(TextKey.Select);
            for (int i = 0; i < 13; ++i)
                s.Press(TextKey.Backspace);
            s.Press(TextKey.Select);
            Assert.Equal("none", s.PasswordText);
        }
        None();
        Assert.Equal(HostPress.Leave, s.Press(TextKey.Cancel));
        Assert.Equal("correct horse", door.Password?.Word);
        s.Reopen();
        Assert.Equal(HostScreen.Stars, s.PasswordText);
        None();
        // The typing given up puts it back as it was.
        s.Press(TextKey.Select);
        s.Press(TextKey.Cancel, "something");
        Assert.Equal("none", s.PasswordText);
        s.Press(TextKey.Down);
        s.Press(TextKey.Select);
        Assert.Null(door.Password);
    }

    private const string AnyoneJoins = "Anyone can see and join your game, and those who do can learn your internet address.",
        AnyoneSees = "Anyone can see your game. Only those who know the password can join.";

    [Fact]
    public void AdvertiseIsAskedForWithAWordOnWhatItComesToAndHoldsWithPlay()
    {
        var door = new HostDoor();
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, door);
        Assert.Equal(new[] { HostWidget.Advertise, HostWidget.Password, HostWidget.Play }, s.Widgets);
        s.Press(TextKey.Down);   // round to the first
        Assert.Equal((HostWidget.Advertise, CodeOrAddress), (s.Focus, s.Notes()[0]));
        foreach (var key in new[] { TextKey.Left, TextKey.Right, TextKey.Select })
        {
            bool was = s.Advertise;
            Assert.Equal(HostPress.Changed, s.Press(key));
            Assert.Equal(!was, s.Advertise);
        }
        Assert.Equal(AnyoneJoins, s.Notes()[0]);
        Assert.Contains("Advertise: yes", s.Lines());
        s.Press(TextKey.Down);
        s.Press(TextKey.Select);
        s.Press(null, "correct horse");
        s.Press(TextKey.Select);
        Assert.Equal(AnyoneSees, s.Notes()[0]);
        Assert.False(door.Advertised);
        s.Press(TextKey.Down);
        Assert.Equal(HostPress.Leave, s.Press(TextKey.Select));
        Assert.Equal((true, true, "correct horse"), (door.Advertised, door.Open, door.Password?.Word));
        Assert.Null(s.TakeName());

        // Opened again: as it holds, Esc leaving it so; and the service's no.
        s.Reopen();
        s.Press(TextKey.Down);
        s.Press(TextKey.Left);
        Assert.False(s.Advertise);
        s.Press(TextKey.Cancel);
        Assert.True(door.Advertised);
        s.Reopen();
        Assert.True(s.Advertise);
        Assert.True(s.CodeIs(LobbyState.Open, "K7M2QX", null, false, LobbyListing.Hidden));
        Assert.False(s.CodeIs(LobbyState.Open, "K7M2QX", null, false, LobbyListing.Hidden));
        Assert.Equal(new[] { AnyoneSees, LobbyHost.NotListed(LobbyListing.Hidden)! }, s.Notes().Take(2));
        s.Press(TextKey.Down);
        s.Press(TextKey.Right);
        s.Press(TextKey.Up);
        s.Press(TextKey.Select);
        Assert.False(door.Advertised);
    }

    [Fact]
    public void WithoutACodeAGameIsntAdvertised()
    {
        foreach (var lobby in new[] { new LobbyUse(), new LobbyUse(Own.Own, LobbyUse.OffInSetup), new LobbyUse(LobbyAddress.TryParse("http://localhost:8787")), Own })
        {
            var s = new HostScreen(7, null, Array.Empty<string>(), upnp: true, lobby);
            s.CodeIs(LobbyState.None, null, "The lobby service doesn't answer.", false);
            s.Press(TextKey.Down);
            var heard = new List<MenuSound>();
            Assert.Equal(HostPress.Changed, s.Press(TextKey.Select, null, heard.Add));
            Assert.Equal(new[] { MenuSound.Success, MenuSound.Failure }, heard);
            Assert.Equal((false, "Your game can't be advertised without a code."), (s.Advertise, s.Notes()[0]));
            s.Press(TextKey.Up);
            Assert.Equal(JustAddress, s.Notes()[0]);
        }
    }

    [Fact]
    public void WhoeverNeverChoseANameIsAskedForOneFirst()
    {
        var door = new HostDoor();
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, door, nameless: true);
        Assert.DoesNotContain(HostWidget.Name, s.Widgets);
        s.Press(TextKey.Down);
        s.Press(TextKey.Right);
        Assert.Equal((HostWidget.Name, "", HostScreen.NameHint), (s.Focus, s.Entry!.Text, Assert.Single(s.Notes())));
        // No name, no game in the list.
        s.Press(TextKey.Select, "  ");
        Assert.NotNull(s.Entry);
        Assert.StartsWith("Type a name.", Assert.Single(s.Notes()));
        s.Press(TextKey.Cancel);
        Assert.Equal((false, HostWidget.Advertise, null), (s.Advertise, s.Focus, s.Entry));
        s.Press(TextKey.Right);
        s.Press(null, " Zel  nick\u200b ");
        s.Press(TextKey.Select);
        Assert.Equal(("Zel nick", true), (s.Name, s.Advertise));
        // Typed again and given up: as it was.
        s.Press(TextKey.Select);
        s.Press(TextKey.Cancel, "x");
        Assert.Equal(("Zel nick", true), (s.Name, s.Advertise));
        Assert.Contains("Advertise: yes, as Zel nick", s.Lines());
        Assert.Null(s.TakeName());
        s.Press(TextKey.Cancel);
        s.Press(TextKey.Select);
        Assert.Equal(("Zel nick", null), (s.TakeName(), s.TakeName()));
        // It's theirs: not asked for again.
        s.Reopen();
        Assert.DoesNotContain(HostWidget.Name, s.Widgets);
    }

    [Fact]
    public void ANameChosenWithAdvertiseTurnedOffAgainIsntTaken()
    {
        var s = new HostScreen(7, null, Array.Empty<string>(), upnp: false, Own, nameless: true);
        s.Press(TextKey.Down);
        s.Press(TextKey.Right);
        s.Press(TextKey.Select, "Zelnick");
        s.Press(TextKey.Up);
        s.Press(TextKey.Left);
        Assert.False(s.Advertise);
        s.Press(TextKey.Cancel);
        s.Press(TextKey.Select);
        Assert.Null(s.TakeName());
    }
}
