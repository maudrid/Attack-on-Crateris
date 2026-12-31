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
using Crateris.Core.Systems;
using Crateris.Core.World;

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

/// <summary>The host screen's lines to choose on, top to bottom.</summary>
public enum HostWidget { Password, Play }

/// <summary>What a key did on the host screen.</summary>
public enum HostPress
{
    None,
    /// <summary>The screen changed (the light, the text).</summary>
    Changed,
    /// <summary>The screen is left, what was chosen taken or (Esc during a game) not.</summary>
    Leave,
}

/// <summary>
/// The host screen (stage 6a item 6): shown whenever the player hosts a
/// game from the main menu (New Game's Host, Load Game, Super Melee), over black before the game shows: the
/// code friends join by, as the lobby service gives it (docs/plans/online-lobby.md),
/// the addresses friends on the same network join with, and the one the
/// router said as it opened the port (UPnP); what's still being asked comes
/// while it's up. Under them the game's password, typed as on the join screen,
/// none as it starts. It opens with the light on Play, which takes what was
/// chosen (<see cref="HostDoor"/>) and lets the game go on; no one joins
/// before that. The same screen opens again during the game
/// (<see cref="Reopen"/>), Esc then leaving everything as it was.
/// The port's own: UQM has no such screen (its netplay dialog's "Wait for
/// incoming connection" shows nothing of the kind). A melee's
/// is the same: friends join it as a game (stage 6d item 8).
/// </summary>
public sealed class HostScreen
{
    /// <summary>The most addresses listed.</summary>
    public const int MostAddresses = 3;

    /// <summary>The screen's title, its lines' words, and its button.</summary>
    public const string Title = "Hosting your game", CodeLabel = "Code", NearLabel = "On your network", FarLabel = "On the internet",
        PasswordLabel = "Password", PlayLabel = "Play", BackLabel = "Back to the game";

    /// <summary>What's said while the password is typed, and what stands for it where it isn't shown.</summary>
    public const string PasswordHint = "At least 8 characters. Don't use one you use elsewhere.", Stars = "********";

    private readonly LobbyUse _lobby;
    private readonly HostDoor _door;
    private readonly JoystickAlphabet? _joystick;
    private (LobbyState State, string? Code, string? Problem, bool MayNotWork) _code = (LobbyState.Starting, null, null, false);

    /// <param name="port">The port the game listens on.</param>
    /// <param name="serverProblem">Why the game couldn't listen (it plays solo), or null.</param>
    /// <param name="localAddresses">This computer's addresses (all of them: those worth sharing are kept, <see cref="Shareable"/>).</param>
    /// <param name="upnp">Whether the router is being asked (not --no-upnp).</param>
    /// <param name="lobby">The lobby service the game gets its code from, if any (none given: the game's own).</param>
    /// <param name="door">Who may come in, what's chosen here (none given: no one's).</param>
    /// <param name="again">The game is on already (one the command line hosted): the screen isn't up till it's opened (<see cref="Reopen"/>). Else no one may join till it's left.</param>
    /// <param name="joystick">The joystick alphabet for the password.</param>
    public HostScreen(int port, string? serverProblem, IEnumerable<string> localAddresses, bool upnp, LobbyUse? lobby = null,
        HostDoor? door = null, bool again = false, JoystickAlphabet? joystick = null)
    {
        Port = port;
        ServerProblem = serverProblem;
        Addresses = Shareable(localAddresses);
        Upnp = serverProblem is null && upnp ? UpnpState.Asking : UpnpState.Off;
        _lobby = lobby ?? new LobbyUse();
        (_door, _joystick, Again, Up) = (door ?? new HostDoor(), joystick, again, !again);
        _door.Open = again;
        Password = _door.Password?.Word ?? "";
    }

    public int Port { get; }

    /// <summary>Why the game couldn't listen on its port (it plays solo), or null.</summary>
    public string? ServerProblem { get; private set; }

    /// <summary>The port couldn't be opened after all (a lobby service had asked something from it first): the game is played alone.</summary>
    public void CantListen(string problem) => (ServerProblem, Upnp, Focus, Entry) = (problem, UpnpState.Off, HostWidget.Play, null);

    /// <summary>Whether the screen is up.</summary>
    public bool Up { get; private set; }

    /// <summary>Whether the game is on already: the screen was left once.</summary>
    public bool Again { get; private set; }

    /// <summary>The line lit.</summary>
    public HostWidget Focus { get; private set; } = HostWidget.Play;

    /// <summary>The password while it's being typed.</summary>
    public TextEntry? Entry { get; private set; }

    /// <summary>The password as it's chosen here (the game's once Play is), empty for none.</summary>
    public string Password { get; private set; }

    // What's wrong with the password just typed, till it's changed.
    private string? _refused;

    /// <summary>Opens the screen during the game, the light on "Back to the game".</summary>
    public void Reopen()
    {
        (Up, Focus, Entry, _refused) = (true, HostWidget.Play, null, null);
        Password = _door.Password?.Word ?? "";
    }

