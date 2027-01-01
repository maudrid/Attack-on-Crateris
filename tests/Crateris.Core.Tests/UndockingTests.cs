// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Content;
using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.Uqm;
using Crateris.Core.World;
using Xunit;

namespace Crateris.Core.Tests;

/// <summary>A new escort's undocking from the host's ship (docs/differences.md row 14; GameWorld.Undocking.cs).</summary>
[Trait("Topic", "world")]
public class UndockingTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly Lazy<SystemCatalog> Systems = new(() => SystemCatalog.Load(DataDir));
    private const int Sol = 82, Empty = 3000;   // (nothing within a screen of 3000:3000)

    private static GameWorld NewGame()
    {
        var world = GameWorld.NewGame(new GameSettings(), NewGameData.Load(DataDir, Systems.Value.Map), "h", "Host",
            Systems.Value, TestContent.Shapes);
        world.MeetingTalks = MeetingTests.SilentTalks(world);
        world.Undocks = true;
        world.Story!.Set("STARBASE_AVAILABLE", 1);
        world.Story.Set("SLYLANDRO_MULTIPLIER", 0);
        world.EncounterRaces = new HashSet<string>();
        world.Clock.FramesIntoDay = -100000;   // no day meanwhile
        world.Clock.FramesIntoRoll = -100000;
        return world;
    }

    // A game with the host's ship at rest in hyperspace, facing one of the 16 ways.
    private static GameWorld InHyperspace(short x, short y, ushort facing = 0)
    {
        var world = NewGame();
        world.PutInHyperspace("h");
        var f = world.Host.Ship.Flight;
        f.PlaceAtUniverse(x, y);
        f.Stop();
        f.StarJustLeft = null;
        f.Facing = facing;
        return world;
    }

    // The host's ship at rest somewhere on its system's screen, facing up, touching nothing it was on.
    private static void PutAt(GameWorld world, int x, int y)
    {
        var ship = world.Host.Ship;
        var ip = ship.Ip!;
        var at = IpGeometry.DisplayToLocation(new IpPoint((short)x, (short)y), ip.ScaleRadius);
        ship.Ip = IpFlight.Restore(ip.System, ip.Save() with
        {
            Facing = 0, Velocity = new Velocity().ToArray(), ScreenX = x, ScreenY = y, LocationX = at.X, LocationY = at.Y, WaitIntersect = 0,
        }, 1, 1, TestContent.Shapes, ShipKind.Flagship);
    }

    private static PlayerShip Join(GameWorld world)
    {
        Assert.Equal(JoinResult.Joined, world.Join("g", "Guest"));
        return world.Find("g")!.Ship;
    }

    private static void Frames(GameWorld world, int frames, ShipInput guest = ShipInput.None, ShipInput host = ShipInput.None)
    {
        for (int i = 0; i < frames; ++i)
        {
            world.SubmitInput("g", world.Frame + 1, guest);
            world.SubmitInput("h", world.Frame + 1, host);
            world.Step();
        }
    }

    // How far a place is from another along a facing, and aside from it, in the same units.
    private static (double Ahead, double Aside) Off(int facing, double dx, double dy)
    {
        double angle = (facing * Math.PI / 8) - Math.PI / 2;
        return (dx * Math.Cos(angle) + dy * Math.Sin(angle), dy * Math.Cos(angle) - dx * Math.Sin(angle));
    }

    [ContentTheory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(10)]
    public void ItBacksOutFromUnderTheHostsShipAndThenItsPlayerFliesIt(int facing)
    {
        var world = InHyperspace(Empty, Empty, (ushort)facing);
        var ship = Join(world);
        var host = world.Host.Ship.Flight;
        var (x, y, fuel) = (host.LogX, host.LogY, ship.Flight.Fuel);
        Assert.Equal((x, y, facing), (ship.Flight.LogX, ship.Flight.LogY, (int)ship.Flight.Facing));
        double last = 0;
        for (int i = 0; i < GameWorld.UndockFrames; ++i)
        {
            Frames(world, 1, ShipInput.Thrust | ShipInput.Left);   // its keys do nothing yet
            var (ahead, aside) = Off(facing, ship.Flight.LogX - x, ship.Flight.LogY - y);
            Assert.True(ahead <= last + 2, $"frame {i}: {ahead} after {last}");   // back, never forward (but for rounding)
            Assert.InRange(aside, -6, 6);
            last = ahead;
        }
        Assert.InRange(last / (1 << Units.OneShift), -GameWorld.UndockHyperPixels - 1, -GameWorld.UndockHyperPixels + 1);
        Assert.Equal((facing, 0, fuel), ((int)ship.Flight.Facing, ship.UndockFramesLeft, ship.Flight.Fuel));
        Assert.True(ship.Flight.Velocity.IsZero);
        Assert.Equal((x, y), (host.LogX, host.LogY));
        // Clear of the host's ship, as the screen draws the two.
        var shapes = TestContent.Shapes;
        Assert.Equal(0, Intersection.DrawablesIntersect(
            new IntersectControl(shapes.Hyper(ShipKind.Flagship)[facing], 0, 0),
            new IntersectControl(shapes.Hyper(ShipKind.Escort)[facing], (short)((ship.Flight.LogX - x) >> Units.OneShift),
                (short)((ship.Flight.LogY - y) >> Units.OneShift)), Intersection.MaxTimeValue));
        // Free now.
        Frames(world, 10, ShipInput.Left);
        Assert.NotEqual(facing, (int)ship.Flight.Facing);
        Frames(world, 10, ShipInput.Thrust);
        Assert.False(ship.Flight.Velocity.IsZero);
    }

    [ContentFact]
    public void TheHostsShipIsntHeldAndTheEscortBacksAwayFromWhereItWas()
    {
        var world = InHyperspace(Empty, Empty);
        Frames(world, 20, host: ShipInput.Thrust);
        var ship = Join(world);
        var host = world.Host.Ship.Flight;
        var (x, y) = (host.LogX, host.LogY);
        Frames(world, GameWorld.UndockFrames, host: ShipInput.Thrust);
        Assert.True(host.LogY < y - 100, $"the host flew on: {host.LogY} from {y}");
        Assert.Equal((x, y + (GameWorld.UndockHyperPixels << Units.OneShift)), (ship.Flight.LogX, ship.Flight.LogY));
    }

    [ContentFact]
    public void OneJoiningInASystemBacksOutThere()
    {
        var world = NewGame();
        world.PutInSystem("h", Sol);
        PutAt(world, 30, 190);
        var host = world.Host.Ship.Ip!;
        var ship = Join(world);
        Assert.Equal((host.Screen, host.Location), (ship.Ip!.Screen, ship.Ip.Location));
        var (at, facing, zoom) = (ship.Ip.Screen, ship.Ip.Facing, ship.Ip.ZoomRadius);
        Frames(world, GameWorld.UndockFrames, ShipInput.Thrust | ShipInput.Left);
        Assert.Equal((facing, zoom, 0), (ship.Ip!.Facing, ship.Ip.ZoomRadius, ship.UndockFramesLeft));
        var (ahead, aside) = Off(facing, ship.Ip.Screen.X - at.X, ship.Ip.Screen.Y - at.Y);
        Assert.InRange(ahead, -GameWorld.UndockSystemPixels - 1, -GameWorld.UndockSystemPixels + 1);
        Assert.InRange(aside, -1, 1);
        Assert.Equal(Activity.OuterSystem, ship.Activity);
        Frames(world, 12, ShipInput.Left);
        Assert.NotEqual((int)facing, (int)ship.Ip.Facing);
    }

    [ContentFact]
    public void WithNoRoomBehindTheHostsShipItComesOutBesideIt()
    {
        // A ship just arrived in a system (a new game's too) is at the bottom edge of the view, facing up.
        var world = NewGame();
        world.PutInSystem("h", Sol);
        var ship = Join(world);
        var at = ship.Ip!.Screen;
        Frames(world, GameWorld.UndockFrames + 24);
        Assert.Equal((Activity.OuterSystem, (int?)Sol), (ship.Activity, ship.SystemStar));
        Assert.Equal(at.Y, ship.Ip!.Screen.Y);
        Assert.InRange(ship.Ip.Screen.X - at.X, GameWorld.UndockSystemPixels - 1, GameWorld.UndockSystemPixels + 1);
    }

    [ContentFact]
    public void OneJoiningTheHostInOrbitBacksAwayFromTheWorld()
    {
        var world = NewGame();
        world.PutInOrbit("h", Sol, 2);   // Earth
        var ship = Join(world);
        var at = ship.Ip!.Screen;
        Frames(world, GameWorld.UndockFrames);
        var (ahead, _) = Off(ship.Ip!.Facing, ship.Ip.Screen.X - at.X, ship.Ip.Screen.Y - at.Y);
        Assert.InRange(ahead, -GameWorld.UndockSystemPixels - 1, -GameWorld.UndockSystemPixels + 1);
        Assert.Equal((Activity.InnerSystem, (int?)2), (ship.Activity, ship.Ip.InnerPlanet));
    }

    [ContentFact]
    public void ItStopsShortOfAWorldBehindIt()
    {
        // The Moon right behind the host's ship in Earth's inner system.
        var world = NewGame();
        world.PutInOrbit("h", Sol, 2);
        Frames(world, 1, host: ShipInput.Action);   // out of orbit, by Earth
        var host = world.Host.Ship.Ip!;
        var moon = host.ScreenOf((2, 1))!.Value;
        PutAt(world, moon.X, moon.Y - 14);
        var ship = Join(world);
        int from = ship.Ip!.Screen.Y;
        Frames(world, GameWorld.UndockFrames + 24);
        Assert.Equal(Activity.InnerSystem, ship.Activity);   // not in orbit round it
        Assert.InRange(ship.Ip!.Screen.Y, from + 1, moon.Y - 1);
    }

    [ContentFact]
    public void AWorldItStartsOnDoesntTakeItIn()
    {
        // The host's ship over the Moon without having touched it (on its autopilot it touches no world).
        var world = NewGame();
        world.PutInOrbit("h", Sol, 2);
        Frames(world, 1, host: ShipInput.Action);
        var moon = world.Host.Ship.Ip!.ScreenOf((2, 1))!.Value;
        PutAt(world, moon.X, moon.Y);
        var ship = Join(world);
        for (int i = 0; i < GameWorld.UndockFrames; ++i)
        {
            Frames(world, 1, host: ShipInput.Left);
            Assert.Equal(Activity.InnerSystem, ship.Activity);
        }
        Assert.InRange(ship.Ip!.Screen.Y - moon.Y, GameWorld.UndockSystemPixels - 1, GameWorld.UndockSystemPixels + 1);
        Frames(world, 24);
        Assert.Equal(Activity.InnerSystem, ship.Activity);
    }

    [ContentFact]
    public void OneJoiningDuringTheHostsEntryIntoAStarUndocksOnceInTheSystem()
    {
        var world = InHyperspace(1752, 1430);   // just south of Sol
        for (int i = 0; i < 200 && world.Host.Ship.Entry is null; ++i)
            Frames(world, 1, host: ShipInput.Thrust);
        var ship = Join(world);
        for (int i = 0; i < 100 && ship.Entry is not null; ++i)
        {
            Assert.Equal(GameWorld.UndockFrames, ship.UndockFramesLeft);
            Frames(world, 1);
        }
        Assert.Equal(GameWorld.UndockFrames - 1, ship.UndockFramesLeft);
        Frames(world, GameWorld.UndockFrames - 1);
        Assert.Equal((Activity.OuterSystem, 0), (ship.Activity, ship.UndockFramesLeft));
    }

    [ContentFact]
    public void ItStopsShortOfAStarBehindIt()
    {
        var star = Systems.Value.Map.Stars.First(s => s.X is > 1000 and < 9000 && s.Y is > 1000 and < 9000
            && !Systems.Value.Map.Stars.Any(o => o != s && Math.Abs(o.X - s.X) < 60 && Math.Abs(o.Y - s.Y) < 60));
        var world = InHyperspace(star.X, star.Y);
        world.Host.Ship.Flight.LogY -= 40 << Units.OneShift;
        var ship = Join(world);
        int from = ship.Flight.LogY;
        Frames(world, GameWorld.UndockFrames);
        Assert.InRange(ship.Flight.LogY - from, 1, 39 << Units.OneShift);
        Assert.Null(ship.Flight.StarJustLeft);
        Assert.False(StarContact.Touches(ship.Flight, TestContent.Shapes, TestContent.Shapes.Stars(false)[star.HyperspaceFrame],
            star.X, star.Y, ShipKind.Escort));
        Assert.Equal(Activity.Hyperspace, ship.Activity);
    }

    [ContentFact]
    public void ItStopsShortOfAPortalBehindIt()
    {
        var world = InHyperspace(StarMap.ArilouPortalX, StarMap.ArilouPortalY);
        world.Story!.Set("ARILOU_SPACE", Story.StoryState.ArilouOpening);
        world.Story.Set("ARILOU_SPACE_COUNTER", 9);
        world.Host.Ship.Flight.LogY -= 45 << Units.OneShift;
        var ship = Join(world);
        Frames(world, GameWorld.UndockFrames + 24);
        Assert.Equal((false, 0), (ship.InQuasiSpace, ship.ArilouSpaceSide));
        Assert.Null(ship.Entry);
        Assert.True(ship.Flight.LogY < Units.UniverseToLogY(StarMap.ArilouPortalY));
    }

    [ContentFact]
    public void NoGroupMeetsItWhileItUndocksAndItStopsShortOfOneInTheSystem()
    {
        // A group by the host's ship as the escort undocks, on it all the while: met once the undocking is over.
        var world = NewGame();
        world.PutInSystem("h", Sol);
        PutAt(world, 30, 200);
        var behind = IpGeometry.DisplayToLocation(new IpPoint(30, 214), world.Host.Ship.Ip!.ZoomRadius);
        var ship = Join(world);
        world.PutInHyperspace("h");   // the host gone, so the group is the escort's alone
        Frames(world, 1);   // (the system's groups are made as it's first flown in)
        world.SystemGroups!.Systems[Sol].Groups.Clear();
        var group = new IpGroup
        {
            GroupId = 91, Race = world.Story!.Rules.RaceIndex("ILWRATH_SHIP"), LocX = behind.X, LocY = behind.Y,
            Task = IpGroup.OnStation | IpGroup.IgnoreFlagship, SysLoc = 0,
        };
        world.SystemGroups.Systems[Sol].Groups.Add(group);
        int from = ship.Ip!.Screen.Y;
        for (int i = 1; i < GameWorld.UndockFrames; ++i)
        {
            (group.LocX, group.LocY) = (behind.X, behind.Y);
            Frames(world, 1);
            Assert.Null(world.MeetingOf("g"));
        }
        Assert.InRange(ship.Ip!.Screen.Y, from + 1, 213);
    }

    [ContentFact]
    public void AGroupInHyperspaceLetsItBeUntilItsUndocked()
    {
        var world = InHyperspace(Empty, Empty);
        var ship = Join(world);
        world.Host.Ship.Flight.PlaceAtUniverse(5000, 5000);
        var group = new HyperEncounter
        {
            Race = world.Story!.Rules.RaceIndex("SPATHI_SHIP"), OriginX = Empty, OriginY = Empty, Radius = 400,
            LocX = Empty, LocY = Empty, LogX = Units.UniverseToLogX(Empty), LogY = Units.UniverseToLogY(Empty), Roller = "g",
        };
        group.Ships.Add(30);
        world.Encounters!.List.Add(group);
        for (int i = 0; i < GameWorld.UndockFrames; ++i)
        {
            Frames(world, 1);
            Assert.Null(world.MeetingOf("g"));
        }
        // The group flies at it all the while, and meets it as it's free.
        for (int i = 0; i < 200 && world.MeetingOf("g") is null; ++i)
            Frames(world, 1);
        Assert.NotNull(world.MeetingOf("g"));
        Assert.Equal(0, ship.UndockFramesLeft);
    }

    [ContentFact]
    public void APauseHoldsItAndItsMessage()
    {
        var host = HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Value.Map), "h", "Host", Systems.Value,
            TestContent.Shapes);
        host.World.Undocks = true;
        host.World.PutInHyperspace("h");
        host.World.Host.Ship.Flight.PlaceAtUniverse(Empty, Empty);
        host.Hello(3, "g", "Guest", Protocol.Version);
        var player = new PlayerSession(Systems.Value, null, "g", TestContent.Shapes.HyperFlagship.Count, null);
        var ship = host.World.Find("g")!.Ship;
        bool Frame()
        {
            player.Observe(host.Step(ShipInput.None));
            return player.UndockTick();
        }
        for (int i = 0; i < 20; ++i)
            Assert.False(Frame());
        Assert.True(host.World.SetHostPause(true));
        int left = ship.UndockFramesLeft, at = ship.Flight.LogY;
        for (int i = 0; i < 100; ++i)
            Assert.False(Frame());
        Assert.Equal((left, at, true), (ship.UndockFramesLeft, ship.Flight.LogY, player.Undocking));
        host.World.SetHostPause(false);
        int more = 0;
        while (!Frame() && more < 100)
            ++more;
        Assert.InRange(more, left - 2, left + 1);
        Assert.Equal(0, ship.UndockFramesLeft);
        Assert.Equal("Undocked. You're flying your escort.", player.Notice);
    }

    [ContentFact]
    public void AfterARejoinTheMessageLastsAsLongAsWhatsLeft()
    {
        var world = InHyperspace(Empty, Empty);
        var ship = Join(world);
        Frames(world, 40);
        world.Leave("g");
        Assert.Equal(JoinResult.Rejoined, world.Join("g", "Guest"));
        var player = new PlayerSession(Systems.Value, null, "g", TestContent.Shapes.HyperFlagship.Count, null);
        player.Observe(world.Snapshot());
        for (int i = 0; i < GameWorld.UndockFrames - 40; ++i)
        {
            Assert.False(player.UndockTick());
            Assert.True(player.Undocking);
            Frames(world, 1);
            player.Observe(world.Snapshot());
        }
        Assert.Equal(0, ship.UndockFramesLeft);
        Assert.True(player.UndockTick());
        Assert.False(player.Undocking);
    }

    [ContentFact]
    public void ASaveAndADisconnectKeepWhatsLeftOfIt()
    {
        var world = InHyperspace(Empty, Empty);
        var ship = Join(world);
        Frames(world, 20);
        world.Leave("g");
        Frames(world, 30);
        Assert.Equal(GameWorld.UndockFrames - 20, ship.UndockFramesLeft);
        string json = HostSave.ToJson(world);
        var loaded = HostSave.FromJson(json, Systems.Value, TestContent.Shapes);
        loaded.EncounterRaces = new HashSet<string>();
        foreach (var w in new[] { world, loaded })
        {
            Assert.Equal(JoinResult.Rejoined, w.Join("g", "Guest"));
            var back = w.Find("g")!.Ship;
            Frames(w, GameWorld.UndockFrames - 20);
            Assert.Equal(0, back.UndockFramesLeft);
            Assert.Equal(Units.UniverseToLogY(Empty) + (GameWorld.UndockHyperPixels << Units.OneShift), back.Flight.LogY);
        }
        // A save from before the undocking has nothing of it; a bad number is refused.
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        var guest = node["players"]!.AsArray().Single(p => (string)p!["id"]! == "g")!.AsObject();
        guest["undock_frames_left"] = GameWorld.UndockFrames + 1;
        Assert.Throws<InvalidDataException>(() => HostSave.FromJson(node.ToJsonString(), Systems.Value, TestContent.Shapes));
        guest["undock_frames_left"] = 1;
        guest["undock_toward"] = 16;
        Assert.Throws<InvalidDataException>(() => HostSave.FromJson(node.ToJsonString(), Systems.Value, TestContent.Shapes));
        guest.Remove("undock_toward");
        Assert.True(guest.Remove("undock_frames_left"));
        Assert.Equal(0, HostSave.FromJson(node.ToJsonString(), Systems.Value, TestContent.Shapes).Find("g")!.Ship.UndockFramesLeft);
    }

    [Fact]
    public void OneJoiningWhileTheHostFightsUndocksByTheMarkerAndMayFlyIntoTheBattle()
    {
        var world = WorldBattleTests.NewWorld();
        world.Undocks = true;
        var wb = world.StartBattle("host", WorldBattleTests.Ilwrath);
        Assert.Equal(JoinResult.Joined, world.Join("g", "Guest"));
        var ship = world.Find("g")!.Ship;
        WorldBattleTests.RunDisarmed(world, wb, GameWorld.UndockFrames, id => id == "g" ? ShipInput.Thrust : ShipInput.None);
        Assert.Equal((Activity.Hyperspace, 0), (ship.Activity, ship.UndockFramesLeft));
        Assert.Equal(wb.Place.Y + (GameWorld.UndockHyperPixels << Units.OneShift), ship.Flight.LogY);
        for (int i = 0; i < 100 && ship.Battle is null; ++i)
            WorldBattleTests.RunDisarmed(world, wb, 1, id => id == "g" ? ShipInput.Thrust : ShipInput.None);
        Assert.Same(wb, ship.Battle);
    }

    [Fact]
    public void AGuestLetIntoTheHostsBattleJoinsItAtOnce()
    {
        // --guests-in-battle: no undocking first.
        var world = WorldBattleTests.NewWorld();
        world.Undocks = true;
        var wb = world.StartBattle("host", WorldBattleTests.Ilwrath);
        Assert.Equal(JoinResult.Joined, world.Join("g", "Guest"));
        Assert.True(world.LetIntoBattle("g"));
        WorldBattleTests.RunDisarmed(world, wb, 1);
        Assert.Same(wb, world.Find("g")!.Ship.Battle);
    }

    [ContentFact]
    public void AShipPutSomewhereElseHasNoMoreOfIt()
    {
        var world = InHyperspace(Empty, Empty);
        var ship = Join(world);
        Frames(world, 5);
        world.PutInOrbit("g", Sol, 2);
        Frames(world, 1);
        Assert.Equal(0, ship.UndockFramesLeft);
        Assert.False(ship.Ip!.Untouchable);
    }
}
