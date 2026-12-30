// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Text.Json.Nodes;
using Crateris.Core.Combat;
using Crateris.Core.Content;
using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Starbase;
using Crateris.Core.Story;
using Crateris.Core.Systems;
using Crateris.Core.World;
using Crateris.Presentation;
using static Crateris.Core.Tests.OutfitTests;

namespace Crateris.Core.Tests;

/// <summary>
/// The escorts' upgrades (docs/plans/escort-upgrades.md): escorts buy crew pods, fuel tanks, fusion thrusters and turning
/// jets, each up to a host setting (<see cref="EscortCaps"/>: 8, 6, 4 and 2,
/// the kit's counted), at the flagship's prices and by its rules (selling a
/// pod the crew needs or a tank the fuel needs refused, the kit's sold back
/// too); what they hold follows the flagship's code (the most crew, the
/// fuel's room, the drive in flight and in battle); the caps are saved with
/// the settings, and caps given as null or out of range are refused; the screens draw an escort's crew in its pods.
/// And what sets it apart (the owner, 2026-12-30): its quicker turning, the slots it goes without, and its outfitting.
/// </summary>
[Trait("Topic", "starbase")]
public class EscortUpgradeTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly ShipDescription Sis = ShipDescriptions.Load(DataDir)[ShipDescriptions.Flagship];

    private static TestShip Escort(uint ru = 100000) => new()
    {
        Kind = ShipKind.Escort,
        Modules = ShipModules.FromLoadout(ShipKind.Escort, new GameSettings().EscortLoadout),
        Crew = 20,
        Fuel = 1000,
        Landers = 1,
        ResourceUnits = ru,
    };

    private static StoryState NewGame() => StoryState.NewGame(Rules, new GameClock(2155, 3, 4));

    private static int Free(IReadOnlyList<byte> slots, byte empty) => slots.ToList().IndexOf(empty);

    // Buys a module into the first free slot of its row: whether it was bought.
    private static bool Buy(Outfitting rules, byte piece)
    {
        var m = rules.Ship.Modules;
        var (kind, slot) = piece switch
        {
            ShipModules.FusionThruster => (SlotKind.Drive, Free(m.DriveSlots, ShipModules.EmptyDrive)),
            ShipModules.TurningJets => (SlotKind.Jet, Free(m.JetSlots, ShipModules.EmptyJet)),
            // Not a weapon slot (0, 13 to 15), so the weapons stay free.
            _ => (SlotKind.Module, Enumerable.Range(1, 12).First(i => m.ModuleSlots[i] == ShipModules.EmptyModule)),
        };
        bool may = rules.CanHold(kind, slot, piece);
        bool bought = rules.Apply(new Install(kind, slot, piece));
        Assert.Equal(may, bought);
        return bought;
    }

    // Audit finding F54: a loadout of negative counts is refused, not taken as none.
    [Fact]
    public void ALoadoutOfNegativeCountsIsRefused()
    {
        var good = new GameSettings().EscortLoadout;
        Assert.NotNull(ShipModules.FromLoadout(ShipKind.Escort, good));
        foreach (var bad in new[] { good with { Thrusters = -1 }, good with { Jets = -2 }, good with { FuelTanks = -1 },
                     good with { HighEfficiencyTanks = -1 }, good with { CrewCapacity = -1 } })
            Assert.Throws<ArgumentException>(() => ShipModules.FromLoadout(ShipKind.Escort, bad));
    }

    [Fact]
    public void TheCapsArePlaceholderSettings()
    {
        var caps = new GameSettings().EscortCaps;
        Assert.Equal(new EscortCaps(Thrusters: 8, Jets: 6, FuelTanks: 4, CrewPods: 2), caps);
        // Each below the flagship's slots for it.
        Assert.True(caps.Thrusters < ShipModules.DriveSlotCount && caps.Jets < ShipModules.JetSlotCount);
        Assert.Equal((8, 6, 4, 2, int.MaxValue, int.MaxValue), (caps.For(ShipModules.FusionThruster), caps.For(ShipModules.TurningJets),
            caps.For(ShipModules.FuelTank), caps.For(ShipModules.CrewPod), caps.For(ShipModules.StorageBay),
            caps.For(ShipModules.HighEfficiencyFuelSystem)));
    }

    [Fact]
    public void AnEscortBuysEachUpToItsCapTheKitsCounted()
    {
        var story = NewGame();
        var ship = Escort();
        var rules = new Outfitting(ship, story, escortCaps: new GameSettings().EscortCaps);
        var flagship = new Outfitting(new TestShip
        {
            Modules = ShipModules.FromLoadout(ShipKind.Flagship, NewGameData.Load(DataDir).Flagship),
            Crew = 10, Fuel = 1000, Landers = 1, ResourceUnits = 100000,
        }, story);
        // The kit: 2 thrusters, 2 jets, 1 fuel tank, no crew pod. Up to 8, 6, 4 and 2: 6, 4, 3 and 2 more.
        foreach (var (piece, more, cap) in new[] { (ShipModules.FusionThruster, 6, 8), (ShipModules.TurningJets, 4, 6),
                     (ShipModules.FuelTank, 3, 4), (ShipModules.CrewPod, 2, 2) })
        {
            int price = story.ModuleCost(ShipModules.Names[piece]) * Rules.ModuleCostScale;
            Assert.Equal((price, price), (rules.Price(piece), flagship.Price(piece)));   // the flagship's prices
            for (int i = 0; i < more; ++i)
            {
                Assert.False(rules.AtEscortCap(piece));
                uint ru = ship.ResourceUnits;
                Assert.True(Buy(rules, piece), $"{ShipModules.Names[piece]} {i}");
                Assert.Equal(ru - (uint)price, ship.ResourceUnits);
            }
            Assert.Equal(cap, rules.Held(piece));
            Assert.True(rules.AtEscortCap(piece));
            // Past it: refused, nothing changed.
            uint before = ship.ResourceUnits;
            int version = ship.Modules.Version;
            Assert.False(Buy(rules, piece));
            Assert.Equal((before, version), (ship.ResourceUnits, ship.Modules.Version));
            // The flagship has no cap but its slots.
            Assert.False(flagship.AtEscortCap(piece));
        }
        // 500 a thruster, jets or tank, 2,000 a crew pod.
        Assert.Equal(100000u - 6 * 500 - 4 * 500 - 3 * 500 - 2 * 2000, ship.ResourceUnits);
        // What it holds: its kit's 20 crew and 50 a pod; the reserve and 50 units a tank.
        Assert.Equal(120, ship.Modules.CrewCapacity);
        Assert.Equal(Fuel.Reserve + 4 * Fuel.TankSize, ship.Modules.FuelCapacity);
        // The flagship buys past them, to its slots.
        for (int i = 0; i < 9; ++i)
            Assert.True(Buy(flagship, ShipModules.FusionThruster));
        Assert.Equal(ShipModules.DriveSlotCount, flagship.Held(ShipModules.FusionThruster));
    }

    [Fact]
    public void TheHostSetsTheCaps()
    {
        var ship = Escort();
        var rules = new Outfitting(ship, NewGame(), escortCaps: new EscortCaps(Thrusters: 3, Jets: 1, FuelTanks: 1, CrewPods: 0));
        Assert.True(Buy(rules, ShipModules.FusionThruster));
        Assert.False(Buy(rules, ShipModules.FusionThruster));
        // Below the kit's: it keeps them and may sell, but buys none until under the cap.
        Assert.False(Buy(rules, ShipModules.TurningJets));
        Assert.False(Buy(rules, ShipModules.FuelTank));
        Assert.False(Buy(rules, ShipModules.CrewPod));
        Assert.True(rules.Apply(new Remove(SlotKind.Jet, Free(ship.Modules.JetSlots, ShipModules.TurningJets))));
        Assert.True(rules.Apply(new Remove(SlotKind.Jet, Free(ship.Modules.JetSlots, ShipModules.TurningJets))));
        Assert.True(Buy(rules, ShipModules.TurningJets));
        Assert.False(Buy(rules, ShipModules.TurningJets));
        // Without caps given, the defaults.
        Assert.Equal(new EscortCaps(), new Outfitting(ship, NewGame()).EscortCaps);
    }

    [Fact]
    public void AnEscortSellsAsTheFlagshipSells()
    {
        var story = NewGame();
        var ship = Escort();
        var rules = new Outfitting(ship, story);
        // The kit's thrusters, jets and fuel tank sell back at their price, as UQM's flagship sells its own.
        uint ru = ship.ResourceUnits;
        Assert.True(rules.Apply(new Remove(SlotKind.Drive, Free(ship.Modules.DriveSlots, ShipModules.FusionThruster))));
        Assert.True(rules.Apply(new Remove(SlotKind.Jet, Free(ship.Modules.JetSlots, ShipModules.TurningJets))));
        Assert.Equal(ru + 1000, ship.ResourceUnits);

        // A crew pod the crew needs is refused (CREW_POD_CAPACITY by the pods left, and the kit's 20).
        Assert.True(Buy(rules, ShipModules.CrewPod));
        int pod = Free(ship.Modules.ModuleSlots, ShipModules.CrewPod);
        ship.Crew = 21;
        Assert.False(rules.CanRemove(SlotKind.Module, pod));
        Assert.False(rules.Apply(new Remove(SlotKind.Module, pod)));
        ship.Crew = 20;
        ru = ship.ResourceUnits;
        Assert.True(rules.Apply(new Remove(SlotKind.Module, pod)));
        Assert.Equal(ru + 2000, ship.ResourceUnits);

        // A fuel tank the fuel needs (past the tanks left and the reserve) is refused, as UQM refuses it.
        Assert.True(Buy(rules, ShipModules.FuelTank));
        ship.Fuel = Fuel.Reserve + Fuel.TankSize + 1;
        int kitTank = Free(ship.Modules.ModuleSlots, ShipModules.FuelTank);
        Assert.False(rules.Apply(new Remove(SlotKind.Module, kitTank)));
        ship.Fuel = Fuel.Reserve + Fuel.TankSize;
        Assert.True(rules.Apply(new Remove(SlotKind.Module, kitTank)));
        Assert.False(rules.Apply(new Remove(SlotKind.Module, Free(ship.Modules.ModuleSlots, ShipModules.FuelTank))));
        ship.Fuel = Fuel.Reserve;
        Assert.True(rules.Apply(new Remove(SlotKind.Module, Free(ship.Modules.ModuleSlots, ShipModules.FuelTank))));
        Assert.Equal(0, ship.Modules.Count(ShipModules.FuelTank));
    }

    [Fact]
    public void CrewAndFuelAreBoughtIntoTheRoomTheyMake()
    {
        var story = NewGame();
        var ship = Escort();
        var rules = new Outfitting(ship, story);
        // The kit's 20 crew full: hiring refused until a pod is bought, then up to 70 at the group's price.
        Assert.False(rules.Apply(new HireCrew()));
        Assert.True(Buy(rules, ShipModules.CrewPod));
        int bought = story.CrewPurchased;
        for (int i = 0; i < 50; ++i)
            Assert.True(rules.Apply(new HireCrew()));
        Assert.False(rules.Apply(new HireCrew()));
        Assert.Equal((70, bought + 50), (ship.Crew, story.CrewPurchased));
        // Fuel: the kit's tank holds 60 units with the reserve; a second, 110.
        ship.Fuel = 0;
        while (rules.Apply(new ChangeFuel(Outfitting.FuelBar)))
        {
        }
        Assert.Equal(Fuel.Reserve + Fuel.TankSize, ship.Fuel);
        Assert.True(Buy(rules, ShipModules.FuelTank));
        while (rules.Apply(new ChangeFuel(Outfitting.FuelBar)))
        {
        }
        Assert.Equal(Fuel.Reserve + 2 * Fuel.TankSize, ship.Fuel);
    }

    // Audit finding F63's safeguard: fractional fuel in the outfitting (none reaches it in play) is bought by the whole units it
    // starts, and sold for the whole units it ends, so a part of a unit is never had free.
    [Fact]
    public void APartOfAFuelUnitIsPaidAsAWholeOne()
    {
        var story = NewGame();
        var ship = Escort(ru: 1000);
        var rules = new Outfitting(ship, story);
        uint cap = ship.Modules.FuelCapacity;
        ship.Fuel = cap - 99;   // 0.99 of a unit's room
        Assert.True(rules.Apply(new ChangeFuel(100)));
        Assert.Equal((cap, 1000u - (uint)story.FuelCost), (ship.Fuel, ship.ResourceUnits));
        // Selling 0.99 of a unit refunds nothing; then whole units at the price.
        ship.Fuel = 99;
        uint ru = ship.ResourceUnits;
        Assert.True(rules.Apply(new ChangeFuel(-100)));
        Assert.Equal((0u, ru), (ship.Fuel, ship.ResourceUnits));
        ship.Fuel = 250;
        Assert.True(rules.Apply(new ChangeFuel(-100)));
        Assert.Equal((150u, ru + (uint)story.FuelCost), (ship.Fuel, ship.ResourceUnits));
        // A wallet of one unit's price buys one whole unit.
        ship.Fuel = cap - 150;
        ship.ResourceUnits = (uint)story.FuelCost;
        Assert.True(rules.Apply(new ChangeFuel(100)));
        Assert.Equal((cap - 50, 0u), (ship.Fuel, ship.ResourceUnits));
    }

    [Fact]
    public void InBattleAnEscortsUpgradesAreTheFlagshipsCode()
    {
        // Eight thrusters, six jets and two crew pods: the drive as a flagship's with the same slots, the most crew
        // its pods' 100 and its kit's 20, and the captain; but its turning, quicker.
        var ship = Escort();
        var rules = new Outfitting(ship, NewGame());
        foreach (var (piece, n) in new[] { (ShipModules.FusionThruster, 6), (ShipModules.TurningJets, 4), (ShipModules.CrewPod, 2) })
            for (int i = 0; i < n; ++i)
                Assert.True(Buy(rules, piece));
        ship.Crew = 80;
        var (rd, _, _) = SisShip.Describe(Sis, SisLoadout.From(ShipKind.Escort, ship.Modules, ship.Crew));
        var flagshipSlots = new ShipModules(ship.Modules.DriveSlots, ship.Modules.JetSlots, ship.Modules.ModuleSlots);
        var (flag, _, _) = SisShip.Describe(Sis, SisLoadout.From(ShipKind.Flagship, flagshipSlots, ship.Crew));
        Assert.Equal((81, 121), (rd.CrewLevel, rd.MaxCrew));
        Assert.Equal((81, 101), (flag.CrewLevel, flag.MaxCrew));
        var drive = ShipDrive.ForBattle(8, 6, ShipKind.Escort);
        Assert.Equal((drive.MaxThrust, drive.ThrustIncrement, drive.ThrustWait),
            (rd.Characteristics.MaxThrust, rd.Characteristics.ThrustIncrement, rd.Characteristics.ThrustWait));
        Assert.Equal((flag.Characteristics.MaxThrust, flag.Characteristics.ThrustIncrement, flag.Characteristics.ThrustWait),
            (rd.Characteristics.MaxThrust, rd.Characteristics.ThrustIncrement, rd.Characteristics.ThrustWait));
        Assert.Equal((1, 5), (rd.Characteristics.TurnWait, flag.Characteristics.TurnWait));
        // Faster than the kit's two and two.
        var (kit, _, _) = SisShip.Describe(Sis, SisLoadout.From(ShipKind.Escort, Escort().Modules, 10));
        Assert.True(rd.Characteristics.MaxThrust > kit.Characteristics.MaxThrust);
        Assert.True(rd.Characteristics.TurnWait < kit.Characteristics.TurnWait);
    }

    [Fact]
    public void AGuestsUpgradesAreFlownSavedAndSent()
    {
        var world = GameWorld.NewGame(new GameSettings(), NewGameData.Load(DataDir), "host", "Host");
        world.Join("guest", "Guest");
        var guest = world.Find("guest")!.Ship;
        guest.Modules.SetDrive(0, ShipModules.FusionThruster);
        guest.Modules.SetJet(1, ShipModules.TurningJets);
        guest.Modules.SetModule(2, ShipModules.CrewPod);
        guest.Modules.SetModule(3, ShipModules.FuelTank);
        guest.Refit();
        // In flight: an escort's drive for its thrusters and jets, its tanks' room, its pod's crew.
        Assert.Equal(ShipDrive.ForHyperspace(3, 3, ShipKind.Escort), guest.Flight.Drive);
        Assert.Equal(Fuel.Reserve + 2 * Fuel.TankSize, guest.Flight.FuelCapacity);
        Assert.Equal(70, guest.Hold.CrewCapacity);
        // Sent with the ship (its slots) and saved.
        Assert.Equal(guest.Modules.Save(), world.Snapshot().Ships.Single(s => s.Id == "guest").Modules);
        var loaded = HostSave.FromJson(HostSave.ToJson(world));
        Assert.Equal(guest.Modules.Save(), loaded.Find("guest")!.Ship.Modules.Save());
        Assert.Equal(70, loaded.Find("guest")!.Ship.Hold.CrewCapacity);
    }

    [Fact]
    public void TheCapsAreSavedAndASaveWithThemNullIsRefused()
    {
        var caps = new EscortCaps(Thrusters: 10, Jets: 0, FuelTanks: 15, CrewPods: 5);
        var world = GameWorld.NewGame(new GameSettings { EscortCaps = caps }, NewGameData.Load(DataDir), "host", "Host");
        var json = HostSave.ToJson(world);
        Assert.Equal(caps, HostSave.FromJson(json).Settings.EscortCaps);
        var node = JsonNode.Parse(json)!;
        node["settings"]!["escort_caps"] = null;
        Assert.Throws<InvalidDataException>(() => HostSave.FromJson(node.ToJsonString()));
    }

    [Theory]
    [InlineData("thrusters", -1)]
    [InlineData("thrusters", 11)]   // the flagship's 11 drive slots: no cap below it
    [InlineData("jets", 8)]
    [InlineData("fuel_tanks", 16)]
    [InlineData("crew_pods", -2)]
    [InlineData("crew_pods", 16)]
    public void CapsOutOfRangeAreRefused(string cap, int value)
    {
        var caps = cap switch
        {
            "thrusters" => new EscortCaps(Thrusters: value),
            "jets" => new EscortCaps(Jets: value),
            "fuel_tanks" => new EscortCaps(FuelTanks: value),
            _ => new EscortCaps(CrewPods: value),
        };
        Assert.Throws<ArgumentOutOfRangeException>(caps.Check);
        Assert.Throws<ArgumentOutOfRangeException>(() => GameWorld.NewGame(new GameSettings { EscortCaps = caps },
            NewGameData.Load(DataDir), "host", "Host"));
        var node = JsonNode.Parse(HostSave.ToJson(GameWorld.NewGame(new GameSettings(), NewGameData.Load(DataDir), "host", "Host")))!;
        node["settings"]!["escort_caps"]![cap] = value;
        Assert.Contains("escort caps", Assert.Throws<InvalidDataException>(() => HostSave.FromJson(node.ToJsonString())).Message);
    }

    [Fact]
    public void TheHighestCapsAreOneBelowTheFlagshipsSlots()
    {
        var most = new EscortCaps(Thrusters: 10, Jets: 7, FuelTanks: 15, CrewPods: 15);
        most.Check();
        new EscortCaps(0, 0, 0, 0).Check();
        _ = GameWorld.NewGame(new GameSettings { EscortCaps = most }, NewGameData.Load(DataDir), "host", "Host");
        Assert.Contains("isn't from 0 to 10 (below the flagship's 11)",
            Assert.Throws<ArgumentOutOfRangeException>(() => (most with { Thrusters = 11 }).Check()).Message);
    }

    // Outfitting's menu with the cursor in Modules, on slot 0 of the module row.
    private static OutfitMenu InModules(Outfitting rules)
    {
        var menu = new OutfitMenu(rules, rules.Apply);
        menu.Open();
        menu.Key(MenuKey.Down);
        menu.Key(MenuKey.Select);
        return menu;
    }

    [Fact]
    public void TheMenuOffersTheUpgradesAndRefusesThemPastTheCaps()
    {
        // A crew pod at its cap: an empty module slot's choice opens on it, as the flagship's, and buying it is
        // refused, as one too dear is.
        var ship = Escort();
        var rules = new Outfitting(ship, NewGame(), escortCaps: new EscortCaps(CrewPods: 0));
        var menu = InModules(rules);
        Assert.Equal((ShipModules.EmptyModule, 0), (menu.State, menu.Item));
        Assert.Equal(OutfitOutcome.None, menu.Key(MenuKey.Select));
        Assert.Equal((true, ShipModules.CrewPod), (menu.Choosing, menu.State));
        menu.TakeOps();
        Assert.Equal(OutfitOutcome.Refused, menu.Key(MenuKey.Select));
        Assert.Empty(menu.TakeOps());
        Assert.Equal((true, 0, 100000u), (menu.Choosing, ship.Modules.Count(ShipModules.CrewPod), ship.ResourceUnits));
    }

    // The slots of a row an escort goes without.
    private static int[] Closed(Outfitting rules, SlotKind row) =>
        Enumerable.Range(0, Outfitting.Slots(row)).Where(i => rules.IsClosed(row, i)).ToArray();

    [Fact]
    public void AnEscortGoesWithoutTheSlotsPastItsCaps()
    {
        // The kit: 8 of the 11 drive slots and 6 of the 8 jet slots, from the front of the pods back.
        var ship = Escort();
        var rules = new Outfitting(ship, NewGame());
        Assert.Equal(new[] { 8, 9, 10 }, Closed(rules, SlotKind.Drive));
        Assert.Equal(new[] { 5, 7 }, Closed(rules, SlotKind.Jet));   // 6 is the kit's
        Assert.Empty(Closed(rules, SlotKind.Module));
        Assert.Empty(Closed(rules, SlotKind.Lander));
        Assert.False(rules.Apply(new Install(SlotKind.Drive, 9, ShipModules.FusionThruster)));
        Assert.False(rules.Apply(new Install(SlotKind.Jet, 5, ShipModules.TurningJets)));
        Assert.True(rules.Apply(new Install(SlotKind.Drive, 7, ShipModules.FusionThruster)));
        // Buying and selling leaves the same ones out, the kit's too.
        Assert.True(rules.Apply(new Remove(SlotKind.Jet, 6)));
        Assert.True(rules.Apply(new Remove(SlotKind.Drive, 5)));
        Assert.Equal(new[] { 8, 9, 10 }, Closed(rules, SlotKind.Drive));
        Assert.Equal(new[] { 5, 7 }, Closed(rules, SlotKind.Jet));
        // A ship outfitted before there were any: what's in them stays, others go instead, and one sold is closed.
        ship.Modules.SetDrive(9, ShipModules.FusionThruster);
        Assert.Equal(new[] { 4, 8, 10 }, Closed(rules, SlotKind.Drive));
        Assert.True(rules.Apply(new Remove(SlotKind.Drive, 9)));
        Assert.Equal(new[] { 8, 9, 10 }, Closed(rules, SlotKind.Drive));
        // Past a cap the host lowered: every empty slot, none of those held.
        ship = Escort();
        rules = new Outfitting(ship, NewGame(), escortCaps: new EscortCaps(Thrusters: 1));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 7, 8, 9, 10 }, Closed(rules, SlotKind.Drive));
        // Whatever it holds and wherever, it may fill as many slots as its cap says.
        for (int cap = 0; cap < ShipModules.DriveSlotCount; ++cap)
            for (int held = 0; held < 1 << ShipModules.DriveSlotCount; held += 7)
            {
                var slots = Enumerable.Range(0, ShipModules.DriveSlotCount)
                    .Select(i => (held >> i & 1) != 0 ? ShipModules.FusionThruster : ShipModules.EmptyDrive).ToArray();
                var closed = Enumerable.Range(0, slots.Length).Where(i => new EscortCaps(Thrusters: cap).IsClosed(true, slots, i)).ToArray();
                Assert.All(closed, i => Assert.Equal(ShipModules.EmptyDrive, slots[i]));
                Assert.Equal(Math.Max(cap, slots.Count(d => d == ShipModules.FusionThruster)), slots.Length - closed.Length);
            }
        // The flagship has them all.
        var flagship = new Outfitting(new TestShip { Modules = ship.Modules, ResourceUnits = 100000 }, NewGame());
        Assert.Empty(Closed(flagship, SlotKind.Drive));
        Assert.Empty(Closed(flagship, SlotKind.Jet));
    }

    [Fact]
    public void TheCursorPassesTheSlotsAnEscortGoesWithout()
    {
        var ship = Escort();
        var rules = new Outfitting(ship, NewGame());
        var menu = InModules(rules);
        int[] Around(MenuKey key, int n) => Enumerable.Range(0, n).Select(_ =>
        {
            menu.Key(key);
            return menu.Item;
        }).ToArray();
        menu.Key(MenuKey.Up);                         // the jets
        Assert.Equal((ShipModules.EmptyJet, 0), (menu.State, menu.Item));
        Assert.Equal(new[] { 1, 2, 3, 4, 6, 0 }, Around(MenuKey.Right, 6));
        Assert.Equal(new[] { 6, 4, 3, 2, 1, 0 }, Around(MenuKey.Left, 6));
        menu.Key(MenuKey.Up);                         // the drives
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 0 }, Around(MenuKey.Right, 8));

        // At a low cap a row starts at the first slot the ship has; one sold there may be bought again.
        rules = new Outfitting(ship, NewGame(), escortCaps: new EscortCaps(Thrusters: 2));
        menu = InModules(rules);
        menu.Key(MenuKey.Up);
        menu.Key(MenuKey.Up);
        Assert.Equal((ShipModules.EmptyDrive, 5), (menu.State, menu.Item));
        Assert.Equal(OutfitOutcome.Acted, menu.Key(MenuKey.Select));
        Assert.Equal(1, ship.Modules.Thrusters);
        Assert.Equal(OutfitOutcome.None, menu.Key(MenuKey.Select));
        Assert.Equal(OutfitOutcome.Acted, menu.Key(MenuKey.Select));
        Assert.Equal((2, ShipModules.FusionThruster), (ship.Modules.Thrusters, ship.Modules.DriveSlots[5]));

        // One sold from a slot it now goes without: the choice doesn't open there.
        ship.Modules.SetDrive(5, ShipModules.EmptyDrive);
        ship.Modules.SetDrive(9, ShipModules.FusionThruster);
        Assert.Equal(new[] { 6, 9 }, Around(MenuKey.Right, 2));
        Assert.Equal(OutfitOutcome.Acted, menu.Key(MenuKey.Select));
        Assert.Equal(OutfitOutcome.Refused, menu.Key(MenuKey.Select));
        Assert.False(menu.Choosing);

        // A row with none left: the keys come to rest, and up and down still leave it.
        ship.Modules.SetDrive(6, ShipModules.EmptyDrive);
        rules = new Outfitting(ship, NewGame(), escortCaps: new EscortCaps(Thrusters: 0));
        menu = InModules(rules);
        menu.Key(MenuKey.Up);
        menu.Key(MenuKey.Up);
        Assert.Equal(ShipModules.EmptyDrive, menu.State);
        menu.Key(MenuKey.Right);
        Assert.Equal(OutfitOutcome.Refused, menu.Key(MenuKey.Select));
        menu.Key(MenuKey.Down);
        Assert.Equal((ShipModules.EmptyJet, 0), (menu.State, menu.Item));
    }

    [Fact]
    public void AnEscortTurnsQuickerThanTheFlagship()
    {
        // 8 frames between turns with the kit's two jets, 1 with six (the owner, 2026-12-30); the flagship's are UQM's.
        Assert.Equal(new[] { 12, 10, 8, 6, 4, 2, 1, 1, 1 },
            Enumerable.Range(0, 9).Select(j => (int)ShipDrive.TurnWaitOf(ShipKind.Escort, j)));
        Assert.Equal(new[] { 17, 15, 13, 11, 9, 7, 5, 3, 1 },
            Enumerable.Range(0, 9).Select(j => (int)ShipDrive.TurnWaitOf(ShipKind.Flagship, j)));
        // In hyperspace and in battle, a new guest's and the host's.
        var world = GameWorld.NewGame(new GameSettings(), NewGameData.Load(DataDir), "host", "Host");
        world.Join("guest", "Guest");
        Assert.Equal((13, 8), (world.Host.Ship.Flight.Drive.TurnWait, world.Find("guest")!.Ship.Flight.Drive.TurnWait));
        var (rd, _, _) = SisShip.Describe(Sis, SisLoadout.From(ShipKind.Escort, Escort().Modules, 20));
        Assert.Equal(8, rd.Characteristics.TurnWait);
        // Its speed is the flagship's.
        Assert.Equal(ShipDrive.ForBattle(2, 2).MaxThrust, rd.Characteristics.MaxThrust);
    }

    // What a ship's outfitting draws as it opens, or for a drawing after it.
    private static List<UqmDraw> Outfitted(StarbaseShip ship, StarbaseShip? then = null, params ScreenOp[] ops)
    {
        var picture = new StarbasePicture(StarbaseScreensTests.Canvas(), StarbaseScreensTests.Placeholder, 1, 1,
            s => SisState.Of(s, "", ""));
        var opened = picture.Draw(new[] { new StarbaseDrawing(ship, new[] { new ScreenOp(ScreenOpKind.OutfitOpened, 1000) }) }, 0).ToList();
        return then is null ? opened : picture.Draw(new[] { new StarbaseDrawing(then, ops) }, 0).ToList();
    }

    [Fact]
    public void AnEscortsOutfittingLooksItsSize()
    {
        var kit = Escort().Modules;
        var flagship = Drawn(kit.ModuleSlots.ToArray(), 20) with { Drives = kit.DriveSlots.ToArray(), Jets = kit.JetSlots.ToArray() };
        var escort = flagship with { Caps = new EscortCaps() };
        string[] Texts(List<UqmDraw> calls) => calls.Where(c => c.Kind == UqmDrawKind.Text).Select(c => c.Text).ToArray();
        var texts = Texts(Outfitted(escort));
        Assert.Contains("ESCORT SHIP", texts);
        foreach (string count in new[] { "2/8", "2/6", "1/4", "0/2" })
            Assert.Contains(count, texts);
        Assert.Contains($"{1 + 17 - 8,4}", texts);        // the turning rate, an escort's
        // The flagship's is as UQM draws it.
        var plain = Texts(Outfitted(flagship));
        Assert.DoesNotContain("ESCORT SHIP", plain);
        Assert.DoesNotContain(plain, t => t.Contains('/'));
        Assert.Contains($"{1 + 17 - 13,4}", plain);

        // A plate on each view of each slot it goes without: 3 drives' and 2 jets'.
        int Rects(List<UqmDraw> calls, int w, int h) => calls.Count(c => c.Kind == UqmDrawKind.Rect && (c.Width, c.Height) == (w, h));
        var drawn = Outfitted(escort);
        Assert.Equal((3, 6, 2, 4), (Rects(drawn, 8, 3), Rects(drawn, 6, 4), Rects(drawn, 5, 2), Rects(drawn, 7, 8)));
        var none = Outfitted(flagship);
        Assert.Equal((0, 0, 0, 0), (Rects(none, 8, 3), Rects(none, 6, 4), Rects(none, 5, 2), Rects(none, 7, 8)));

        // Filled to a cap: its count says so after the piece, and the plates are drawn again.
        var full = escort with { Drives = Enumerable.Range(0, 11).Select(i => i < 8 ? ShipModules.FusionThruster : ShipModules.EmptyDrive).ToArray() };
        var after = Outfitted(escort, full, new ScreenOp(ScreenOpKind.ShipPiece, ShipModules.FusionThruster, 7), new ScreenOp(ScreenOpKind.FlagshipStats));
        Assert.Contains("8/8", Texts(after));
        Assert.NotEqual(after.First(c => c.Text == "8/8").Color, after.First(c => c.Text == "2/6").Color);
        Assert.Equal(6, Rects(after, 6, 4));
    }

    [Fact]
    public void AnEscortsCapsAreSentWithItsStarbaseDrawing()
    {
        var ship = Drawn(Escort().Modules.ModuleSlots.ToArray(), 20) with { Caps = new EscortCaps(10, 7, 15, 15) };
        StarbaseShip Sent(StarbaseShip s) => StarbaseDrawing.Decode(StarbaseDrawing.Encode(new[]
            { new StarbaseDrawing(s, new[] { new ScreenOp(ScreenOpKind.FlagshipStats) }) }))[0].Ship!;
        Assert.Equal(ship.Caps, Sent(ship).Caps);
        Assert.Null(Sent(ship with { Caps = null }).Caps);
        Assert.Throws<InvalidDataException>(() => Sent(ship with { Caps = new EscortCaps(Thrusters: 11) }));
        Assert.Throws<InvalidDataException>(() => Sent(ship with { Caps = new EscortCaps(CrewPods: 200) }));
    }

    // The points a drawing draws.
    private static int Points(List<UqmDraw> calls) => calls.Count(c => c.Kind == UqmDrawKind.Point);

    private static StarbaseShip Drawn(byte[] modules, int crew) => new(modules,
        Enumerable.Repeat(ShipModules.EmptyDrive, ShipModules.DriveSlotCount).ToArray(),
        Enumerable.Repeat(ShipModules.EmptyJet, ShipModules.JetSlotCount).ToArray(), crew, 1000, 1, 100, 0, "Ship", "Captain",
        0, 0, 20, 3, Enumerable.Range(1, ShipModules.Modules).ToArray(), 50);

    [Fact]
    public void TheScreensDrawAnEscortsCrewInItsPods()
    {
        // The crew fill the pods first; an escort's past them are its kit's, which have no seats on the picture.
        var noPod = Enumerable.Repeat(ShipModules.EmptyModule, ShipModules.ModuleSlotCount).ToArray();
        var pod = noPod.ToArray();
        pod[2] = ShipModules.CrewPod;
        int Drawing(StarbaseShip ship, params ScreenOp[] ops)
        {
            var picture = new StarbasePicture(StarbaseScreensTests.Canvas(), StarbaseScreensTests.Placeholder, 1, 1,
                s => SisState.Of(s, "", ""));
            picture.Draw(new[] { new StarbaseDrawing(ship, new[] { new ScreenOp(ScreenOpKind.YardOpened) }) }, 0);
            return Points(picture.Draw(new[] { new StarbaseDrawing(ship, ops) }, 0));
        }
        var blueprint = new ScreenOp(ScreenOpKind.Blueprint);
        // The shipyard's blueprint: a point a crew member in a pod (and those past it where the last was, as UQM's).
        Assert.Equal(Drawing(Drawn(pod, 0), blueprint) + 50, Drawing(Drawn(pod, 50), blueprint));
        Assert.Equal(Drawing(Drawn(pod, 0), blueprint) + 60, Drawing(Drawn(pod, 60), blueprint));
        // No pod: none for the kit's crew.
        Assert.Equal(Drawing(Drawn(noPod, 0), blueprint), Drawing(Drawn(noPod, 10), blueprint));
        // A crew member hired or sent away: its point in a pod, none past the pods.
        Assert.Equal(1, Drawing(Drawn(pod, 50), new ScreenOp(ScreenOpKind.CrewPoint, 1, 49)));
        Assert.Equal(1, Drawing(Drawn(pod, 49), new ScreenOp(ScreenOpKind.CrewPoint, 0, 49)));
        Assert.Equal(0, Drawing(Drawn(pod, 51), new ScreenOp(ScreenOpKind.CrewPoint, 1, 50)));
        Assert.Equal(0, Drawing(Drawn(noPod, 5), new ScreenOp(ScreenOpKind.CrewPoint, 0, 5)));
    }

    // The outfitting screen painted from the content, drawing after drawing.
    private static byte[] Painted(params StarbaseDrawing[] drawings)
    {
        using var p = ContentPackage.Open(TestContent.Package!);
        var animations = new AnimationSheets(p);
        var sheets = new Dictionary<string, SpriteSheet>();
        SpriteSheet Sheet(string s) => sheets.TryGetValue(s, out var sheet) ? sheet : sheets[s] = SpriteSheet.Load(animations, s);
        var maps = new ColorMaps();
        maps.Set(BinaryTable.Load(p, "colortable.main")[0]);
        var strings = GameStrings.Load(p);
        var fonts = new[] { "starcon", "tiny", "micro" }.ToDictionary(f => f, f => UqmFont.Load(p, "font." + f));
        var raster = new ScreenRaster((s, i) => Sheet(s).Render(i, maps), f => fonts[f]);
        var picture = new StarbasePicture(StarbaseScreensTests.Canvas(), i => strings[i], 1, 1, s => SisState.Of(s, "", ""));
        foreach (var d in drawings)
            raster.Paint(picture.Draw(new[] { d }, 0));
        return raster.Rgba.ToArray();
    }

    [ContentTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASlotThatOpensLosesItsPlate(bool drive)
    {
        // A ship outfitted before there were plates, with jets in slots 0, 5 and 6 (4 and 7 plated), or thrusters in
        // 5, 6 and 9 (7, 8 and 10): the one in 5, or 9, sold, it's plated and 4, or 7, opens. The screen is then as
        // one opened on the ship as it is.
        var kit = Escort().Modules;
        if (drive)
            kit.SetDrive(9, ShipModules.FusionThruster);
        else
            kit.SetJet(5, ShipModules.TurningJets);
        StarbaseShip Now() => Drawn(kit.ModuleSlots.ToArray(), 20) with
            { Drives = kit.DriveSlots.ToArray(), Jets = kit.JetSlots.ToArray(), Caps = new EscortCaps() };
        StarbaseDrawing Opened() => new(Now(), new[] { new ScreenOp(ScreenOpKind.OutfitOpened, 1000) });
        var before = Opened();
        int sold = drive ? 9 : 5;
        if (drive)
            kit.SetDrive(sold, ShipModules.EmptyDrive);
        else
            kit.SetJet(sold, ShipModules.EmptyJet);
        var after = Painted(before, new StarbaseDrawing(Now(), new[]
        {
            new ScreenOp(ScreenOpKind.ShipPiece, drive ? ShipModules.EmptyDrive : ShipModules.EmptyJet, sold),
            new ScreenOp(ScreenOpKind.FlagshipStats),
        }));
        var afresh = Painted(Opened());
        Assert.NotEqual(Painted(before), afresh);
        var differ = Enumerable.Range(0, afresh.Length / 4).Where(i => !afresh.AsSpan(i * 4, 4).SequenceEqual(after.AsSpan(i * 4, 4)))
            .Select(i => (X: i % ScreenRaster.Width, Y: i / ScreenRaster.Width))
            .Where(at => at.X < UqmCanvas.SpaceWidth).ToList();   // the status area's ship is drawn by its own operations
        Assert.True(differ.Count == 0, $"{differ.Count} pixels differ: {string.Join(" ", differ.Take(60))}");
    }
}
