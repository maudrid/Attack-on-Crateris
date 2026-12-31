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

/// <summary>One of this computer's networks (a card, Wi-Fi, a VPN, a container's): the system's name for it, this computer's addresses there, and whether it's connected.</summary>
public sealed record NetworkCard(string Name, IReadOnlyList<string> Addresses, bool Up = true)
{
    /// <summary>The IPv4 address games can use there (the games meet over IPv4), or null: not the computer's own to itself, nor one it gave itself for want of another.</summary>
    public IPAddress? Address => Addresses.Select(a => IPAddress.TryParse(a, out var ip) ? ip : null).FirstOrDefault(ip =>
        ip is { AddressFamily: AddressFamily.InterNetwork } && ip.GetAddressBytes() is var b && b[0] is not (0 or 127) and < 224 && !(b[0] == 169 && b[1] == 254));

    /// <summary>Its name and address, for the log.</summary>
    public override string ToString() => $"{Name} ({Address?.ToString() ?? "no address"})";
}

/// <summary>
/// Which of this computer's networks the game uses (Setup's Network page,
/// or --network for one run): the one chosen, if it's there, or any.
/// </summary>
/// <param name="Chosen">The name of the one chosen, or null for any.</param>
/// <param name="All">Those there are now.</param>
/// <param name="ForRun">Chosen with --network, not in Setup.</param>
public sealed record NetworkUse(string? Chosen, IReadOnlyList<NetworkCard> All, bool ForRun = false)
{
    /// <summary>Those that can be chosen: connected, with an address games can use.</summary>
    public static IReadOnlyList<NetworkCard> Usable(IEnumerable<NetworkCard> all) => all.Where(c => c.Up && c.Address is not null).DistinctBy(c => c.Name).ToList();

    /// <summary>The one chosen, or null: none is, or it isn't there now (<see cref="Missing"/>).</summary>
    public NetworkCard? Card => Chosen is null ? null : Usable(All).FirstOrDefault(c => c.Name.Equals(Chosen, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether one is chosen that isn't there now, isn't connected or has no address: any is used then.</summary>
    public bool Missing => Chosen is not null && Card is null;

    /// <summary>The address the game's sockets are bound to, or null for any.</summary>
    public IPAddress? From => Card?.Address;

    /// <summary>This computer's addresses that friends are told: the chosen network's one, or all.</summary>
    public IReadOnlyList<string> Addresses => From is { } from ? new[] { from.ToString() } : All.SelectMany(c => c.Addresses).ToList();

    /// <summary>What's said when the one chosen isn't there.</summary>
    public string? MissingText => Missing ? $"The network {(ForRun ? "given with --network" : "chosen in Setup")}, {Chosen}, isn't there now: any is used." : null;

    /// <summary>What's said beside a failure the choice may be behind, or null if none is chosen.</summary>
    public string? Hint => Card is not { } card ? MissingText
        : $"Only the network {card.Name} is used, as {(ForRun ? "--network says" : "chosen in Setup: Automatic there may do better")}.";

    /// <summary>The same for this trouble with a lobby service; null for one it can't be behind.</summary>
    public string? HintAt(LobbyException e) =>
        e.Trouble is LobbyTrouble.NoAnswer or LobbyTrouble.NoAddress || e.Reason == LobbyJoin.Elsewhere ? Hint : null;

    /// <summary>What a trouble with a lobby service is, in the player's words.</summary>
    public string Said(LobbyException e) => HintAt(e) is { } hint ? $"{e.Message} {hint}" : e.Message;
}
