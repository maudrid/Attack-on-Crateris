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
/// it, about the hot spot, and so do the places its guns fire from. The
/// screens draw the flagship's pictures smaller rather than pictures made
/// smaller, so nothing of them is lost where the screen has the room.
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

    /// <summary>A frame's size and hot spot at an escort's size.</summary>
    public static FrameRect Of(FrameRect r)
    {
        var (w, hx) = Side(r.Width, r.HotSpotX);
        var (h, hy) = Side(r.Height, r.HotSpotY);
        return new FrameRect(w, h, hx, hy);
    }

    /// <summary>A frame's shape at an escort's size: each pixel solid if the flagship's is where its middle falls.</summary>
    public static IntersectFrame Of(IntersectFrame f)
    {
        var r = Of(new FrameRect(f.Width, f.Height, f.HotSpotX, f.HotSpotY));
        byte[]? mask = null;
        if (f.Mask is { } whole)
        {
            mask = new byte[r.Width * r.Height];
            for (int y = 0; y < r.Height; ++y)
                for (int x = 0; x < r.Width; ++x)
                    mask[y * r.Width + x] = whole[From(y, r.HotSpotY, f.HotSpotY, f.Height) * f.Width + From(x, r.HotSpotX, f.HotSpotX, f.Width)];
        }
        return new IntersectFrame(r.Width, r.Height, r.HotSpotX, r.HotSpotY, mask);
    }

    /// <summary>Every frame of a sheet at an escort's size.</summary>
    public static IReadOnlyList<IntersectFrame> Of(IReadOnlyList<IntersectFrame> frames) => frames.Select(Of).ToArray();

    // A side's length and hot spot: the pixels whose middles the side covers once shrunk about the hot spot, one at least.
    private static (int Length, int HotSpot) Side(int length, int hot)
    {
        // To the nearest pixel; one whose middle is on the edge counts on the first side only.
        int before = FloorDiv(2 * hot * Numerator + Denominator, 2 * Denominator);
        int after = -FloorDiv(-2 * (length - hot) * Numerator + Denominator, 2 * Denominator);
        return (Math.Max(before + after, Math.Min(length, 1)), before);
    }

    // The flagship's pixel an escort's pixel's middle falls on.
    private static int From(int at, int hot, int wholeHot, int wholeLength) =>
        Math.Clamp(FloorDiv((2 * (at - hot) + 1) * Denominator, 2 * Numerator) + wholeHot, 0, wholeLength - 1);

    private static int FloorDiv(int a, int b) => (a - ((a % b) + b) % b) / b;
}
