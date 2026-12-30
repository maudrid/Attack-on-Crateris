// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Net.Sockets;
using Crateris.Core.Net;

namespace Crateris.Core.Session;

/// <summary>What came of asking the router to forward the game's port (UPnP).</summary>
public enum UpnpState
{
    /// <summary>Not asked (--no-upnp).</summary>
    Off,
    /// <summary>Asked; no answer yet.</summary>
    Asking,
    /// <summary>The router forwards the port (its address on the internet, if it said).</summary>
    Opened,
    /// <summary>No UPnP router answered.</summary>
    NoRouter,
    /// <summary>The router wouldn't forward the port.</summary>
    Refused,
    /// <summary>Asking failed.</summary>
    Failed,
}

/// <summary>
/// The host screen (stage 6a item 6): shown whenever the player hosts a
/// game from the main menu (New Game's Host, Load Game, Super Melee), over black before the game shows: the
/// code friends join by, as the lobby service gives it (docs/plans/online-lobby.md),
/// the addresses friends on the same network join with, and the one the
/// router said as it opened the port (UPnP); what's still being asked comes
/// while it's up. Select or Cancel closes it (Play) and the game goes on.
/// The port's own: UQM has no such screen (its netplay dialog's "Wait for
/// incoming connection" shows nothing of the kind). A melee's
/// is the same: friends join it as a game (stage 6d item 8).
/// </summary>
public sealed class HostScreen
{
    /// <summary>The most addresses listed.</summary>
    public const int MostAddresses = 3;

    /// <summary>The screen's title, its lines' words, and its button.</summary>
    public const string Title = "Hosting your game", CodeLabel = "Code", NearLabel = "On your network", FarLabel = "On the internet", PlayLabel = "Play";

    private readonly LobbyUse _lobby;
    private (LobbyState State, string? Code, string? Problem, bool MayNotWork) _code = (LobbyState.Starting, null, null, false);

    /// <param name="port">The port the game listens on.</param>
    /// <param name="serverProblem">Why the game couldn't listen (it plays solo), or null.</param>
    /// <param name="localAddresses">This computer's addresses (all of them: those worth sharing are kept, <see cref="Shareable"/>).</param>
    /// <param name="upnp">Whether the router is being asked (not --no-upnp).</param>
    /// <param name="lobby">The lobby service the game gets its code from, if any (none given: the game's own).</param>
    public HostScreen(int port, string? serverProblem, IEnumerable<string> localAddresses, bool upnp, LobbyUse? lobby = null)
    {
        Port = port;
        ServerProblem = serverProblem;
        Addresses = Shareable(localAddresses);
        Upnp = serverProblem is null && upnp ? UpnpState.Asking : UpnpState.Off;
        _lobby = lobby ?? new LobbyUse();
    }

    public int Port { get; }

    /// <summary>Why the game couldn't listen on its port (it plays solo), or null.</summary>
    public string? ServerProblem { get; }

    /// <summary>The addresses friends on this computer's networks join with (without the port).</summary>
    public IReadOnlyList<string> Addresses { get; }

    public UpnpState Upnp { get; private set; }

    /// <summary>The router's address on the internet, as it said once it forwarded the port (empty if it didn't say).</summary>
    public string? ExternalAddress { get; private set; }

    /// <summary>The router's answer (only while asking: a late answer of another game's isn't this one's).</summary>
    public void UpnpAnswered(UpnpState state, string? external = null)
    {
        if (Upnp != UpnpState.Asking || state is UpnpState.Off or UpnpState.Asking)
            return;
        Upnp = state;
        ExternalAddress = state == UpnpState.Opened ? external ?? "" : null;
    }

