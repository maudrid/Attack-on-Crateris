// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;

namespace Crateris.Core.Session;

/// <summary>
/// A setting of the game that its host may change from the chat while it's
/// played (<c>/set</c>, <see cref="ChatCommands"/>;
/// docs/plans/online-lobby.md, "Later commands").
/// </summary>
/// <param name="Name">Its name, in small letters.</param>
/// <param name="About">What it is, in a few words.</param>
/// <param name="Values">What it may be, as it's written: <c>on|off</c>, <c>1-4</c>.</param>
/// <param name="Now">What it is now (a password only as set or none).</param>
/// <param name="Offers">The values offered, and what's to be said of each.</param>
/// <param name="Problem">Why something typed isn't a value of it, or null; for a part of a <see cref="Group"/> typed without a number, what the part is. Never says a password again: what's answered is in the log.</param>
/// <param name="Set">Changes it: what to answer.</param>
/// <param name="Could">Whether something typed may be the start of a value that isn't offered (none given: never).</param>
public sealed record HostSetting(string Name, string About, string Values, Func<string> Now, IReadOnlyList<(string Text, string? About)> Offers,
    Func<string, string?> Problem, Func<string, IReadOnlyList<string>> Set, Func<string, bool>? Could = null)
{
    /// <summary>What it is, how it's written and its value now, in a line.</summary>
    public string Line => $"{Name} {Values}: {About}. Now: {Now()}.";

    /// <summary>Whether it's several under one name (<see cref="Group"/>).</summary>
    public bool HasParts { get; private init; }

    /// <summary>One that's on or off.</summary>
    public static HostSetting Switch(string name, string about, Func<bool> now, Func<bool, IReadOnlyList<string>> set) =>
        new(name, about, "on|off", () => now() ? "on" : "off", new[] { ("on", (string?)null), ("off", null) },
            typed => IsOn(typed) || typed.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : $"It's written /set {name} on, or /set {name} off.",
            typed => set(IsOn(typed)));

    private static bool IsOn(string typed) => typed.Equals("on", StringComparison.OrdinalIgnoreCase);

    /// <summary>A whole number.</summary>
    /// <param name="start">What a new game has.</param>
    public static HostSetting Number(string name, string about, int least, int most, int start, Func<string> now, Func<int, IReadOnlyList<string>> set)
    {
        int? Upto(string typed) => int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n <= most ? n : null;
        int? Read(string typed) => Upto(typed) is { } n && n >= least ? n : null;
        return new(name, about, $"{least}-{most}", now, new[] { (start.ToString(CultureInfo.InvariantCulture), (string?)$"as it starts; {least} to {most}") },
            typed => Read(typed) is null ? $"It's written /set {name} and a whole number from {least} to {most}." : null, typed => set(Read(typed)!.Value),
            typed => Upto(typed) is not null);   // (too few may be a number's first digits)
    }

    /// <summary>A number that may have up to two digits after its point.</summary>
    /// <param name="start">What a new game has.</param>
    public static HostSetting Decimal(string name, string about, double least, double most, double start, Func<string> now, Func<double, IReadOnlyList<string>> set)
    {
        static string Said(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);
        double? Upto(string typed)
        {
            int point = typed.IndexOf('.'), digits = point < 0 ? 0 : typed.Length - 1 - point;
            return point != 0 && digits <= 2 && double.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n) && n <= most ? n : null;
        }
        double? Read(string typed) => Upto(typed) is { } n && n >= least ? n : null;
        return new(name, about, $"{Said(least)}-{Said(most)}", now, new[] { (Said(start), (string?)$"as it starts; {Said(least)} to {Said(most)}") },
            typed => Read(typed) is null ? $"It's written /set {name} and a number from {Said(least)} to {Said(most)}, {Said(start)} say." : null, typed => set(Read(typed)!.Value),
            typed => Upto(typed) is not null);
    }

    /// <summary>
    /// Several under one name, each written after it: <c>/set kit crew 30</c>.
    /// A part's own <see cref="Name"/> is the whole of it, <c>kit crew</c>.
    /// Without a number, a part's line says what it is.
    /// </summary>
    public static HostSetting Group(string name, string about, IReadOnlyList<HostSetting> parts)
    {
        string Short(HostSetting part) => part.Name[(name.Length + 1)..];
        // The part that's typed, and what's typed after it (null: not even a space).
        (HostSetting? Part, string? After) Read(string typed)
        {
            int space = typed.IndexOf(' ');
            string first = space < 0 ? typed : typed[..space];
            return (parts.FirstOrDefault(p => Short(p).Equals(first, StringComparison.OrdinalIgnoreCase)), space < 0 ? null : typed[space..].TrimStart());
        }
        return new(name, about, "PART NUMBER", () => string.Join(", ", parts.Select(p => $"{Short(p)} {p.Now()}")),
            parts.Select(p => (Short(p), (string?)$"{p.Now()}: {p.About}"))
                .Concat(parts.SelectMany(p => p.Offers.Select(o => ($"{Short(p)} {o.Text}", o.About)))).ToList(),
            typed => Read(typed) is ({ } part, var rest) ? string.IsNullOrEmpty(rest) ? part.Line : part.Problem(rest)
                : $"It's written /set {name} PART NUMBER, the part one of {string.Join(", ", parts.Select(Short))}.",
            typed =>
            {
                var (part, rest) = Read(typed);   // (Problem has found nothing wrong)
                return part!.Set(rest!);
            },
            typed => Read(typed) is ({ } part, { } rest) && (rest.Length == 0 || part.Could?.Invoke(rest) == true)) { HasParts = true };
    }

    /// <summary>How many players may be in the game, the host with them: no more than a game is made for (docs/design.md).</summary>
    /// <param name="here">How many there are now.</param>
    internal static HostSetting Players(Func<int> now, Func<int> here, Action<int> set) =>
        Number("players", "how many may be in the game, you among them", 1, World.GameSettings.DefaultMaxPlayers, World.GameSettings.DefaultMaxPlayers,
            () => $"{now()}", most =>
            {
                set(most);
                return new[] { $"Up to {most} may be in the game now." + (here() > most ? " No one's put out, but no one else can join." : "") };
            });
}
