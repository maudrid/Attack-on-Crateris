// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;

namespace Crateris.Core.Net;

/// <summary>
/// A lobby service's address (docs/plans/online-lobby.md, "The service's
/// address"), in the one form the settings, the codes and what's hashed or
/// signed have it: the name in small letters, a path as typed, no
/// <c>https://</c> (a plain <c>http://</c> stays), no port that goes without
/// saying, no <c>/</c> at the end. Two names of one service are two services.
/// </summary>
public sealed record LobbyAddress
{
    /// <summary>The longest address taken, in characters.</summary>
    public const int MostChars = 200;

    private LobbyAddress(bool plain, string name, int? port, string path) => (Plain, Name, Port, Path) = (plain, name, port, path);

    /// <summary>Whether it's reached without encryption, which only one close by may be (<see cref="NetPlaces.IsNear"/>, as it's connected to).</summary>
    public bool Plain { get; }

    /// <summary>The computer's name or IPv4 address.</summary>
    public string Name { get; }

    /// <summary>The port, or null for the usual one.</summary>
    public int? Port { get; }

    /// <summary>The path before the service's own, with its first <c>/</c>, or empty.</summary>
    public string Path { get; }

    /// <summary>Its one form.</summary>
    public override string ToString() => $"{(Plain ? "http://" : "")}{Name}{(Port is { } p ? $":{p}" : "")}{Path}";

    /// <summary>What's typed for one, or null if it can't be one (an IPv6 address neither: the games meet over IPv4).</summary>
    public static LobbyAddress? TryParse(string? typed)
    {
        string text = typed?.Trim() ?? "";
        bool plain = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        if (plain)
            text = text[7..];
        else if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            text = text[8..];
        if (text.Length is 0 or > MostChars || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || "@?#\\\"<>^`{|}[]".Contains(c)))
            return null;
        int slash = text.IndexOf('/');
        string where = slash < 0 ? text : text[..slash], path = slash < 0 ? "" : text[slash..].TrimEnd('/');
        if (path.Contains("//") || path.Any(c => c > 126))
            return null;
        int? port = null;
        if (where.IndexOf(':') is >= 0 and var colon)
        {
            if (!ushort.TryParse(where[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out ushort given) || given == 0)
                return null;
            port = given == (plain ? 80 : 443) ? null : given;
            where = where[..colon];
        }
        if (where.Length == 0 || !Uri.TryCreate($"http://{where}/", UriKind.Absolute, out var uri)
            || uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4))
            return null;
        return new LobbyAddress(plain, uri.IdnHost.ToLowerInvariant(), port, path);
    }

    /// <summary>Whether only this computer can reach it.</summary>
    public bool IsThisComputer => Name == "localhost" || Name.EndsWith(".localhost", StringComparison.Ordinal) || Name.StartsWith("127.", StringComparison.Ordinal);

    /// <summary>The service's own page, which says what it is.</summary>
    internal Uri Greeting => new($"{(Plain ? "http" : "https")}://{Where}/");

    /// <summary>One of its WebSockets ("host", "join").</summary>
    internal Uri Socket(string which) => new($"{(Plain ? "ws" : "wss")}://{Where}/{which}");

    private string Where => $"{Name}{(Port is { } p ? $":{p}" : "")}{Path}";
}

/// <summary>
/// A code as a friend types it, with the service it's of if that's written
/// after it (<c>K7M 2QX@lobby.example.org</c>); without one, it's the game's
/// own service's.
/// </summary>
public sealed record JoinCode(string Code, LobbyAddress? Service)
{
    /// <summary>A code's characters: no vowels, and none taken for another (the service's codes.ts).</summary>
    public const string Letters = "23456789BCDFGHJKMNPQRSTVWXYZ";

    /// <summary>A code's length.</summary>
    public const int Length = 6;

    /// <summary>What's typed ("k7m-2qx", with a service after an @ or not), or null if it can't be a code.</summary>
    public static JoinCode? TryParse(string? typed)
    {
        string text = typed ?? "";
        LobbyAddress? service = null;
        if (text.IndexOf('@') is >= 0 and var at)
        {
            if ((service = LobbyAddress.TryParse(text[(at + 1)..])) is null)
                return null;
            text = text[..at];
        }
        var code = string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();
        return code.Length == Length && code.All(c => Letters.Contains(c)) ? new JoinCode(code, service) : null;
    }

    /// <summary>A code as it's shown, in two halves.</summary>
    public static string Show(string code) => code.Length == Length ? $"{code[..3]} {code[3..]}" : code;

    /// <summary>As a friend may type it.</summary>
    public override string ToString() => Show(Code) + (Service is { } s ? $"@{s}" : "");
}
