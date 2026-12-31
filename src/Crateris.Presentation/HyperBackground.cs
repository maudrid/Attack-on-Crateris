// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// Ported from The Ur-Quan Masters 0.8.0 (src/uqm/galaxy.c: InitGalaxy and
// MoveGalaxy in hyperspace; src/uqm/hyper.c: AddAmbientElement and its call
// in SeedUniverse), Copyright Paul Reiche, Fred Ford and Toys for Bob, Inc.
// 1992-2002, and the UQM contributors, under the GNU GPL 2 or later.

using Crateris.Core.Combat;
using Crateris.Core.Systems;
using Crateris.Core.Uqm;
using Crateris.Core.World;

namespace Crateris.Presentation;

/// <summary>One of the background's 180 stars on the screen: a frame of <see cref="HyperBackground.Sheet"/>, or with frame -1 a point.</summary>
public readonly record struct HyperBackgroundStar(int X, int Y, int Frame);

/// <summary>
/// An ambient element on the screen, a frame of <see cref="HyperBackground.Sheet"/>.
/// <paramref name="New"/>: in its first frame, which UQM draws under
/// hyperspace's stars, and its later ones over them.
/// </summary>
public readonly record struct HyperAmbient(int X, int Y, int Frame, bool New);

/// <summary>
/// What moves behind the ship in hyperspace and QuasiSpace, as UQM draws it:
/// three planes of stars (galaxy.c), the near two each running through 32
/// frames of graphics.ambient, the far one points, scrolling at twice, once
/// and half the speed of hyperspace's own stars; and the ambient elements
/// (hyper.c), which appear at random places near the ship, one frame in
/// eight, and play 14 or 12 frames.
///
/// Each player's screen makes its own, from numbers of its own: nothing in
/// the game depends on them. It plays one frame for each of the world's,
/// and stands still while the world is paused (a background made during a
/// pause plays its first frame).
/// </summary>
public sealed class HyperBackground
{
    public const string Sheet = "graphics.ambient";

    /// <summary>The frames of the sheet drawn here; the radar's follow them.</summary>
    public const int Frames = 90;

    /// <summary>The most world frames played one by one; after more (the player was elsewhere), the background is made afresh, unless the world is paused.</summary>
    public const int MostBehind = GameClock.FramesPerSecond;

    private const int Big = BattleGalaxy.BigStars, Med = BattleGalaxy.MedStars, Count = BattleGalaxy.NumStars;
    // MoveGalaxy's star_frame_ofs: where the big and the medium stars' 32 frames start.
    private const int BigFrames = 32 + 26, MedFrames = 26, StarFrames = 32;
    // units.h.
    private const int MaxVisReduction = 2;

    // An ambient element: where it's drawn with the ship at (0, 0), its first frame, its frames, and how many it has had.
    private readonly record struct Ambient(long X, long Y, int First, int Life, int Age);

    private readonly Func<uint> _next;
    private readonly Func<IReadOnlyList<(short X, short Y)>> _galaxy;
    // Each star's place in its plane (log_star_array), and on the screen as last drawn (the display list's).
    private readonly int[] _x = new int[Count], _y = new int[Count], _px = new int[Count], _py = new int[Count];
    private readonly int[] _phase = new int[Big + Med];
    private readonly List<Ambient> _ambients = new();   // the newest first, as UQM inserts them
    private long _frame;
    private int _logX, _logY;
    private bool _made;

    public HyperBackground(uint seed)
    {
        var random = new TfbRandom(seed);
        _next = random.Next;
        _galaxy = () => Battle.Galaxy(random.Next());
    }

    /// <summary>A background with these stars (InitGalaxy's) and numbers, to play a recording of UQM's.</summary>
    public HyperBackground(IReadOnlyList<(short X, short Y)> stars, Func<uint> next)
    {
        _next = next;
        _galaxy = () => stars;
    }

    /// <summary>Whether it's QuasiSpace's (the sheet in its colour map).</summary>
    public bool Quasi { get; private set; }

    /// <summary>The far stars' colour: MAKE_RGB15 (0x14, 0x00, 0x00), in QuasiSpace (0x00, 0x0E, 0x00).</summary>
    public Rgb PointColor => Quasi ? Rgb.From15(0x00, 0x0E, 0x00) : Rgb.From15(0x14, 0x00, 0x00);

    /// <summary>
    /// The world's frame <paramref name="frame"/>, which left the ship at
    /// (<paramref name="logX"/>, <paramref name="logY"/>). A frame already
    /// shown changes nothing; several at once (snapshots missed) are played
    /// in turn, the ship moving evenly between its places.
    /// </summary>
    /// <param name="standing">The world is paused: its frames are counted but not played. A background made during the pause still plays one frame, so that there is something to draw.</param>
    public void Show(long frame, int logX, int logY, bool quasi, bool standing = false)
    {
        long behind = frame - _frame;
        bool play = !standing;
        if (!_made || quasi != Quasi || behind < 0 || behind > MostBehind && !standing)
        {
            Make(quasi);
            (_logX, _logY) = (logX, logY);
            behind = 1;
            play = true;
        }
        _frame = frame;
        if (play)
        {
            int fromX = _logX, fromY = _logY;
            for (int i = 1; i <= behind; ++i)
                Step(fromX + (int)((long)(logX - fromX) * i / behind), fromY + (int)((long)(logY - fromY) * i / behind));
        }
        (_logX, _logY) = (logX, logY);
    }

