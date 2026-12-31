// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crateris.Core.Combat;
using Crateris.Core.Uqm;
using Crateris.Presentation;

namespace Crateris.Core.Tests;

/// <summary>
/// What moves behind the ship in hyperspace and QuasiSpace, against what
/// UQM's own code draws there (tests/golden/hyperspace-draw.json, recorded
/// by golden/hyperspace.c built with RECORD_SPACE).
/// </summary>
[Trait("Topic", "hyperspace")]
public class HyperBackgroundTests
{
    private static readonly JsonElement Root = Golden.Load("hyperspace-draw");

    public static IEnumerable<object[]> Runs() =>
        from s in Root.GetProperty("scenarios").EnumerateArray()
        from part in new[] { "frames", "after" }
        where s.TryGetProperty(part, out _)
        select new object[] { s.GetProperty("name").GetString()!, part };

    /// <summary>Every recorded frame's stars and ambient elements are UQM's: their places, frames, colours and order.</summary>
    [Theory]
    [MemberData(nameof(Runs))]
    public void TheBackgroundIsDrawnAsUqmDrawsIt(string name, string part)
    {
        static JsonElement Named(JsonElement scenarios, string name) =>
            scenarios.EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
        var run = Named(Root.GetProperty("scenarios"), name);
        var source = Named(Golden.Load(run.GetProperty("from").GetString()!).GetProperty("scenarios"), name);
        var want = run.GetProperty(part).EnumerateArray().ToList();
        var frames = source.GetProperty(part).EnumerateArray().ToList();
        Assert.Equal(frames.Count - 1, want.Count);

        // UQM's numbers: Battle's seed makes the stars; then each frame's, of which the background takes
        // SeedUniverse's, AddAmbientElement's and MoveGalaxy's.
        var input = source.GetProperty("input");
        uint seed = part == "frames" ? input.GetProperty("seed").GetUInt32() : input.GetProperty("after").GetProperty("seed").GetUInt32();
        var random = new TfbRandom(source.GetProperty(part == "frames" ? "start_seed" : "after_start_seed").GetUInt32());
        var numbers = new Queue<uint>();
        void Take(int record)
        {
            foreach (var place in frames[record][6].EnumerateArray().Select(p => p.GetString()!))
            {
                if (record == 0 && place is "InitGalaxy" or "spawn_ship")
                    continue;   // before start_seed
                uint n = random.Next();
                if (place is "SeedUniverse" or "AddAmbientElement" or "MoveGalaxy")
                    numbers.Enqueue(n);
            }
            Assert.Equal(frames[record][7].GetUInt32(), random.Seed);
        }

        var background = new HyperBackground(Battle.Galaxy(seed), numbers.Dequeue);
        (int X, int Y) Place(int record) => (frames[record][0].GetInt32(), frames[record][1].GetInt32());
        Assert.Equal(Place(0), Place(1));   // at rest in the first frame, as the background starts
        Take(0);
        int whole = 0;
        for (int t = 0; t < want.Count; ++t)
        {
            Take(t + 1);
            // Frame t's own MoveGalaxy is in the next record, as is SeedUniverse of frame t + 1: left for the next frame.
            var (x, y) = Place(t + 1);
            bool quasi = source.GetProperty("input").TryGetProperty("side", out _) && frames[t][9].GetInt32() >= 2;
            background.Show(t, x, y, quasi);
            var got = background.Stars.Select(s => s.Frame < 0
                    ? new JsonArray("p", s.X, s.Y, background.PointColor.R, background.PointColor.G, background.PointColor.B)
                    : new JsonArray("s", HyperBackground.Sheet, s.Frame, s.X, s.Y))
                .Concat(background.Ambients.Select(a => new JsonArray("s", HyperBackground.Sheet, a.Frame, a.X, a.Y)))
                .Select(c => c.ToJsonString()).ToList();
            string where = $"{name} {part} frame {t}";
            if (want[t].ValueKind == JsonValueKind.String)
            {
                string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("[" + string.Join(",", got) + "]")))[..16];
                Assert.True(want[t].GetString() == hash.ToLowerInvariant(), $"{where}: not UQM's (by the hash)");
                continue;
            }
            Assert.Equal(want[t].EnumerateArray().Select(c => JsonNode.Parse(c.GetRawText())!.ToJsonString()), got);
            // UQM draws a new element under the others: those in the first frame of either kind.
            Assert.All(background.Ambients, a => Assert.Equal(a.Frame is 0 or 14, a.New));
            ++whole;
        }
        Assert.True(whole >= 2);
    }

    private static List<object> Drawn(HyperBackground b) =>
        b.Stars.Cast<object>().Concat(b.Ambients.Cast<object>()).ToList();

    [Fact]
    public void AFrameAlreadyShownOrAPauseChangesNothing()
    {
        var b = new HyperBackground(7);
        for (int f = 100; f < 130; ++f)
            b.Show(f, 5000, 6000, false);
        var before = Drawn(b);
        b.Show(129, 5000, 6000, false);
        Assert.Equal(before, Drawn(b));
        // A long pause: its frames aren't played, and it goes on from where it stood.
        for (int f = 130; f < 400; ++f)
            b.Show(f, 5000, 6000, false, standing: true);
        Assert.Equal(before, Drawn(b));
        b.Show(400, 5000, 6000, false);
        var after = Drawn(b);
        Assert.NotEqual(before, after);
        Assert.Equal(before.Take(180).Cast<HyperBackgroundStar>().Select(s => (s.X, s.Y)),
            after.Take(180).Cast<HyperBackgroundStar>().Select(s => (s.X, s.Y)));
    }

    /// <summary>Made during a pause (a game joined, or a crossing that ends in one): it's drawn, and stands still.</summary>
    [Fact]
    public void ItsDrawnWhenMadeDuringAPause()
    {
        var b = new HyperBackground(7);
        foreach (var (start, quasi) in new[] { (100, false), (200, true) })
        {
            b.Show(start, 5000, 6000, quasi, standing: true);
            Assert.Equal(quasi, b.Quasi);
            Assert.Equal(180, b.Stars.Count());
            var before = Drawn(b);
            for (int f = start + 1; f < start + 100; ++f)
                b.Show(f, 5000, 6000, quasi, standing: true);
            Assert.Equal(before, Drawn(b));
        }
    }

    /// <summary>Snapshots missed: the frames between are played, the same as one by one.</summary>
    [Fact]
    public void MissedFramesArePlayed()
    {
        HyperBackground one = new(12), some = new(12);
        for (int f = 0; f <= 60; ++f)
        {
            one.Show(f, 5000 + 16 * f, 60000 - 8 * f, false);
            if (f % 4 == 0)
                some.Show(f, 5000 + 16 * f, 60000 - 8 * f, false);
        }
        Assert.Contains(one.Ambients, a => !a.New);
        Assert.Equal(Drawn(one), Drawn(some));
    }

    /// <summary>Made afresh after a crossing, a load or a while elsewhere, with nothing left of the ambient elements.</summary>
    [Fact]
    public void ItsMadeAfreshAfterACrossingALoadOrAWhileElsewhere()
    {
        foreach (var (frame, quasi) in new[] { (41L, true), (5L, false), (40L + HyperBackground.MostBehind + 1, false) })
        {
            var b = new HyperBackground(3);
            for (int f = 0; f <= 40; ++f)
                b.Show(f, 5000, 6000, false);
            Assert.NotEmpty(b.Ambients);
            var places = b.Stars.Select(s => (s.X, s.Y)).ToList();
            b.Show(frame, 5000, 6000, quasi);
            Assert.Equal(quasi, b.Quasi);
            Assert.All(b.Ambients, a => Assert.True(a.New));
            Assert.NotEqual(places, b.Stars.Select(s => (s.X, s.Y)));
        }
    }
}