    /// <summary>Closes it with nothing taken (what it was opened from going).</summary>
    public void Close()
    {
        if (Up && Entry is not null)
            _typesOn = Clock() + TypesOnFor;
        (Up, Entry) = (false, null);
    }

    /// <summary>How long whoever was typing as the screen closed counts as typing still, in seconds: no longer, as their keys are the game's too. (A key pressed in that time isn't the game's till it's let go.)</summary>
    public const double TypesOnFor = 2;

    /// <summary>The time in seconds (tests set their own).</summary>
    public Func<double> Clock { get; set; } = () => Environment.TickCount64 / 1000.0;

    // Till when keys are still a password's that was being typed as the screen closed.
    private double? _typesOn;

    /// <summary>Whether a key pressed is still the password's that was being typed as the screen closed, and so no one else's: a character, or what ends it.</summary>
    public bool TypesOn(bool character, bool ends)
    {
        if (Up || Clock() >= _typesOn)
            _typesOn = null;
        if (_typesOn is null || !character && !ends)
            return false;
        if (ends)
            _typesOn = null;
        return true;
    }

    /// <summary>
    /// A key (and the characters typed with it): Up and Down move the light,
    /// Select types in the password or leaves with what was chosen. Cancel
    /// gives up the typing; on the lines, during a game, it leaves them as
    /// they were, and before it only moves the light to Play, so nothing
    /// chosen is lost.
    /// </summary>
    /// <param name="sound">Hears the menu's sounds: the join screen's (none while there's nothing to choose).</param>
    public HostPress Press(TextKey? key, string? typed = null, Action<MenuSound>? sound = null)
    {
        if (!Up)
            return HostPress.None;
        if (ServerProblem is not null)
            return key is TextKey.Select or TextKey.Cancel ? Leave(take: true) : HostPress.None;
        if ((Entry is null ? MenuPair.Menu : MenuPair.SelectOnly).Of(key) is { } heard)
            sound?.Invoke(heard);
        if (Entry is not null)
            return Type(key, typed, sound);
        switch (key)
        {
            case TextKey.Up or TextKey.Down:
                Focus = Focus == HostWidget.Play ? HostWidget.Password : HostWidget.Play;
                return HostPress.Changed;
            case TextKey.Select when Focus == HostWidget.Password:
                Entry = new TextEntry(Password, GamePassword.MostBytes + 1, _joystick);
                return HostPress.Changed;
            case TextKey.Select:
                return Leave(take: true);
            case TextKey.Cancel when Again:
                return Leave(take: false);
            case TextKey.Cancel when Focus != HostWidget.Play:
                Focus = HostWidget.Play;
                return HostPress.Changed;
        }
        return HostPress.None;
    }

    private HostPress Type(TextKey? key, string? typed, Action<MenuSound>? sound)
    {
        var step = Entry!.Step(typed, key);
        for (int i = 0; i < Entry.Refusals; ++i)
            sound?.Invoke(MenuSound.Failure);
        if ((step & TextEntryStep.Done) != 0)
        {
            string word = Entry.Text.Trim();
            _refused = word.Length == 0 ? null : GamePassword.Problem(word);
            if (_refused is null)
                (Password, Entry) = (word, null);
            else
                sound?.Invoke(MenuSound.Failure);   // the line still open
            return HostPress.Changed;
        }
        if ((step & TextEntryStep.Cancelled) != 0)
            (Entry, _refused) = (null, null);
        else if ((step & TextEntryStep.Changed) != 0)
            _refused = null;
        else
            return HostPress.None;
        return HostPress.Changed;
    }

    private HostPress Leave(bool take)
    {
        if (take)
        {
            _door.Lock(Password);
            _door.Open = true;
        }
        (Up, Again) = (false, true);
        return HostPress.Leave;
    }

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

    /// <summary>The last line's words.</summary>
    public string Button => Again ? BackLabel : PlayLabel;

    /// <summary>The password as the screen shows it: whole while its line is lit, so that the host can read it out.</summary>
    public string PasswordText => Password.Length == 0 ? "none" : Focus == HostWidget.Password ? Password : Stars;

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
        if (Entry is not null)
            return new[] { _refused is null ? PasswordHint : $"{_refused} Don't use one you use elsewhere." };
        var notes = new List<string>
        {
            $"Only friends with {(MayHaveCode ? "the code or " : "")}your address can join{(Password.Length > 0 ? ", and only if they know the password" : "")}.",
        };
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

    /// <summary>The screen in words, a line each (the log's, the report's; the password only as set or not).</summary>
    public IReadOnlyList<string> Lines() =>
        Rows().Select(r => $"{r.Label}: {string.Join(", ", r.Values)}").Prepend(Title)
            .Concat(ServerProblem is null ? new[] { $"{PasswordLabel}: {(Password.Length > 0 ? "set" : "none")}" } : Array.Empty<string>())
            .Append(Button).Concat(Notes()).ToList();

    /// <summary>The screen as one message, its lines apart.</summary>
    public string Text() => string.Join("\n", Lines());
}
