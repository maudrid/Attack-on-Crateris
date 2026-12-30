// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Combat;
using Crateris.Core.Uqm;
using Crateris.Core.World;

namespace Crateris.Core.Content;

/// <summary>
/// An escort's size: three quarters of the flagship, whose pictures it
/// flies with, in battle, hyperspace and star systems alike (the owner,
/// 2026-12-30; UQM has no such ship). Its shape for contact shrinks with
/// it, and so do the places its guns fire from. The shape is the one each
/// view draws: a battle's in whole pixels (<see cref="Of(IntersectFrame)"/>),
/// a star system's and hyperspace's at the exact size
/// (<see cref="InFlight(IntersectFrame)"/>). The screens draw the
/// flagship's pictures smaller rather than pictures made smaller, so
/// nothing of them is lost where the screen has the room.
/// </summary>
public static class EscortSize
{
    /// <summary>The size, as a fraction of the flagship's.</summary>
    public const int Numerator = 3, Denominator = 4;

    /// <summary>What an escort's battle sheets' names start with, before the flagship's sheet's own.</summary>
    public const string Prefix = "escort:";

    /// <summary>How large a ship's picture is drawn: 1 for the flagship.</summary>
    public static float Drawn(ShipKind kind) => kind == ShipKind.Escort ? (float)Numerator / Denominator : 1;

    /// <summary>A sheet's name at an escort's size.</summary>
    public static string Sheet(string sheet) => Prefix + sheet;

    /// <summary>A RACE_DESC's three sizes at an escort's size.</summary>
    public static IReadOnlyList<string?> Sheets(IReadOnlyList<string?> sheets) =>
        sheets.Select(s => s is null ? null : Sheet(s)).ToArray();

    /// <summary>Whether a sheet is one at an escort's size, and the flagship's sheet it's made from (else the sheet itself).</summary>
    public static bool Is(string sheet, out string whole)
    {
        bool small = sheet.StartsWith(Prefix, StringComparison.Ordinal);
        whole = small ? sheet[Prefix.Length..] : sheet;
        return small;
    }

    /// <summary>A distance of the flagship's (its guns' places) at an escort's size.</summary>
    public static int Of(int length) => length * Numerator / Denominator;

    /// <summary>
    /// A frame's size and hot spot at an escort's size, as a battle draws
    /// it at its closest zoom (TFB_DrawCanvas_Rescale_Nearest's: rounded
    /// down, a pixel at least).
    /// </summary>
    public static FrameRect Of(FrameRect r) => new(Side(r.Width), Side(r.Height), Of(r.HotSpotX), Of(r.HotSpotY));

    /// <summary>A frame's shape at an escort's size: the pixels a battle draws of it at its closest zoom, so what's seen is what's hit.</summary>
    public static IntersectFrame Of(IntersectFrame f)
    {
        var r = Of(new FrameRect(f.Width, f.Height, f.HotSpotX, f.HotSpotY));
        byte[]? mask = null;
        if (f.Mask is { } whole)
        {
            int[] columns = From(f.Width, r.Width), rows = From(f.Height, r.Height);
            mask = new byte[r.Width * r.Height];
            for (int y = 0; y < r.Height; ++y)
                for (int x = 0; x < r.Width; ++x)
                    mask[y * r.Width + x] = whole[rows[y] * f.Width + columns[x]];
        }
        return new IntersectFrame(r.Width, r.Height, r.HotSpotX, r.HotSpotY, mask);
    }

    /// <summary>
    /// A frame's shape at an escort's size as star systems and hyperspace
    /// draw it, shrunk about its hot spot to the exact size, not to whole
    /// pixels: a pixel is solid if the picture is at the pixel's middle.
    /// </summary>
    public static IntersectFrame InFlight(IntersectFrame f)
    {
        // To the nearest pixel each side of the hot spot; one whose middle is on the edge counts on the first side only.
        static (int Length, int Hot) Around(int length, int hot)
        {
            int before = FloorDiv(2 * hot * Numerator + Denominator, 2 * Denominator);
            int after = -FloorDiv(-2 * (length - hot) * Numerator + Denominator, 2 * Denominator);
            return (Math.Max(before + after, Math.Min(length, 1)), before);
        }
        static int From(int at, int hot, int wholeHot, int wholeLength) =>
            Math.Clamp(FloorDiv((2 * (at - hot) + 1) * Denominator, 2 * Numerator) + wholeHot, 0, wholeLength - 1);

        var (w, hx) = Around(f.Width, f.HotSpotX);
        var (h, hy) = Around(f.Height, f.HotSpotY);
        byte[]? mask = null;
        if (f.Mask is { } whole)
        {
            mask = new byte[w * h];
            for (int y = 0; y < h; ++y)
                for (int x = 0; x < w; ++x)
                    mask[y * w + x] = whole[From(y, hy, f.HotSpotY, f.Height) * f.Width + From(x, hx, f.HotSpotX, f.Width)];
        }
        return new IntersectFrame(w, h, hx, hy, mask);
    }

    /// <summary>Every frame of a sheet as <see cref="InFlight(IntersectFrame)"/> has it.</summary>
    public static IReadOnlyList<IntersectFrame> InFlight(IReadOnlyList<IntersectFrame> frames) => frames.Select(InFlight).ToArray();

    private static int FloorDiv(int a, int b) => (a - ((a % b) + b) % b) / b;

    /// <summary>Every frame of a sheet at an escort's size, as a battle draws it.</summary>
    public static IReadOnlyList<IntersectFrame> Of(IReadOnlyList<IntersectFrame> frames) => frames.Select(Of).ToArray();

    private static int Side(int length) => Math.Max(Of(length), Math.Min(length, 1));

    // The flagship's pixel each of an escort's is taken from, along a side: TFB_DrawCanvas_Rescale_Nearest's steps,
    // from a quarter-and-a-bit in (the drawing's: ScreenRaster.Paint).
    private static int[] From(int whole, int small)
    {
        var from = new int[small];
        int step = small > 1 ? ((whole - 1) << 16) / (small - 1) : 0;
        for (int i = 0, at = 0, part = 0x6000; i < small; ++i)
        {
            at += part >> 16;
            part = (part & 0xffff) + step;
            from[i] = at;
        }
        return from;
    }
}
