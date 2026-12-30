// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Combat;
using Crateris.Core.Content;
using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Systems;
using Crateris.Core.Uqm;
using Crateris.Core.World;
using Crateris.Presentation;

namespace Crateris.Core.Tests;

/// <summary>
/// An escort is three quarters of the flagship's size (<see cref="EscortSize"/>,
/// the owner, 2026-12-30): its shape for contact in battle, hyperspace and
/// systems, its guns' places, and its picture in battle.
/// </summary>
[Trait("Topic", "combat")]
public class EscortSizeTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private const string Hull = "ship.flagship.graphics.flagship.large";

    [Fact]
    public void AFrameShrinksAsItsDrawn()
    {
        Assert.Equal(new FrameRect(21, 35, 10, 17), EscortSize.Of(new FrameRect(28, 47, 14, 23)));
        Assert.Equal(new FrameRect(1, 1, 0, 0), EscortSize.Of(new FrameRect(1, 1, 0, 0)));
        Assert.Equal(new FrameRect(3, 3, 0, 3), EscortSize.Of(new FrameRect(4, 4, 0, 4)));
        // Eight pixels become six, two of them passed over: the raster's steps.
        byte[] row = { 1, 0, 1, 0, 0, 1, 1, 0 };
        var small = EscortSize.Of(new IntersectFrame(8, 1, 4, 0, row));
        Assert.Equal((6, 1, 3, 0), (small.Width, small.Height, small.HotSpotX, small.HotSpotY));
        Assert.Equal(new byte[] { 1, 0, 0, 0, 1, 0 }, small.Mask);
        // A shape not known stays so.
        Assert.Null(EscortSize.Of(new IntersectFrame(8, 8, 4, 4, null)).Mask);
    }

    [Fact]
    public void ItsBattleSheetsAreTheFlagshipsBySize()
    {
        Assert.Equal("escort:" + Hull, EscortSize.Sheet(Hull));
        Assert.True(EscortSize.Is("escort:" + Hull, out string whole));
        Assert.Equal(Hull, whole);
        Assert.False(EscortSize.Is(Hull, out whole));
        Assert.Equal(Hull, whole);
        Assert.Equal("escort:ship.flagship.graphics.flagship.small", BattleSpace.SizeOf(EscortSize.Sheet(Hull), 2));
        Assert.Equal((1f, 0.75f), (EscortSize.Drawn(ShipKind.Flagship), EscortSize.Drawn(ShipKind.Escort)));
    }

    [Fact]
    public void ItsGunsAreNearerItsMiddle()
    {
        var modules = new byte[ShipModules.ModuleSlotCount];
        Array.Fill(modules, ShipModules.EmptyModule);
        foreach (int slot in new[] { 0, 13, 14, 15 })
            modules[slot] = ShipModules.GunWeapon;
        var drives = Enumerable.Repeat(ShipModules.EmptyDrive, ShipModules.DriveSlotCount).ToArray();
        var jets = Enumerable.Repeat(ShipModules.EmptyJet, ShipModules.JetSlotCount).ToArray();
        int[] Places(ShipKind kind) => SisShip.Describe(BattleReplay.Ships[ShipDescriptions.Flagship],
            new SisLoadout(drives, jets, modules, 10, kind: kind)).Blasters.Select(b => (int)b.PixOffs).ToArray();
        Assert.Equal(new[] { 28, 28, 28, 20, 20, 28 }, Places(ShipKind.Flagship));
        Assert.Equal(new[] { 21, 21, 21, 15, 15, 21 }, Places(ShipKind.Escort));
    }

    [ContentFact]
    public void ItsShapeIsTheFlagshipsAtThreeQuarters()
    {
        var shapes = TestContent.Shapes!;
        var battle = BattleReplay.Sheets.Value;
        foreach (var (whole, small, facings) in new[]
                 {
                     (shapes.IpFlagship, shapes.IpEscort, UqmMath.Facings), (shapes.HyperFlagship, shapes.HyperEscort, UqmMath.Facings),
                     (battle[Hull].Shapes!, battle[EscortSize.Sheet(Hull)].Shapes!, UqmMath.Facings),
                 })
        {
            Assert.Equal(whole.Count, small.Count);
            for (int f = 0; f < facings; ++f)
            {
                double share = small[f].Mask!.Sum(m => m) / (double)whole[f].Mask!.Sum(m => m);
                Assert.InRange(share, 0.45, 0.65);   // 9/16, give or take the edges (a system's ships are 13 to 15 pixels long)
                // Its middle is solid: put right on a star or a world, it's on it.
                Assert.Equal(1, small[f].Mask![small[f].HotSpotY * small[f].Width + small[f].HotSpotX]);
            }
            Assert.All(small, s => Assert.Contains((byte)1, s.Mask!));
        }
        Assert.Same(shapes.IpEscort, shapes.Ip(ShipKind.Escort));
        Assert.Same(shapes.IpFlagship, shapes.Ip(ShipKind.Flagship));
        Assert.Same(shapes.HyperEscort, shapes.Hyper(ShipKind.Escort));
        Assert.Same(shapes.HyperFlagship, shapes.Hyper(ShipKind.Flagship));
        // The other sizes, which the zoom takes, have their frames' sizes.
        var views = battle.Views(EscortSize.Sheets(BattleReplay.Ships[ShipDescriptions.Flagship].Graphics.Ship))!;
        Assert.Equal(EscortSize.Sheet(Hull), views[0].Sheet!.Id);
        Assert.Equal(EscortSize.Of(battle["ship.flagship.graphics.flagship.medium"].Rects![3]), views[1].Sheet!.Rects![3]);
    }

    [ContentFact]
    public void InABattleWhatsDrawnIsWhatsHit()
    {
        // The closest zoom: the hull's picture painted, every facing's pixels are its shape's.
        var sheet = TestContent.With(p =>
        {
            var maps = new ColorMaps();
            maps.Set(BinaryTable.Load(p, "colortable.main")[0]);
            var frames = SpriteSheet.Load(new AnimationSheets(p), Hull);
            return Enumerable.Range(0, frames.Count).Select(f => frames.Render(f, maps)).ToArray();
        });
        var hull = BattleReplay.Sheets.Value[EscortSize.Sheet(Hull)].Shapes!;
        for (int f = 0; f < UqmMath.Facings; ++f)
        {
            var raster = new ScreenRaster((_, i) => sheet[i], _ => throw new InvalidOperationException());
            raster.Paint(new UqmDraw(UqmDrawKind.FilledStamp, 100, 100, Color: new Rgb(255, 0, 255), Sheet: Hull, Frame: f,
                Clip: new URect(0, 0, ScreenRaster.Width, ScreenRaster.Height),
                Scale: ScreenRaster.GraphicScaleIdentity * EscortSize.Numerator / EscortSize.Denominator));
            for (int y = 60; y < 140; ++y)
                for (int x = 60; x < 140; ++x)
                {
                    int sx = x - 100 + hull[f].HotSpotX, sy = y - 100 + hull[f].HotSpotY;
                    bool solid = sx >= 0 && sy >= 0 && sx < hull[f].Width && sy < hull[f].Height && hull[f].Mask![sy * hull[f].Width + sx] != 0;
                    Assert.True(solid == (raster.Rgba[(y * ScreenRaster.Width + x) * 4] == 255), $"facing {f} at {x - 100}, {y - 100}");
                }
        }
    }

    [ContentFact]
    public void InASystemAndHyperspaceItsShapeIsThePictureAtEachPixelsMiddle()
    {
        // As SpriteTextures.Draw places it: the whole picture times the size, its hot spot (times the size) at the ship's place.
        var shapes = TestContent.Shapes!;
        double size = EscortSize.Drawn(ShipKind.Escort);
        foreach (var (whole, small) in new[] { (shapes.IpFlagship, shapes.IpEscort), (shapes.HyperFlagship, shapes.HyperEscort) })
            for (int f = 0; f < UqmMath.Facings; ++f)
            {
                static bool Solid(IntersectFrame s, int x, int y) =>
                    x >= 0 && y >= 0 && x < s.Width && y < s.Height && s.Mask![y * s.Width + x] != 0;
                for (int y = -30; y < 30; ++y)
                    for (int x = -30; x < 30; ++x)
                    {
                        double px = (x + 0.5) / size + whole[f].HotSpotX, py = (y + 0.5) / size + whole[f].HotSpotY;
                        if (px == Math.Floor(px) || py == Math.Floor(py))
                            continue;   // a middle right between two of the picture's pixels: either
                        Assert.True(Solid(whole[f], (int)Math.Floor(px), (int)Math.Floor(py)) == Solid(small[f], x + small[f].HotSpotX, y + small[f].HotSpotY),
                            $"facing {f} at {x}, {y}");
                    }
            }
        // One pixel stays one.
        var dot = EscortSize.InFlight(new IntersectFrame(1, 1, 0, 0, new byte[] { 1 }));
        Assert.Equal((1, 1, 0, 0, (byte)1), (dot.Width, dot.Height, dot.HotSpotX, dot.HotSpotY, dot.Mask![0]));
    }

    [ContentFact]
    public void InHyperspaceItTouchesOnlyWhatItsOwnShapeReaches()
    {
        var shapes = TestContent.Shapes!;
        var ship = new HyperFlight(ShipDrive.ForHyperspace(2, 2), 10000);
        ship.PlaceAtUniverse(5000, 5000);
        ship.Facing = 0;   // up: the flagship's nose 23 pixels ahead, an escort's 17
        // How far ahead a group's point is touched, and a portal's.
        int Group(ShipKind kind) => Enumerable.Range(0, 40).Last(d =>
        {
            int y = ship.LogY - (d << Units.OneShift);
            var encounters = new HyperEncounters(HyperEncounterTests.Rules, 16);
            encounters.List.Add(new HyperEncounter
            {
                Element = new EncounterElement { Nonsolid = false, CurX = ship.LogX, CurY = y, NextX = ship.LogX, NextY = y },
            });
            return encounters.Touch(ship, shapes, kind, (ship.LogX, ship.LogY)) is not null;
        });
        Assert.Equal((23, 17), (Group(ShipKind.Flagship), Group(ShipKind.Escort)));
        int Portal(ShipKind kind) => Enumerable.Range(0, 200).Last(d =>
            StarContact.Touches(ship, shapes, shapes.HyperPoint, 5000, (short)(5000 + d), kind));
        Assert.InRange(Portal(ShipKind.Escort) / (double)Portal(ShipKind.Flagship), 0.65, 0.85);
    }

    [ContentFact]
    public void InASystemItTouchesAPlanetNearer()
    {
        var system = new SystemGenerator(PlanetTypes.Load(DataDir)).Generate(StarMap.Load(DataDir).Stars[0]);
        // Up from below the planet in the middle of its inner system: how near its nose brings each into orbit.
        int Reach(ShipKind kind)
        {
            var arrive = new IpFlight(system, SystemTransition.Arrive(system.Star), 2, 2, TestContent.Shapes!, kind).Save();
            return Enumerable.Range(0, 20).Last(d =>
            {
                var at = new IpPoint(SystemLayout.CenterX, (short)(SystemLayout.CenterY + d));
                var loc = IpGeometry.DisplayToLocation(at, IpGeometry.MaxZoomRadius);
                var flight = IpFlight.Restore(system, IpFlight.AtRest(arrive) with
                {
                    InnerPlanet = 0, LocationX = loc.X, LocationY = loc.Y, ScreenX = at.X, ScreenY = at.Y, Facing = 0, WaitIntersect = 0,
                }, 2, 2, TestContent.Shapes!, kind);
                Assert.Equal(kind, flight.Kind);
                flight.Step(ShipInput.None);
                return flight.Orbit is not null;
            });
        }
        int flagship = Reach(ShipKind.Flagship), escort = Reach(ShipKind.Escort);
        Assert.True(escort < flagship && escort > 0, $"{escort}, the flagship's {flagship}");
    }

    [Fact]
    public void AGuestFightsInOneAndTheHostInTheFlagship()
    {
        var world = WorldBattleTests.NewWorld(2);
        var battle = WorldBattleTests.Started(world);
        string Of(string id) => battle.Fighters.Single(f => f.Player.Id == id).Starship.RaceDesc!.Ship![0].Sheet!.Id;
        Assert.Equal((Hull, EscortSize.Sheet(Hull)), (Of("host"), Of("g1")));
    }

    [Fact]
    public void ABattleDrawsTheFlagshipsPictureSmaller()
    {
        var canvas = new UqmCanvas(_ => 16, (_, _) => default, new Dictionary<string, int>());
        var status = new BattleShipStatus(ShipDescriptions.Flagship, 20, 20, 10, 10, 0, 0, 20, 1);
        var screen = new BattleScreen(canvas, (s, id) => new StatusShip(null, null, s.MaxCrew, s.MaxEnergy, false, false, id != null, "n", "c"));
        const int W = Battle.LogSpaceWidth, H = Battle.LogSpaceHeight;
        var b = new BattleSnapshot(1, W, H, status with { Ship = "ilwrath" }, 1100, 1000,
            new[] { new BattleFighterSnapshot("me", status, 1000, 1000, true) },
            new[]
            {
                new BattleElementSnapshot(PrimType.Stamp, 1000, 1000, 0, 0, Hull, 3, 0),
                new BattleElementSnapshot(PrimType.Stamp, 1000, 1000, 0, 0, EscortSize.Sheet(Hull), 3, 0),
                new BattleElementSnapshot(PrimType.StampFill, 1000, 1000, 0, 0, EscortSize.Sheet(Hull), 3, 31),
            }, new BattleCamera(0, 0, 0, 256, 0, 0, false), 7);
        var ships = screen.Frame(b, "me", BattleSpace.SizeOf)!.Where(d => d.Sheet?.StartsWith("ship.flagship") == true).ToList();
        Assert.Equal(3, ships.Count);
        int whole = ships[0].Scale > 0 ? ships[0].Scale : ScreenRaster.GraphicScaleIdentity;
        Assert.All(ships.Skip(1), s => Assert.Equal((ships[0].Sheet, 3, ships[0].X, ships[0].Y, whole * 3 / 4), (s.Sheet, s.Frame, s.X, s.Y, s.Scale)));
    }
}
