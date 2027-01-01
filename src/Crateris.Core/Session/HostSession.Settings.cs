// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.


using System.Globalization;
using Crateris.Core.Hyperspace;
using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>
/// The world's rules the host may change from the chat (<c>/set</c>,
/// docs/plans/online-lobby.md, item 10): every number of
/// <see cref="GameSettings"/> that playtesting is to set, and those like
/// them. Left out: the input delay, which each guest is given as they join;
/// the most things in a battle, a limit no one should meet; and a new
/// escort's name, which its player changes.
/// </summary>
public sealed partial class HostSession
{
    /// <summary>The longest time the chat accepts between two rolls for alien ships, and for a portal to stay open, in seconds.</summary>
    public const int LongestRoll = 600, LongestPortal = (int)GameSettings.MostPortalCloseSeconds;

    /// <summary>The most crew a new escort may be set to start with: a crew pod's.</summary>
    public const int MostKitCrew = Data.ShipLoadout.CrewPodCapacity;

    private static readonly GameSettings Starts = new();

    private IEnumerable<HostSetting> WorldSettings()
    {
        static string Said(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
        static string Counted(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
        return new[]
        {
            HostSetting.Number("encounters", "the seconds between two rolls for alien ships in hyperspace; fewer seconds bring more ships", 1, LongestRoll, (int)Starts.SecondsPerEncounterRoll,
                () => Said(World.Settings.SecondsPerEncounterRoll), n => Done(s => s with { SecondsPerEncounterRoll = n }, $"Alien ships may come in hyperspace every {Counted(n, "second")} now.")),
            HostSetting.Number("groups", "the most groups of alien ships in hyperspace at once", 1, GameSettings.MostHyperspaceEncounters, Starts.MaxHyperspaceEncounters,
                () => $"{World.Settings.MaxHyperspaceEncounters}", n => Done(s => s with { MaxHyperspaceEncounters = n }, $"Up to {Counted(n, "group")} of alien ships may be in hyperspace now."
                    + (World.Encounters?.List.Count > n ? " Those there stay." : ""))),
            HostSetting.Number("journey", "how many days a ship the Talking Pet hypnotises is gone", 1, GameSettings.MostJourneyDays, Starts.JourneyDays,
                () => $"{World.Settings.JourneyDays}", n => Done(s => s with { JourneyDays = n }, $"A hypnotised ship is gone for {Counted(n, "day")} now.")),
            HostSetting.Number("portal", "how many seconds a portal stays open for the others to follow", 1, LongestPortal, (int)Starts.PortalCloseSeconds,
                () => Said(World.Settings.PortalCloseSeconds), n => Done(s => s with { PortalCloseSeconds = n }, $"A portal now stays open for {Counted(n, "second")} after a ship goes through.")),
            HostSetting.Decimal("arena", "how many times UQM's size a battle's space is, each way", 1, Combat.ArenaSize.MaxScale, Starts.BattleArenaScale,
                () => Said(World.Settings.BattleArenaScale), n => Done(s => s with { BattleArenaScale = n }, $"The next battle's space is {Said(n)} times UQM's each way.")),
            HostSetting.Number("reach", "how close a ship must fly to a battle, a wreck or a container to reach it, in pixels", 1, GameSettings.MostBattleMarkerReach, Starts.BattleMarkerReach,
                () => $"{World.Settings.BattleMarkerReach}", n => Done(s => s with { BattleMarkerReach = n }, $"A ship now reaches battles, wrecks and containers from {Counted(n, "pixel")} away.")),
            HostSetting.Group("kit", "what the escort of a player who's new to the game starts with", new[]
            {
                Kit("thrusters", "a new escort's fusion thrusters", 1, ShipModules.DriveSlotCount - 1, k => k.Thrusters, (k, n) => k with { Thrusters = n }),
                Kit("jets", "a new escort's turning jets", 1, ShipModules.JetSlotCount - 1, k => k.Jets, (k, n) => k with { Jets = n }),
                Kit("tanks", "a new escort's fuel tanks", 0, ShipModules.ModuleSlotCount - 1, k => k.FuelTanks, (k, n) => k with { FuelTanks = n }),
                Kit("bays", "a new escort's storage bays", 0, ShipModules.ModuleSlotCount - 1, k => k.StorageBays, (k, n) => k with { StorageBays = n }),
                Kit("guns", "a new escort's guns", 0, ShipModules.WeaponSlots.Count, k => k.Guns, (k, n) => k with { Guns = n }),
                Kit("landers", "a new escort's landers", 0, ShipHold.MaxLanders, k => k.Landers, (k, n) => k with { Landers = n }),
                Kit("crew", "a new escort's crew, and its room for crew without crew pods", 1, MostKitCrew, k => k.Crew, (k, n) => k with { Crew = n, CrewCapacity = n }),
                Kit("fuel", "a new escort's fuel", 1, (int)(Fuel.TankCapacity(ShipModules.ModuleSlotCount - 1) / Fuel.Scale), k => (int)(k.Fuel / Fuel.Scale), (k, n) => k with { Fuel = (uint)n * Fuel.Scale }),
            }),
            HostSetting.Group("caps", "the most of each module an escort may buy", new[]
            {
                Cap("thrusters", "fusion thrusters", ShipModules.DriveSlotCount - 1, c => c.Thrusters, (c, n) => c with { Thrusters = n }),
                Cap("jets", "turning jets", ShipModules.JetSlotCount - 1, c => c.Jets, (c, n) => c with { Jets = n }),
                Cap("tanks", "fuel tanks", ShipModules.ModuleSlotCount - 1, c => c.FuelTanks, (c, n) => c with { FuelTanks = n }),
                Cap("pods", "crew pods", ShipModules.ModuleSlotCount - 1, c => c.CrewPods, (c, n) => c with { CrewPods = n }),
            }),
        };
    }

    private IReadOnlyList<string> Done(Func<GameSettings, GameSettings> change, string said)
    {
        World.Change(change);
        return new[] { said };
    }

    // A part of a new escort's kit: one its slots or its tanks have no room for is refused.
    private HostSetting Kit(string part, string about, int least, int most, Func<Data.ShipLoadout, int> read, Func<Data.ShipLoadout, int, Data.ShipLoadout> with) =>
        HostSetting.Number($"kit {part}", about, least, most, read(Starts.EscortLoadout), () => $"{read(World.Settings.EscortLoadout)}", n =>
        {
            var kit = with(World.Settings.EscortLoadout, n);
            if (kit.FuelTanks + kit.StorageBays + kit.Guns > ShipModules.ModuleSlotCount)
                return new[] { $"There's no room: an escort has {ShipModules.ModuleSlotCount} slots for its tanks, bays and guns together." };
            uint holds = Fuel.TankCapacity(kit.FuelTanks);
            if (part == "fuel" && kit.Fuel > holds)
                return new[] { $"There's no room: its tanks hold {holds / Fuel.Scale} units of fuel. /set kit tanks gives it more." };
            bool less = kit.Fuel > holds;   // fewer tanks: the fuel that fits
            return Done(s => s with { EscortLoadout = less ? kit with { Fuel = holds } : kit },
                $"A new escort starts with {part} {n} now{(less ? $", and fuel {holds / Fuel.Scale}, all its tanks hold" : "")}. Those in the game stay as they are.");
        });

    // A cap: an escort past a lowered one keeps what it has (EscortCaps).
    private HostSetting Cap(string part, string what, int most, Func<EscortCaps, int> read, Func<EscortCaps, int, EscortCaps> with) =>
        HostSetting.Number($"caps {part}", $"the most {what}", 0, most, read(Starts.EscortCaps), () => $"{read(World.Settings.EscortCaps)}", n =>
            Done(s => s with { EscortCaps = with(s.EscortCaps, n) }, $"An escort may buy {what} up to {n} now. One that has more keeps them."));
}
