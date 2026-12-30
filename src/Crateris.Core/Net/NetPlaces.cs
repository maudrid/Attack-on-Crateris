// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Net.Sockets;

namespace Crateris.Core.Net;

/// <summary>Which internet addresses are whose, for the games that find each other through a lobby (docs/plans/online-lobby.md; IPv4 alone, as its places are).</summary>
public static class NetPlaces
{
    /// <summary>Whether an address is of a home network, or this computer's own (the service's isNear, server/lobby/src/messages.ts).</summary>
    public static bool IsNear(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        var b = address.GetAddressBytes();
        return b[0] is 10 or 127 || b[0] == 172 && b[1] is >= 16 and < 32 || b[0] == 192 && b[1] == 168 || b[0] == 169 && b[1] == 254;
    }

    /// <summary>Whether an IPv4 address is one computer's on the internet: not a home network's, everyone's at once, or one a provider shares among its own.</summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || IsNear(address))
            return false;
        var b = address.GetAddressBytes();
        return b[0] != 0 && b[0] < 224 && !(b[0] == 100 && b[1] is >= 64 and < 128);
    }

    /// <summary>An IPv4 address and port as they're written ("203.0.113.9:24642"), or null for anything else.</summary>
    public static IPEndPoint? Endpoint(string? text)
    {
        if (text is null || text.IndexOf(':') is not (> 0 and var colon) || !IPAddress.TryParse(text.AsSpan(0, colon), out var ip)
            || ip.AddressFamily != AddressFamily.InterNetwork || ip.ToString().Length != colon   // (not "1.2" for 1.0.0.2)
            || !ushort.TryParse(text.AsSpan(colon + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out ushort port) || port == 0)
            return null;
        return new IPEndPoint(ip, port);
    }

    /// <summary>A name's IPv4 addresses, or those of an address written out.</summary>
    internal static async Task<IPAddress[]> Resolve(string host, CancellationToken cancel) =>
        IPAddress.TryParse(host, out var ip)
            ? ip.AddressFamily == AddressFamily.InterNetwork ? new[] { ip } : Array.Empty<IPAddress>()
            : await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancel).ConfigureAwait(false);
}
