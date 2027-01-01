// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Systems;
using Crateris.Core.Uqm;

namespace Crateris.Core.World;

// The undocking of a player's first escort (docs/differences.md row 14; the owner, 2027-01-01). The escort starts
// at the host's place, facing as the host's ship does, and backs out from under it: straight back, slowly at first
// and slowly at the end, until it lies just behind where the host's ship was. In a system whose view has no room
// behind the host's ship, it comes out to a side instead. Its player can't steer meanwhile, and nothing can touch it.
// The host's ship isn't held.
public sealed partial class GameWorld
{
    /// <summary>How long a new escort's undocking takes, in world frames.</summary>
    public const int UndockFrames = 2 * GameClock.FramesPerSecond;

    /// <summary>
    /// How far behind the host's ship the escort stops, centre to centre, in
    /// pixels of UQM's screen: a little more than half of each ship's length
    /// (the flagship's picture is up to 54 pixels long in hyperspace and 15
    /// in a system, and the escort's is three quarters of that).
    /// </summary>
    public const int UndockHyperPixels = 52, UndockSystemPixels = 16;

    /// <summary>
    /// Whether new escorts undock from the host's ship in a world just made.
    /// Always so in the game; most tests turn it off, so that a guest can
    /// steer from the frame it joins in.
    /// </summary>
    internal static bool UndocksByDefault { get; set; } = true;

    /// <summary>Whether new escorts undock in this world, or are free at the host's place at once (<see cref="UndocksByDefault"/>).</summary>
    internal bool Undocks { get; set; } = UndocksByDefault;

    // The players whose ships are undocking in this frame (UndockStep).
    private readonly List<Player> _undocking = new();

    // How far back the escort is, of a whole distance, after a number of the undocking's frames (3t^2 - 2t^3).
    private static int UndockedBy(int distance, int frames) =>
        (int)((long)distance * frames * frames * (3 * UndockFrames - 2 * frames) / ((long)UndockFrames * UndockFrames * UndockFrames));

    // How far the undocking's next frame takes a ship, of a whole distance.
    private static (int Dx, int Dy) UndockMove(PlayerShip ship, int distance)
    {
        int angle = UqmMath.FacingToAngle(ship.UndockToward), done = UndockFrames - ship.UndockFramesLeft;
        int from = UndockedBy(distance, done), to = UndockedBy(distance, done + 1);
        return (UqmMath.Cosine(angle, to) - UqmMath.Cosine(angle, from), UqmMath.Sine(angle, to) - UqmMath.Sine(angle, from));
    }

    // The ways an escort may come out, in the order they're tried, as turns from its facing: straight back, back to
    // either side, and to either side.
    private static readonly int[] UndockTurns = { 8, 6, 10, 4, 12 };

    // The way a ship in a system comes out: the first its view has room for.
    private static int UndockWay(IpFlight ip, int distance)
    {
        foreach (int turn in UndockTurns)
        {
            int way = UqmMath.NormalizeFacing(ip.Facing + turn), angle = UqmMath.FacingToAngle(way);
            if (ip.HasRoom(UqmMath.Cosine(angle, distance), UqmMath.Sine(angle, distance)))
                return way;
        }
        return UqmMath.NormalizeFacing(ip.Facing + UndockTurns[0]);
    }

    // A flying ship's undocking, before its flight's frame: the ship goes on its way a little, unless that would bring it
    // onto something (a star, a portal, a world, a group of ships) or out of its view; then it waits where it is.
    // Returns whether the ship is undocking, in which case its keys aren't taken.
    private bool UndockStep(Player player)
    {
        var ship = player.Ship;
        if (ship.UndockFramesLeft == 0)
            return false;
        _undocking.Add(player);
        if (ship.Ip is { } ip)
        {
            int distance = UndockSystemPixels * ip.ScaleRadius / IpGeometry.DisplayToLoc;
            if (ship.UndockFramesLeft == UndockFrames)
                ship.UndockToward = UndockWay(ip, distance);
            var (dx, dy) = UndockMove(ship, distance);
            var groups = SystemGroups?.Systems.GetValueOrDefault(ship.SystemStar!.Value)?.Groups
                .Where(g => g.InSystem && g.SysLoc == ip.View).Select(g => new IpPoint(g.LocX, g.LocY)).ToList();
            ip.Untouchable = true;
            ip.Back(dx, dy, groups ?? new());
        }
        else
        {
            if (ship.UndockFramesLeft == UndockFrames)
                ship.UndockToward = UqmMath.NormalizeFacing(ship.Flight.Facing + UndockTurns[0]);
            var (dx, dy) = UndockMove(ship, UndockHyperPixels << Units.OneShift);
            var (x, y) = (ship.Flight.LogX, ship.Flight.LogY);
            var before = ThingsTouched(ship);
            ship.Flight.LogX = Math.Clamp(x + dx, 0, Units.MaxXLogical);
            ship.Flight.LogY = Math.Clamp(y + dy, 0, Units.MaxYLogical);
            if (!ThingsTouched(ship).IsSubsetOf(before))
                (ship.Flight.LogX, ship.Flight.LogY) = (x, y);
        }
        return true;
    }

    // What a ship in hyperspace or QuasiSpace touches where it is: stars, portals and groups of ships.
    private HashSet<object> ThingsTouched(PlayerShip ship)
    {
        var touched = new HashSet<object>();
        if (Shapes is not { } shapes)
            return touched;
        var f = ship.Flight;
        bool quasi = ship.InQuasiSpace;
        if (Systems is not null)
            foreach (Star s in Systems.Map.Of(quasi).InYRange(f.UniverseY - StarContact.ReachY, f.UniverseY + StarContact.ReachY))
                if (StarContact.InReach(s, f.UniverseX, f.UniverseY)
                        && StarContact.Touches(f, shapes, shapes.Stars(quasi)[s.HyperspaceFrame], s.X, s.Y, ship.Kind))
                    touched.Add(s);
        foreach (var (x, y, frame, _) in OpenPortals(quasi))
            if (StarContact.InReach(x, y, f.UniverseX, f.UniverseY)
                    && StarContact.Touches(f, shapes, shapes.Stars(quasi)[frame], x, y, ship.Kind))
                touched.Add((x, y));
        if (!quasi && Encounters is { } encounters)
            foreach (var e in encounters.List)
                if (encounters.Touch(f, shapes, ship.Kind, StarContact.SpritePosition(f), other => other == e) is not null)
                    touched.Add(e);
        return touched;
    }

    // After everything a flying ship can touch: a frame of each undocking done. A ship put out of flight meanwhile
    // (in orbit, in a battle, in a talk) has no more of its undocking to come.
    private void EndUndockSteps()
    {
        foreach (var p in _players)
        {
            var ship = p.Ship;
            if (ship.UndockFramesLeft == 0 || !p.InWorld || ship.Entry is not null)
                continue;
            if (_undocking.Contains(p) && ship.Battle is null
                    && ship.Activity is Activity.Hyperspace or Activity.OuterSystem or Activity.InnerSystem)
            {
                // Undocked: its player's message goes, if it hasn't yet (a player back from leaving mid-undocking had less to see).
                if (--ship.UndockFramesLeft == 0)
                    p.UndockPending = false;
            }
            else
                ship.UndockFramesLeft = 0;
            if (ship.UndockFramesLeft == 0)
                StopUndocking(ship);
        }
        _undocking.Clear();
    }

    // No more of a ship's undocking: it's free where it is.
    private static void StopUndocking(PlayerShip ship)
    {
        ship.UndockFramesLeft = 0;
        if (ship.Ip is { } ip)
            ip.Untouchable = false;
    }
}
