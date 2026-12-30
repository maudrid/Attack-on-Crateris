// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crateris.Core.Net;
using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>
/// A player kept out of the games this computer hosts (docs/plans/online-lobby.md,
/// "Kick and ban"): by their player id and the key they prove it with
/// (<see cref="Net.PlayerKey"/>), for good or until
/// <paramref name="Until"/>, and by the internet address they were last at
/// (<see cref="BanAddress"/>), for a week at most, as addresses pass to other people.
/// </summary>
public sealed record Ban(string Id, string Name, DateTimeOffset? Until, string? Address = null, DateTimeOffset? AddressUntil = null, string? Key = null);

/// <summary>An internet address as a ban holds it, whatever its port.</summary>
public static class BanAddress
{
    /// <summary>
    /// The address in the form compared: an IPv4 one as it is (one in an
    /// IPv6 socket's form too); of an IPv6 one the network, its first 64
    /// bits, as a computer changes the rest itself. Null for what isn't one.
    /// </summary>
    public static string? Of(string? address)
    {
        if (!IPAddress.TryParse(address, out var ip))
            return null;
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
            return ip.ToString();
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return $"{new IPAddress(bytes)}/64";
    }

    /// <summary>
    /// The form of an address to ban, or null for one that's never banned:
    /// one on the host's own network (a private or link-local one, this
    /// computer's own), as those who play there would all be kept out.
    /// </summary>
    /// <param name="own">This computer's addresses.</param>
    public static string? Bannable(string? address, IEnumerable<string> own)
    {
        if (Of(address) is not { } form || own.Any(o => Of(o) == form))
            return null;
        var ip = IPAddress.Parse(address!);
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal)
            return null;
        if (ip.AddressFamily != AddressFamily.InterNetwork)
            return form;
        var b = ip.GetAddressBytes();
        bool near = b[0] is 0 or 10 or 127 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
        return near ? null : form;
    }
}

/// <summary>
/// The players this computer's games keep out, a story game's and a
/// melee's alike, kept in a file beside the settings (or, without one, for
/// the run). The file is read again before each change, so another game of
/// this computer's doesn't lose its own. One that can't be read is said
/// (<see cref="Problem"/>) and kept beside, as <c>bans.json.STAMP.bad</c>, before it's written over.
/// </summary>
public sealed class Bans
{
    /// <summary>The file's name, in the settings' folder.</summary>
    public const string FileName = "bans.json";

    /// <summary>How long an address is kept out at most.</summary>
    public static readonly TimeSpan AddressTime = TimeSpan.FromDays(7);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private sealed record Kept(int Version, List<Ban> Bans);

    private readonly string? _path;
    private List<Ban> _bans = new();
    private bool _bad, _unsaved;

    /// <param name="path">The file, or null for bans of this run alone.</param>
    public Bans(string? path = null)
    {
        _path = path;
        Read();
    }

    /// <summary>The time, for how long bans last (tests set their own).</summary>
    public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    /// <summary>Why the file's bans aren't taken, or null (once it's been written afresh too).</summary>
    public string? Problem => _bad ? _problem : null;

    private string? _problem;

    /// <summary>The bans that hold now, oldest first.</summary>
    public IReadOnlyList<Ban> All => _bans.Where(b => Holds(b.Until)).ToList();

    private bool Holds(DateTimeOffset? until) => until is not { } end || Clock() < end;

    /// <summary>The ban that keeps this player out, by their id or key, or else by the address they come from; null if none does.</summary>
    /// <param name="address">Where they come from, or null not to look at it.</param>
    /// <param name="key">Their public key, or null.</param>
    public (Ban Ban, bool ByAddress)? Of(string id, string? address, string? key = null)
    {
        if (All.FirstOrDefault(b => b.Id == id || key is { Length: > 0 } && b.Key == key) is { } named)
            return (named, false);
        return Holding(BanAddress.Of(address)) is { } there ? (there, true) : null;
    }

