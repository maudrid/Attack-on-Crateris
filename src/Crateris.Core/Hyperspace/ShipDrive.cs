// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
// Ported from The Ur-Quan Masters 0.8.0 (src/uqm/ships/sis_ship/sis_ship.c:
// init_sis, InitDriveSlots, InitJetSlots), Copyright Paul Reiche, Fred Ford
// and Toys for Bob, Inc. 1992-2002, and the UQM contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.World;

namespace Crateris.Core.Hyperspace;

/// <summary>
/// Flight characteristics of a player ship, derived from its thrusters and
/// turning jets the way init_sis does for the flagship (InitDriveSlots,
/// InitJetSlots): in hyperspace, and in battle (the flagship's battle
/// description, <see cref="Combat.SisShip"/>). Escorts use the same rules
/// (stage 4, decision 3) but turn quicker, being smaller
/// (<see cref="TurnWaitOf"/>).
/// </summary>
public readonly record struct ShipDrive(int MaxThrust, int ThrustIncrement, int ThrustWait, int TurnWait)
{
    // sis_ship.c base values.
    private const int BaseMaxThrust = 10;
    private const int BaseThrustIncrement = 4;
    private const int BaseThrustWait = 6;
    private const int BaseTurnWait = 17;
    private const int TurnWaitPerJet = 2;

    // Ours (the owner, 2026-12-30): an escort waits 8 frames between turns with its kit's two jets, and 1 with six.
    private const int EscortBaseTurnWait = 12, LeastTurnWait = 1;
    private const int HyperspaceThrustPenalty = 4;

    public const int MaxThrusters = 11;  // NUM_DRIVE_SLOTS
    public const int MaxJets = 8;        // NUM_JET_SLOTS

    /// <summary>init_sis in hyperspace, for a ship with this many thrusters and jets.</summary>
    public static ShipDrive ForHyperspace(int thrusters, int jets, ShipKind kind = ShipKind.Flagship) =>
        Make(thrusters, jets, kind, hyperspace: true);

    /// <summary>init_sis in battle, for a ship with this many thrusters and jets.</summary>
    public static ShipDrive ForBattle(int thrusters, int jets, ShipKind kind = ShipKind.Flagship) =>
        Make(thrusters, jets, kind, hyperspace: false);

    /// <summary>
    /// The frames a ship waits between turns with this many turning jets,
    /// in hyperspace, in a system and in battle alike: 2 fewer a jet, from
    /// the flagship's 17 (init_sis, ip.c's IP_SHIP_TURN_WAIT) or an
    /// escort's 12, and never less than 1 (the flagship's with all 8).
    /// </summary>
    public static byte TurnWaitOf(ShipKind kind, int jets) =>
        (byte)Math.Max(LeastTurnWait, (kind == ShipKind.Flagship ? BaseTurnWait : EscortBaseTurnWait) - TurnWaitPerJet * jets);

    private static ShipDrive Make(int thrusters, int jets, ShipKind kind, bool hyperspace)
    {
        if (thrusters < 0 || thrusters > MaxThrusters)
            throw new ArgumentOutOfRangeException(nameof(thrusters));
        if (jets < 0 || jets > MaxJets)
            throw new ArgumentOutOfRangeException(nameof(jets));

        // inHQSpace: max_thrust -= 4, before the drive slots are counted.
        int maxThrust = BaseMaxThrust - (hyperspace ? HyperspaceThrustPenalty : 0);
        maxThrust += 2 * thrusters;
        int thrustWait = (byte)(BaseThrustWait - (thrusters >> 1));
        maxThrust = (maxThrust / BaseThrustIncrement + 1) * BaseThrustIncrement;
        return new ShipDrive(maxThrust, BaseThrustIncrement, thrustWait, TurnWaitOf(kind, jets));
    }
}
