// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.


using Crateris.Core.Data;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The world's rules the host changes from the chat while the game is
/// played (<c>/set</c>, docs/plans/online-lobby.md, item 10).
/// </summary>
[Trait("Topic", "world")]
public class WorldSettingTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly SystemCatalog Systems = SystemCatalog.Load(DataDir);

    private readonly HostSession _host = HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Map), "host", "Host", Systems, TestContent.Shapes);

    private GameSettings Now => _host.World.Settings;

    private string Told(string line) => Assert.Single(new ChatCommands(_host).Run(line).Lines);

    private CommandLook Look(string line) => new ChatCommands(_host).Look(line);

    [Fact]
    public void EachIsSetAndSaved()
    {
        Assert.Equal("Alien ships may come in hyperspace every 1 second now.", Told("/set encounters 1"));
        Assert.Equal("Up to 30 groups of alien ships may be in hyperspace now.", Told("/set groups 30"));
        Assert.Equal("A hypnotised ship is gone for 15 days now.", Told("/set journey 15"));
        Assert.Equal("A portal now stays open for 20 seconds after a ship goes through.", Told("/set portal 20"));
        Assert.Equal("The next battle's space is 2.25 times UQM's each way.", Told("/set arena 2.25"));
        Assert.Equal("A ship now reaches battles, wrecks and containers from 12 pixels away.", Told("/set reach 12"));
        Assert.Equal("An escort may buy fusion thrusters up to 10 now. One that has more keeps them.", Told("/set caps thrusters 10"));
        foreach (string line in new[] { "jets 7", "tanks 0", "pods 3" })
            Told($"/set caps {line}");
        foreach (string line in new[] { "thrusters 4", "jets 3", "tanks 2", "bays 2", "guns 2", "landers 3", "crew 35", "fuel 110" })
            Assert.Equal($"A new escort starts with {line} now. Those in the game stay as they are.", Told($"/set kit {line}"));
        var wanted = new GameSettings
        {
            SecondsPerEncounterRoll = 1, MaxHyperspaceEncounters = 30, JourneyDays = 15, PortalCloseSeconds = 20, BattleArenaScale = 2.25, BattleMarkerReach = 12,
            EscortCaps = new(10, 7, 0, 3),
            EscortLoadout = new(4, 3, 2, 0, 35, 11000, Landers: 3, StorageBays: 2, CrewCapacity: 35, Guns: 2),
        };
        Assert.Equal(wanted, Now);
        Assert.Equal(wanted, HostSession.Load(_host.SaveJson()!, "Host", Systems, TestContent.Shapes).World.Settings);
        // One who joins now has the kit.
        Assert.Equal(JoinResult.Joined, _host.Greeted(2, new Protocol.Hello("bob", "Bob", false, 0, ""))!.Result);
        var ship = _host.World.Find("bob")!.Ship;
        Assert.Equal((4, 3, 35, 35, 11000u, 3), (ship.Modules.Thrusters, ship.Modules.Jets, ship.Hold.Crew, ship.Hold.CrewCapacity, ship.Flight.Fuel, ship.Hold.Landers));
    }

    [Theory]
    [InlineData("encounters 0", "encounters and a whole number from 1 to 600.")]
    [InlineData("groups 65", "groups and a whole number from 1 to 64.")]
    [InlineData("journey 16", "journey and a whole number from 1 to 15.")]
    [InlineData("portal 601", "portal and a whole number from 1 to 600.")]
    [InlineData("arena 3.1", "arena and a number from 1 to 3, 1.5 say.")]
    [InlineData("arena 0.9", "arena and a number from 1 to 3, 1.5 say.")]
    [InlineData("arena 1.555", "arena and a number from 1 to 3, 1.5 say.")]
    [InlineData("arena 1,5", "arena and a number from 1 to 3, 1.5 say.")]
    [InlineData("arena .", "arena and a number from 1 to 3, 1.5 say.")]
    [InlineData("reach 65", "reach and a whole number from 1 to 64.")]
    [InlineData("caps jets 8", "caps jets and a whole number from 0 to 7.")]
    [InlineData("caps bays 3", "caps PART NUMBER, the part one of thrusters, jets, tanks, pods.")]
    [InlineData("kit 3", "kit PART NUMBER, the part one of thrusters, jets, tanks, bays, guns, landers, crew, fuel.")]
    [InlineData("kit thrusters 0", "kit thrusters and a whole number from 1 to 10.")]
    [InlineData("kit crew 20 30", "kit crew and a whole number from 1 to 50.")]
    public void OneOutOfRangeChangesNothing(string typed, string why)
    {
        Assert.Equal($"It's written /set {why}", Told($"/set {typed}"));
        Assert.Equal(new GameSettings(), Now);
    }

    [Fact]
    public void AKitHasRoomForWhatsInIt()
    {
        Assert.Equal("There's no room: its tanks hold 60 units of fuel. /set kit tanks gives it more.", Told("/set kit fuel 61"));
        Told("/set kit tanks 3");
        Told("/set kit fuel 160");
        // Fewer tanks: the fuel they hold.
        Assert.Equal("A new escort starts with tanks 1 now, and fuel 60, all its tanks hold. Those in the game stay as they are.", Told("/set kit tanks 1"));
        Assert.Equal(6000u, Now.EscortLoadout.Fuel);
        // 16 slots: a gun and a bay leave 14.
        Assert.Equal("There's no room: an escort has 16 slots for its tanks, bays and guns together.", Told("/set kit tanks 15"));
        Assert.Equal(1, Now.EscortLoadout.FuelTanks);
        Assert.StartsWith("A new escort starts with tanks 14 now.", Told("/set kit tanks 14"));
        Told("/set kit tanks 11");
        Assert.StartsWith("A new escort starts with guns 4 now.", Told("/set kit guns 4"));
        Assert.Equal(JoinResult.Joined, _host.Greeted(2, new Protocol.Hello("bob", "Bob", false, 0, ""))!.Result);
    }

    [Fact]
    public void AllOfThemFitTheChatAndEachSaysWhatItIs()
    {
        var all = new ChatCommands(_host).Run("/set");
        Assert.Equal(new[]
        {
            "players 4, day 45, encounters 5, groups 16, journey 5, portal 5, arena 1.5, reach 8.",
            "kit: thrusters 2, jets 2, tanks 1, bays 1, guns 1, landers 1, crew 20, fuel 10.",
            "caps: thrusters 8, jets 6, tanks 4, pods 2.",
            "/set and a setting's name says what it is, and with a value after it changes it.",
        }, all.Lines);
        Assert.True(new ChatCommands(_host).Run("/help set").Lines.Count <= PlayerChat.MostShownOpen);
        Assert.Equal("caps PART NUMBER: the most of each module an escort may buy. Now: thrusters 8, jets 6, tanks 4, pods 2.", Told("/set caps"));
        Assert.Equal("kit crew 1-50: a new escort's crew, and its room for crew without crew pods. Now: 20.", Told("/set kit crew"));
        Assert.Equal("caps jets 0-7: the most turning jets. Now: 6.", Told("/set caps JETS "));
        // None is cut short by the chat, nor what's wrong with one.
        foreach (var setting in _host.Settings)
            foreach (string line in new[] { Told($"/set {setting.Name}"), setting.Name == "players" ? "" : Told($"/set {setting.Name} x") })
                Assert.Equal(line, ChatMessage.Clean(line) ?? "");
        // What's offered for each is a value of it, and what a new game has.
        foreach (var setting in _host.Settings.Where(s => s.Name != "players"))
            foreach (var (text, _) in setting.Offers.Where(o => !setting.HasParts || o.Text.Contains(' ')))
            {
                Assert.Null(setting.Problem(text));
                setting.Set(text);
            }
        Assert.Equal(new GameSettings(), Now);
    }

    [Theory]
    [InlineData("/set kit ", "thrusters|jets|tanks|bays|guns|landers|crew|fuel", null)]
    [InlineData("/set kit t", "thrusters|tanks", null)]
    [InlineData("/set kit tanks", "tanks", null)]
    [InlineData("/set kit tanks ", "tanks 1", null)]
    [InlineData("/set KIT Tanks 1", "tanks 1", null)]
    [InlineData("/set kit tanks 12", "", null)]
    [InlineData("/set kit tanks 16", "", 9)]
    [InlineData("/set kit tankers", "", 9)]
    [InlineData("/set caps b", "", 10)]
    [InlineData("/set arena ", "1.5", null)]
    [InlineData("/set arena 2.", "", null)]
    [InlineData("/set arena 2.25", "", null)]
    [InlineData("/set arena 2.255", "", 11)]
    [InlineData("/set arena 4", "", 11)]
    public void EachIsCompletedAsItsTyped(string line, string choices, int? wrong)
    {
        var look = Look(line);
        Assert.Equal((choices, wrong), (string.Join("|", look.Choices.Select(c => c.Text)), look.Wrong));
    }

    [Fact]
    public void TheInputDelayStaysAsTheGuestsWereGivenIt()
    {
        Assert.Throws<ArgumentException>(() => _host.World.Change(s => s with { InputDelayFrames = 3 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => _host.World.Change(s => s with { JourneyDays = 0 }));
        Assert.Equal(new GameSettings(), Now);
    }

    [Fact]
    public void ASaveMadeBeforeTheJourneyWasASettingHasItsFiveDays()
    {
        string json = _host.SaveJson()!;
        string before = System.Text.RegularExpressions.Regex.Replace(json, "\\s*\"journey_days\": 5,", "");
        Assert.NotEqual(json, before);
        Assert.Equal(5, HostSession.Load(before, "Host", Systems, TestContent.Shapes).World.Settings.JourneyDays);
    }
}