    /// <summary>
    /// The addresses worth sharing: IPv4 ones first (a home network's,
    /// 192.168/16 and 10/8, before the rest, and 172.16/12's, where
    /// container bridges usually are, last of them), then IPv6 ones (shown
    /// in brackets, as --join and the join screen take them with a port);
    /// not the loopback, link-local, unspecified or multicast ones; each
    /// once, at most <see cref="MostAddresses"/>.
    /// </summary>
    public static IReadOnlyList<string> Shareable(IEnumerable<string> addresses)
    {
        var kept = new List<IPAddress>();
        foreach (var text in addresses)
        {
            if (!IPAddress.TryParse(text, out var ip) || IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any))
                continue;
            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                byte[] b = ip.GetAddressBytes();
                if ((b[0] == 169 && b[1] == 254) || b[0] >= 224)
                    continue;   // link-local, multicast and above
            }
            else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                if (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast || ip.IsIPv4MappedToIPv6)
                    continue;
                ip.ScopeId = 0;
            }
            else
                continue;
            if (!kept.Contains(ip))
                kept.Add(ip);
        }
        return kept.OrderBy(Rank).Take(MostAddresses).Select(ip => ip.ToString()).ToList();
    }

    // Home networks' addresses first (192.168/16, then 10/8), then other IPv4 ones, then 172.16/12's (where container
    // bridges usually are), then IPv6 ones; each kind in the order given.
    private static int Rank(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork)
            return 4;
        byte[] b = ip.GetAddressBytes();
        return b[0] == 192 && b[1] == 168 ? 0 : b[0] == 10 ? 1 : b[0] == 172 && b[1] is >= 16 and < 32 ? 3 : 2;
    }

    /// <summary>Where the game's code stands (<see cref="LobbyHost"/>'s): whether the screen changed.</summary>
    public bool CodeIs(LobbyState state, string? code, string? problem, bool mayNotWork)
    {
        var now = (state, code, problem, mayNotWork);
        if (now == _code)
            return false;
        _code = now;
        return true;
    }

    // Whether friends can be given a code, now or in a moment.
    private bool MayHaveCode => _lobby.Service is { IsThisComputer: false } && _code.State != LobbyState.None;

    /// <summary>The Code line: the code, with its service unless that's the game's own, or why there's none in a few words.</summary>
    public string CodeText => _lobby switch
    {
        { Off: LobbyUse.OffForRun } => "off (--no-lobby)",
        { Off: not null } => "off (Setup, Network)",
        { Service: not { } } => "no lobby service set",
        { Service.IsThisComputer: true } => "none",
        _ => _code switch
        {
            { State: LobbyState.None } => "none",
            { Code: { } code } => new JoinCode(code, _lobby.Service).ToString(),
            _ => "asking for one...",
        },
    };

    // The router's address, if it's one that others on the internet can reach (or it didn't say).
    private static bool Reached(string? external) =>
        string.IsNullOrEmpty(external) || !IPAddress.TryParse(external, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork || NetPlaces.IsPublic(ip);

    private string FarText => Upnp switch
    {
        UpnpState.Off => "UPnP is off",
        UpnpState.Asking => "asking the router...",
        UpnpState.Opened when string.IsNullOrEmpty(ExternalAddress) => $"port {Port} open",
        UpnpState.Opened when Reached(ExternalAddress) => $"{Protocol.AddressText(ExternalAddress)}:{Port}",
        UpnpState.Opened => "not by address",
        UpnpState.NoRouter => "no UPnP router found",
        UpnpState.Refused => "the router refused",
        _ => "couldn't ask the router",
    };

    /// <summary>What the router said, in words (the status line's).</summary>
    public static string UpnpText(int port, UpnpState state, string? external) => state switch
    {
        UpnpState.Off => "UPnP is off: forward the port by hand if friends on the internet can't connect.",
        UpnpState.Asking => "Asking the router to open the port...",
        UpnpState.Opened when string.IsNullOrEmpty(external) => $"Port {port} opened on the router.",
        UpnpState.Opened when !Reached(external) => SharedAddress(port, external),
        UpnpState.Opened => $"Port {port} opened on the router. Friends join with {Protocol.AddressText(external)}:{port}",
        UpnpState.NoRouter => "No UPnP router found; forward the port by hand if friends can't connect.",
        UpnpState.Refused => "The router refused to open the port; forward it by hand.",
        _ => "Couldn't ask the router to open the port; forward it by hand.",
    };

    private static string SharedAddress(int port, string? external) =>
        $"The router opened port {port}, but its own address ({external}) isn't one on the internet: another router or your provider is before it.";

    /// <summary>The lines: a label, and what's said there (an address each).</summary>
    public IReadOnlyList<(string Label, IReadOnlyList<string> Values)> Rows() => ServerProblem is not null
        ? Array.Empty<(string, IReadOnlyList<string>)>()
        : new (string, IReadOnlyList<string>)[]
        {
            (CodeLabel, new[] { CodeText }),
            (NearLabel, Addresses.Count == 0 ? new[] { "no address found" } : Addresses.Select(a => $"{Protocol.AddressText(a)}:{Port}").ToArray()),
            (FarLabel, new[] { FarText }),
        };

    /// <summary>What's to be known besides, a paragraph each, under the button.</summary>
    public IReadOnlyList<string> Notes()
    {
        if (ServerProblem is not null)
            return new[] { $"Could not open port {Port} ({ServerProblem}). Playing solo: friends can't join." };
        var notes = new List<string>();
        if (_lobby.Service is { IsThisComputer: true })
            notes.Add("Friends can't reach a lobby service at localhost: in Setup, put this computer's address on your network in its place.");
        else if (_lobby.Service is not null)
        {
            if (_code is { State: LobbyState.None, Problem: { } problem })
                notes.Add(problem);
            else if (_code.State == LobbyState.Lost)
                notes.Add("The connection to the lobby service broke. No one can join by the code till it's back.");
            else if (_code.MayNotWork)
                notes.Add("The connection broke for a while: the code may no longer work. If a friend can't join by it, host again.");
        }
        if (Upnp == UpnpState.Opened && !Reached(ExternalAddress))
            notes.Add($"{SharedAddress(Port, ExternalAddress)} Friends there need {(MayHaveCode ? "the code, or " : "")}Tailscale or ZeroTier.");
        else if (Upnp is not (UpnpState.Asking or UpnpState.Opened))
            notes.Add($"{(MayHaveCode ? "If friends can't join by the code" : "For friends on the internet")}, forward UDP port {Port} on your router by hand.");
        return notes;
    }

    /// <summary>The screen in words, a line each (the log's, the report's).</summary>
    public IReadOnlyList<string> Lines() =>
        Rows().Select(r => $"{r.Label}: {string.Join(", ", r.Values)}").Prepend(Title).Append(PlayLabel).Concat(Notes()).ToList();

    /// <summary>The screen as one message, its lines apart.</summary>
    public string Text() => string.Join("\n", Lines());
}
