// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Runtime.CompilerServices;

namespace Crateris.Core.Tests;

/// <summary>What the tests' assembly sets up as it loads, before any test.</summary>
internal static class TestAssembly
{
    // The tests check a captain's window's marks shown against every mark made: kept, as the game doesn't keep them
    // (audit finding F57).
#pragma warning disable CA2255   // a test assembly's own set-up
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Init()
    {
        Crateris.Core.Combat.SilhouetteMarks.KeepAllByDefault = true;
        // A new escort is free at the host's place at once, without the two seconds of its undocking, so a test's
        // guest can steer from the frame it joins in. UndockingTests turn it on in their worlds.
        Crateris.Core.World.GameWorld.UndocksByDefault = false;
    }
}