    /// <summary>The ban that keeps an address out the longest, in the form a ban holds it (<see cref="BanAddress.Of"/>); null if none does.</summary>
    public Ban? Holding(string? form) =>
        form is null ? null : All.Where(b => b.Address == form && b.AddressUntil is not null && Holds(b.AddressUntil)).MaxBy(b => b.AddressUntil);

    /// <summary>
    /// Bans a player, for good or for <paramref name="time"/>, in place of any ban they had.
    /// </summary>
    /// <param name="address">The address to keep out too (<see cref="BanAddress.Bannable"/>), or null.</param>
    /// <param name="error">Why it couldn't be written (it then holds for the run), or null.</param>
    /// <param name="key">The public key they've proved to have, or null.</param>
    public Ban Add(string id, string name, TimeSpan? time, string? address, out string? error, string? key = null)
    {
        Read();
        var now = Clock();
        DateTimeOffset? until = time is { } t ? now + t : null;
        var ban = new Ban(id, name, until, address, address is null ? null : until is { } u && u < now + AddressTime ? u : now + AddressTime, key);
        _bans.RemoveAll(b => b.Id == id);
        _bans.Add(ban);
        Write(out error);
        return ban;
    }

    /// <summary>Lets a player back in: false if they weren't banned.</summary>
    public bool Remove(string id, out string? error)
    {
        Read();
        error = null;
        if (_bans.RemoveAll(b => b.Id == id) == 0)
            return false;
        Write(out error);
        return true;
    }

    // The file's bans; those held stay if some couldn't be written, or the file can't be read now.
    private void Read()
    {
        if (_path is null || _unsaved || _bad)
            return;
        try
        {
            if (!File.Exists(_path))
            {
                _bans = new();
                return;
            }
            var kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(_path), Options);
            if (kept is not { Version: 1, Bans: { } bans } || bans.Any(b => b is null || string.IsNullOrEmpty(b.Id) || b.Name is null))
                throw new JsonException("not a list of bans");
            _bans = bans;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _bad = true;
            _problem = $"The bans in {_path} couldn't be read ({e.Message}): no one in them is kept out.";
        }
    }

    private void Write(out string? error)
    {
        error = null;
        _bans.RemoveAll(b => !Holds(b.Until));
        if (_path is null)
            return;
        try
        {
            if (_bad && File.Exists(_path))
                File.Move(_path, $"{_path}.{DateTime.Now:yyyyMMdd-HHmmss}.bad");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error = e.Message;
        }
        if (error is null && SaveFiles.TryWrite(_path, JsonSerializer.Serialize(new Kept(1, _bans), Options), out error))
            _bad = false;
        _unsaved = error is not null;
    }

    // ------------------------------------------------------------ in words

    /// <summary>A time a ban ends, as whoever reads it has it on their own clock.</summary>
    public static string When(DateTimeOffset until)
    {
        var local = until.ToLocalTime();
        return local.ToString(local.Year == DateTimeOffset.Now.Year ? "d MMMM, HH:mm" : "d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>What a player the host has just put out is told.</summary>
    public static string PutOut(bool banned, DateTimeOffset? until) => !banned ? "The host removed you from the game."
        : until is { } end ? $"The host banned you from their games until {When(end)}." : "The host banned you from their games for good.";

    /// <summary>What a banned player is told as they try to join; <paramref name="byAddress"/>: only their address is.</summary>
    public static string Refusal(bool byAddress, DateTimeOffset? until) =>
        (byAddress ? "Your internet address is" : "You're") + " banned from this host's games"
        + (until is { } end ? $" until {When(end)}." : ".");

    /// <summary>The time a ban ends as it's sent (Unix seconds, 0 for one without an end), and back: null too for a time that isn't one.</summary>
    public static long Sent(DateTimeOffset? until) => until?.ToUnixTimeSeconds() ?? 0;

    /// <summary><see cref="Sent"/>'s, back.</summary>
    public static DateTimeOffset? Received(long until) =>
        until > 0 && until <= DateTimeOffset.MaxValue.AddDays(-2).ToUnixTimeSeconds() ? DateTimeOffset.FromUnixTimeSeconds(until) : null;
}