    // InitGalaxy. The stars' first frames of the sheet are drawn in the first step (MoveGalaxy's VIEW_CHANGE), after its
    // SeedUniverse's numbers.
    private void Make(bool quasi)
    {
        Quasi = quasi;
        var stars = _galaxy();
        for (int i = 0; i < Count; ++i)
            (_x[i], _y[i]) = stars[i];
        _ambients.Clear();
        _made = false;
    }

    // A frame of UQM's: SeedUniverse with the ship where the last frame left it, then the view follows it to (logX, logY).
    private void Step(int logX, int logY)
    {
        for (int i = _ambients.Count - 1; i >= 0; --i)
        {
            var a = _ambients[i];
            if (a.Age + 1 == a.Life)
                _ambients.RemoveAt(i);
            else
                _ambients[i] = a with { Age = a.Age + 1 };
        }
        if (((ushort)_next() & 7) == 0)
            AddAmbientElement();
        bool first = !_made;
        if (first)
            for (int i = 0; i < Big + Med; ++i)
                _phase[i] = (int)(_next() & (StarFrames - 1));
        _made = true;
        MoveStars(logX - _logX, logY - _logY, first);
        for (int i = 0; i < Big + Med; ++i)
            _phase[i] = (_phase[i] + 1) % StarFrames;
        (_logX, _logY) = (logX, logY);
    }

    private void AddAmbientElement()
    {
        uint rand = _next();
        int dx = (byte)rand % Units.SpaceWidth - (Units.SpaceWidth >> 1);
        int dy = (byte)(rand >> 8) % Units.SpaceHeight - (Units.SpaceHeight >> 1);
        bool common = (rand >> 16 & 7) != 0;
        _ambients.Insert(0, new Ambient(_logX + ((long)dx << Units.OneShift), _logY + ((long)dy << Units.OneShift),
            common ? 0 : 14, common ? 14 : 12, 0));
    }

    // MoveGalaxy: every star moved against the ship's way, eight times as far, and wrapped round its plane, each
    // plane twice the size of the one before and drawn at half its scale. UQM places a plane's stars on the screen
    // again only if its first star has moved there, and then looks at the next plane (CmpMovePoints): the far plane
    // moves half a pixel at a time, so which of its stars are a pixel behind follows from that.
    private void MoveStars(int movedX, int movedY, bool all)
    {
        for (int plane = 0; plane < 3; ++plane)
            for (int i = First(plane); i < First(plane + 1); ++i)
            {
                _x[i] -= movedX << 3;
                _y[i] = Mod(_y[i] - (movedY << 3), Units.LogSpaceHeight << plane);
            }
        for (int plane = 0; plane < 3; ++plane)
        {
            int p = First(plane);
            // x is wrapped only after this look at it, y before (WrapStarBlock).
            if (!all && _px[p] == Display(_x[p], Units.LogSpaceWidth, plane) && _py[p] == Display(_y[p], Units.LogSpaceHeight, plane))
                return;
            for (int i = p; i < First(plane + 1); ++i)
            {
                _x[i] = Mod(_x[i], Units.LogSpaceWidth << plane);
                _px[i] = Display(_x[i], Units.LogSpaceWidth, plane);
                _py[i] = Display(_y[i], Units.LogSpaceHeight, plane);
            }
        }
    }

    // A plane's first star (3: the end).
    private static int First(int plane) => plane switch { 0 => 0, 1 => Big, 2 => Big + Med, _ => Count };

    private static int Mod(int v, int m) => (v % m + m) % m;

    // A star's place on the screen, on one axis (C division, towards zero).
    private static int Display(int at, int size, int plane)
    {
        int corner = ((size >> 1) - (size >> (Units.MaxReduction + 1 - MaxVisReduction))) << plane;
        return ((at - corner) << HyperScreen.ZoomShift) / (HyperScreen.MaxZoomOut << Units.OneShift << plane);
    }

    /// <summary>The stars, in the order UQM draws them: the far ones first.</summary>
    public IEnumerable<HyperBackgroundStar> Stars
    {
        get
        {
            for (int i = _made ? Count - 1 : -1; i >= 0; --i)
                yield return new HyperBackgroundStar(_px[i], _py[i],
                    i >= Big + Med ? -1 : (i < Big ? BigFrames : MedFrames) + _phase[i]);
        }
    }

    /// <summary>The ambient elements, in the order UQM draws them.</summary>
    public IEnumerable<HyperAmbient> Ambients
    {
        get
        {
            foreach (var a in _ambients)
            {
                var (x, y) = HyperScreen.Sprite(a.X, a.Y, _logX, _logY);
                yield return new HyperAmbient(x, y, a.First + a.Age, a.Age == 0);
            }
        }
    }
}
