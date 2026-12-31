// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;
using System.Text;
using System.Net;
using System.Text.Json;
using Crateris.Core.Session;

namespace Crateris.Core.Net;

/// <summary>
/// What a listed game says of itself (server/lobby/README.md, "What's
/// said"): its host's name, the year in a story game (0 in Super Melee),
/// how many play and how many may, whether it has a password, and the
/// version of what the games say to each other.
/// </summary>
public sealed record LobbyGame(string Name, GameMode Mode, int Year, int Players, int Seats, bool Password, int Protocol)
{
    /// <summary>The longest name the list has, in characters.</summary>
    public const int MostName = 32;

    /// <summary>A name as the list has it: <see cref="ChatMessage.NameOf"/>'s, shorter, and nothing in it that isn't seen.</summary>
    public static string NameOf(string? name)
    {
        string seen = string.Concat((name ?? "").EnumerateRunes().Where(r => Rune.GetUnicodeCategory(r) != UnicodeCategory.Format).Select(r => r.ToString()));
        return ChatMessage.Clean(seen, MostName) ?? "?";
    }

    /// <summary>As the service takes it.</summary>
    internal object Said()
    {
        var said = new Dictionary<string, object>
        {
            ["name"] = NameOf(Name), ["kind"] = Mode == GameMode.Melee ? "melee" : "story", ["players"] = Players, ["seats"] = Seats,
            ["password"] = Password, ["protocol"] = Protocol,
        };
        if (Mode == GameMode.Story)
            said["year"] = Year;
        return said;
    }

    internal static LobbyGame? Read(JsonElement said)
    {
        if (said.ValueKind != JsonValueKind.Object || LobbySaid.Text(said, "name") is not { } name || LobbySaid.Text(said, "kind") is not ("story" or "melee")
            || !said.TryGetProperty("password", out var password) || password.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return null;
        int Count(string what, int most) => (int)Math.Clamp(LobbySaid.Number(said, what), 0, most);
        return new LobbyGame(NameOf(name), LobbySaid.Text(said, "kind") == "melee" ? GameMode.Melee : GameMode.Story, Count("year", 9999), Count("players", 99),
            Count("seats", 99), password.GetBoolean(), Count("protocol", 999999));
    }
}

/// <summary>A game in the list: the id it's joined by for as long as it's there, and roughly where its host is, if the service knows: the continent's two letters, and the round trip to there in ms, an estimate.</summary>
public sealed record OpenGame(string Id, LobbyGame Game, string? Continent = null, int? Ping = null)
{
    /// <summary>Whether this version of the game may join it, and it has room.</summary>
    public bool Joinable => Game.Protocol == Protocol.Version && !Full;

    public bool Full => Game.Players >= Game.Seats;
}

/// <summary>The list of a lobby service's open games (<c>GET /list</c>).</summary>
public static class LobbyList
{
    /// <summary>The most games taken of it.</summary>
    public const int MostGames = 100;

    /// <summary>The games listed now, in the service's order: the nearest first. Throws <see cref="LobbyException"/> if they can't be had.</summary>
    public static async Task<IReadOnlyList<OpenGame>> Ask(LobbyAddress service, CancellationToken cancel, IPAddress? from = null) =>
        Read(await LobbyLine.List(service, cancel, from).ConfigureAwait(false)) ?? throw LobbyException.NoAnswer();

    /// <summary>The list as the service says it, what isn't a game in it left out; null for what isn't a list.</summary>
    internal static IReadOnlyList<OpenGame>? Read(JsonElement said)
    {
        if (!said.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array)
            return null;
        var open = new List<OpenGame>();
        foreach (var one in games.EnumerateArray().Take(MostGames))
            if (LobbyGame.Read(one) is { } game && LobbySaid.Text(one, "id") is { Length: > 0 and <= 64 } id && open.All(o => o.Id != id))
                open.Add(new OpenGame(id, game, LobbySaid.Text(one, "continent"), one.TryGetProperty("ping", out _) ? (int)Math.Clamp(LobbySaid.Number(one, "ping"), 0, 9990) : null));
        return open;
    }
}
