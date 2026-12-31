// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
// Follows The Ur-Quan Masters 0.8.0 (src/uqm/cnctdlg.c MeleeConnectDialog,
// its widgets and OnTextEntryEvent; src/libs/graphics/widgets.c
// Widget_HandleEventMenuScreen), Copyright Michael Martin 2006 and the UQM
// contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Text;
using Crateris.Core.Net;
using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>The join screen's lines, top to bottom: three text entries, then two buttons.</summary>
public enum JoinWidget { Host, Port, Name, Connect, Cancel }

/// <summary>Where the join screen is.</summary>
public enum JoinState
{
    /// <summary>The list of open games (<see cref="JoinScreen.List"/>), where there's a lobby service to ask: the screen opens on it, and comes back to it.</summary>
    List,
    /// <summary>The lines, the focus on one (Up and Down move it, Select acts on it).</summary>
    Lines,
    /// <summary>A text entry being typed in (<see cref="JoinScreen.Entry"/>).</summary>
    Editing,
    /// <summary>What's wrong with what was typed, in a popup: Select or Cancel goes back to the lines.</summary>
    Problem,
    /// <summary>A question in a popup, the code being another lobby service's: whether to go on (<see cref="JoinScreen.YesLit"/>).</summary>
    Asking,
    /// <summary>"Connecting to ..." in a popup, the guest's game started, or what's waited for before it's tried again: Cancel gives it up, back to the lines.</summary>
    Connecting,
    /// <summary>The game's password being typed in a popup (<see cref="JoinScreen.Entry"/>): Select joins with it, Cancel goes back to the lines.</summary>
    Password,
    /// <summary>The join refused or failed, said in a popup: Select or Cancel goes back to the list, or without one to the main menu.</summary>
    Refused,
}

/// <summary>What a key did on the join screen.</summary>
public enum JoinPress
{
    None,
    /// <summary>The screen changed (the focus, the text, a popup opened or closed).</summary>
    Changed,
    /// <summary>Connect: the guest's game is to start, to <see cref="JoinScreen.Target"/>.</summary>
    Connect,
    /// <summary>Cancel while connecting or asked for the password: the guest's game is to end; the screen is back on its lines.</summary>
    GaveUp,
    /// <summary>A refusal said, back on the list: whatever's left of the guest's game is to end.</summary>
    Back,
    /// <summary>The screen is left (Cancel, or a refusal said): back to the main menu.</summary>
    Leave,
}

/// <summary>Where a join goes: the host's address and port, or the code of their game (the address then found by it), the player's name, and the game's password if they've typed it.</summary>
public sealed record JoinTarget(string Address, int Port, string Name, JoinCode? Code = null, string? Password = null,
    OpenGame? Listed = null, LobbyAddress? Service = null)
{
    /// <summary>Whether the way there is a lobby service's to say.</summary>
    public bool ByLobby => Code is not null || Listed is not null;

    /// <summary>The game, as the status lines have it.</summary>
    public string Game => Listed is not null ? ToString() : $"the game at {this}";

    /// <summary>The code, or the address and port as the messages say them (an IPv6 address in brackets); a listed game by its host.</summary>
    public override string ToString() => Listed is { } listed ? $"{listed.Game.Name}'s game" : Code?.ToString() ?? $"{Protocol.AddressText(Address)}:{Port}";
}

/// <summary>
/// The join screen (stage 6a item 6, the stage 6 plan's rule 7): the main
/// menu's New Game, Join, without drawing. The port's, in the look and
/// keys of UQM's netplay connect dialog (cnctdlg.c, Super Melee's "Net..."):
/// its lines are three text entries, the host's code or address ("Code or
/// address"; docs/plans/online-lobby.md), its port, for an address alone
/// ("Port") and the player's name ("Name", the port's), then the buttons
/// "Connect to remote host" and "Cancel"; the focus starts on the first
/// line and Up and Down move it, wrapping (Widget_HandleEventMenuScreen);
/// Cancel goes to the last line and selects it (leaving the screen). Select
/// on a text entry types in it (OnTextEntryEvent: DoTextEntry with the
/// cursor at the text's end, Select keeping the text, Cancel putting it back
/// as it was; <see cref="MaxSize"/> its buffer, WIDGET_TEXTENTRY_WIDTH - 1).
/// Connect checks what was typed (an address, ADDRESS[:PORT] as --join takes
/// it, its port taking the Port line's place, or a code, with its lobby
/// service after an @ or not: one that's neither the game's nor the player's
/// own is asked about first, the light on No; a port 1 to 65535; a name a
/// player may have), saying a problem in a popup, else opens "Connecting to
/// ADDRESS:PORT..." while the client's game connects: Cancel gives it up,
/// the host's welcome closes the screen (the game shows); a password the game
/// has is typed in a popup (<see cref="AskPassword"/>), a wrong one still
/// there to be put right; and a refusal or a failure (<see cref="Failed"/>) is said in a popup whose Select or
/// Cancel goes back to the main menu. A name given longer than the buffer
/// (--name's or the system's, up to a player's 64 characters) shows cut to
/// it, but goes whole to Connect and <see cref="NameKept"/> unless its line
/// is changed (review round 1).
/// </summary>
public sealed class JoinScreen
{
    /// <summary>The lines' words (UQM's game strings NETMELEE_STRING_BASE + 23, 19 and 21; "Code or address", UQM's "Host", and "Name" the port's).</summary>
    public const string HostLabel = "Code or address", PortLabel = "Port", NameLabel = "Name",
        ConnectLabel = "Connect to remote host", CancelLabel = "Cancel";

    /// <summary>A text entry's buffer (tes.MaxSize: the widget's maxlen, WIDGET_TEXTENTRY_WIDTH - 1): the text stays under it in UTF-8 bytes.</summary>
    public const int MaxSize = 49;

    /// <summary>The Code or address line's: the longest lobby service's address, its <c>http://</c>, and a code before it.</summary>
    public const int HostMaxSize = LobbyAddress.MostChars + 18;

    /// <summary>The password popup's line and hint, and what it says of a wrong one.</summary>
    public const string PasswordLabel = "Password", PasswordHint = "Enter: join   Esc: back";

    /// <summary>The question's answers.</summary>
    public const string YesLabel = "Yes", NoLabel = "No";

    /// <summary>The problems Connect says (the port's words).</summary>
    public const string NoAddress = "Type the game's code or its host's address.", NoName = "Type your name.";

    /// <summary>What the connecting popup says after "Connecting to ADDRESS:PORT..." (as UQM's "Press SPACE to cancel").</summary>
    public const string CancelHint = "Press Esc to cancel.";

    /// <summary>The lines, in order.</summary>
    public static readonly IReadOnlyList<JoinWidget> Widgets =
        new[] { JoinWidget.Host, JoinWidget.Port, JoinWidget.Name, JoinWidget.Connect, JoinWidget.Cancel };

    private readonly string[] _values = new string[3];
    private readonly JoystickAlphabet? _joystick;
    private readonly LobbyUse _lobby;
    // The name given (whole) and its line's text as it started (cut to the buffer).
    private readonly string _givenName, _fittedName;

    /// <param name="address">The Code or address line's text (the last typed, or empty).</param>
    /// <param name="port">The Port line's text.</param>
    /// <param name="name">The Name line's text (the player's name).</param>
    /// <param name="joystick">The joystick alphabet for the text entries (text.joyalpha; none: Up and Down do nothing in them).</param>
    /// <param name="lobby">The lobby services the player's game uses (none given: the game's own alone).</param>
    /// <param name="list">The open games, shown first (none without a service to ask).</param>
    public JoinScreen(string address, string port, string name, JoystickAlphabet? joystick = null, LobbyUse? lobby = null, GameList? list = null)
    {
        List = list;
        if (list is not null)
            ToList();
        _lobby = lobby ?? new LobbyUse();
        _values[0] = Fit(address, HostMaxSize);
        _values[1] = Fit(port, MaxSize);
        _values[2] = _fittedName = Fit(name, MaxSize);
        _givenName = name ?? "";
        _joystick = joystick;
    }

    // strncpy into the widget's buffer: cut to what a text entry holds (whole characters).
    private static string Fit(string text, int size)
    {
        var sb = new StringBuilder();
        int bytes = 0;
        foreach (var r in (text ?? "").EnumerateRunes())
        {
            if (bytes + r.Utf8SequenceLength >= size)
                break;
            bytes += r.Utf8SequenceLength;
            sb.Append(r.ToString());
        }
        return sb.ToString();
    }

    /// <summary>The open games, or null without a lobby service to ask.</summary>
    public GameList? List { get; }

    /// <summary>Whether the list is what's shown, under a popup or with the name typed in it, and not the lines.</summary>
    public bool Listing { get; private set; }

    // What a popup is over, and comes back to.
    private JoinState Home => Listing ? JoinState.List : JoinState.Lines;

    public JoinState State { get; private set; } = JoinState.Lines;

    /// <summary>Each frame: the list taken and asked for (<see cref="GameList.Tick"/>). Whether it changed.</summary>
    /// <param name="now">The time in seconds.</param>
    public bool Tick(double now) => List?.Tick(now, Listing && State is JoinState.List or JoinState.Editing) == true && Listing;

    /// <summary>The line with the focus (the menu screen's first as it opens).</summary>
    public JoinWidget Focus { get; private set; } = JoinWidget.Host;

    /// <summary>The text entry being typed in: with <see cref="JoinState.Editing"/> on the line with the focus, with <see cref="JoinState.Password"/> the password.</summary>
    public TextEntry? Entry { get; private set; }

    /// <summary>The popup's words (a problem, "Connecting to ...", a refusal), else null.</summary>
    public string? Message { get; private set; }

    /// <summary>With <see cref="JoinState.Asking"/>: whether Yes is lit.</summary>
    public bool YesLit { get; private set; }

    /// <summary>Where Connect went (from Connect on: the guest's game's target).</summary>
    public JoinTarget? Target { get; private set; }

    /// <summary>The Code or address line's text.</summary>
    public string Address => _values[0];

    /// <summary>The Port line's text.</summary>
    public string PortText => _values[1];

    /// <summary>The Name line's text.</summary>
    public string Name => _values[2];

    /// <summary>
    /// The player's name as the screen leaves it: the name given, whole,
    /// while its line is as it started (a name longer than the buffer shows
    /// cut), else the line's text.
    /// </summary>
    public string NameKept => Name == _fittedName ? _givenName : Name;

    /// <summary>A text entry's line's text as it stands (the entry's while it's typed in), or null for a button.</summary>
    public string? Value(JoinWidget widget) => widget switch
    {
        JoinWidget.Host or JoinWidget.Port or JoinWidget.Name =>
            State == JoinState.Editing && Focus == widget && Entry is { } e ? e.Text : _values[(int)widget],
        _ => null,
    };

    /// <summary>The words on a line (its label: a text entry's category, a button's name).</summary>
    public static string Label(JoinWidget widget) => widget switch
    {
        JoinWidget.Host => HostLabel,
        JoinWidget.Port => PortLabel,
        JoinWidget.Name => NameLabel,
        JoinWidget.Connect => ConnectLabel,
        _ => CancelLabel,
    };

    /// <summary>Whether the screen waits for the host's answer (the guest's game connecting).</summary>
    public bool Connecting => State == JoinState.Connecting;

    /// <summary>
    /// The menu sounds in force (stage 6c item 7), as Setup's
    /// (<see cref="SetupScreen.SoundPair"/>), whose widgets these are: the
    /// lines', select alone while one is typed in, none under a popup.
    /// </summary>
    public MenuPair SoundPair => State switch
    {
        JoinState.List => MenuPair.List,
        JoinState.Lines or JoinState.Asking => MenuPair.Menu,
        JoinState.Editing or JoinState.Password => MenuPair.SelectOnly,
        _ => MenuPair.None,
    };

    /// <summary>
    /// A key (UQM's menu keys and the text entry's, as <see cref="TextKey"/>;
    /// null for none) and the characters typed with it (only a text entry
    /// being typed in takes them).
    /// </summary>
    public JoinPress Press(TextKey? key, string? typed = null)
    {
        if (key is not null || typed is not null)
            List?.Heard();
        switch (State)
        {
            case JoinState.List:
                return PressList(List!, key);
            case JoinState.Editing:
                return Type(key, typed);
            case JoinState.Problem:
                if (key is not (TextKey.Select or TextKey.Cancel))
                    return JoinPress.None;
                (State, Message) = (Home, null);
                return JoinPress.Changed;
            case JoinState.Asking:
                switch (key)
                {
                    case TextKey.Left or TextKey.Right or TextKey.Up or TextKey.Down:
                        YesLit = !YesLit;
                        return JoinPress.Changed;
                    case TextKey.Select when YesLit:
                        return GoOn();
                    case TextKey.Select or TextKey.Cancel:
                        (State, Message) = (Home, null);
                        return JoinPress.Changed;
                }
                return JoinPress.None;
            case JoinState.Password:
                return TypePassword(key, typed);
            case JoinState.Connecting:
                if (key != TextKey.Cancel)
                    return JoinPress.None;
                (State, Message) = (Home, null);
                return JoinPress.GaveUp;
            case JoinState.Refused:
                if (key is not (TextKey.Select or TextKey.Cancel))
                    return JoinPress.None;
                if (List is null)
                    return JoinPress.Leave;
                Message = null;
                ToList();
                List.Refresh();   // (what was refused is likely gone, or full)
                return JoinPress.Back;
        }
        switch (key)
        {
            case TextKey.Up:
                Focus = (JoinWidget)(((int)Focus + Widgets.Count - 1) % Widgets.Count);
                return JoinPress.Changed;
            case TextKey.Down:
                Focus = (JoinWidget)(((int)Focus + 1) % Widgets.Count);
                return JoinPress.Changed;
            case TextKey.Cancel:
                // Widget_HandleEventMenuScreen's cancel: the focus to the last line, Cancel, which is selected.
                Focus = JoinWidget.Cancel;
                return LeaveLines();
            case TextKey.Select:
                switch (Focus)
                {
                    case JoinWidget.Connect:
                        return TryConnect();
                    case JoinWidget.Cancel:
                        return LeaveLines();
                    default:
                        // OnTextEntryEvent: typed in from the text's end; Cancel puts it back.
                        Entry = new TextEntry(_values[(int)Focus], Focus == JoinWidget.Host ? HostMaxSize : MaxSize, _joystick);
                        State = JoinState.Editing;
                        return JoinPress.Changed;
                }
        }
        return JoinPress.None;   // Left, Right and the rest: the menu screen has nothing for them
    }

    // The lines left: back to the list they were opened from, or to the main menu.
    private JoinPress LeaveLines()
    {
        if (List is null)
            return JoinPress.Leave;
        ToList();
        return JoinPress.Changed;
    }

    private void ToList() => (State, Listing) = (JoinState.List, true);

    private JoinPress PressList(GameList list, TextKey? key)
    {
        if (key is not { } pressed)
            return JoinPress.None;
        if (list.Move(pressed))
            return JoinPress.Changed;
        switch (pressed)
        {
            case TextKey.Cancel:
                list.ToCancel();
                return JoinPress.Leave;
            case TextKey.Select:
                switch (list.Focus)
                {
                    case ListLine.Code:
                        (State, Listing, Focus) = (JoinState.Lines, false, JoinWidget.Host);
                        return JoinPress.Changed;
                    case ListLine.Name:
                        Focus = JoinWidget.Name;
                        Entry = new TextEntry(_values[(int)Focus], MaxSize, _joystick);
                        State = JoinState.Editing;
                        return JoinPress.Changed;
                    case ListLine.Refresh:
                        list.Refresh();
                        return JoinPress.Changed;
                    case ListLine.Cancel:
                        return JoinPress.Leave;
                    default:
                        return Join(list.Lit!, list.Service);
                }
        }
        return JoinPress.None;
    }

    // A game of the list: its password asked for first, if it has one.
    private JoinPress Join(OpenGame game, LobbyAddress service) => GameList.WhyNot(game) is { } why ? Problem(why) : Named(name =>
    {
        Target = new JoinTarget("", 0, name, Listed: game, Service: service);
        if (!game.Game.Password)
            return GoOn();
        (State, Message) = (JoinState.Connecting, null);
        AskPassword($"{game.Game.Name}'s game has a password.");
        return JoinPress.Changed;
    });

    private JoinPress Type(TextKey? key, string? typed)
    {
        var step = Entry!.Step(typed, key);
        if ((step & TextEntryStep.Done) != 0)
            _values[(int)Focus] = Entry.Text;
        if ((step & (TextEntryStep.Done | TextEntryStep.Cancelled)) != 0)
        {
            (State, Entry) = (Home, null);
            return JoinPress.Changed;
        }
        return (step & TextEntryStep.Changed) != 0 ? JoinPress.Changed : JoinPress.None;
    }

    private JoinPress TypePassword(TextKey? key, string? typed)
    {
        var step = Entry!.Step(typed, key);
        if ((step & TextEntryStep.Cancelled) != 0)
        {
            (State, Entry, Message) = (Home, null, null);
            return JoinPress.GaveUp;
        }
        if ((step & TextEntryStep.Done) == 0)
            return (step & TextEntryStep.Changed) != 0 ? JoinPress.Changed : JoinPress.None;
        if (Entry.Text.Trim().Length == 0)
            return JoinPress.None;   // (nothing to try)
        Target = Target! with { Password = Entry.Text.Trim() };
        Entry = null;
        return GoOn();
    }

    /// <summary>The game has a password, or the one tried was wrong (<paramref name="why"/> says which): it's typed, what was tried still there. Only while connecting.</summary>
    public bool AskPassword(string why)
    {
        if (State != JoinState.Connecting)
            return false;
        (State, Message) = (JoinState.Password, why);
        Entry = new TextEntry(Target!.Password ?? "", GamePassword.MostBytes + 1, _joystick);
        return true;
    }

    /// <summary>The host isn't ready for this player yet: what's waited for, till it's tried again. Only while connecting.</summary>
    public bool Waits(string why)
    {
        if (State != JoinState.Connecting)
            return false;
        Message = $"{why}\n{CancelHint}";
        return true;
    }

    // Connect: what was typed checked, then "Connecting to ...".
    private JoinPress TryConnect()
    {
        string text = Address.Trim();
        if (text.Length == 0)
            return Problem(NoAddress);
        string address;
        int port;
        try
        {
            if (JoinCode.Read(text) is { } code)
                return Named(name => Ask(code, name));
            var (a, p) = Protocol.ParseJoinTarget(text, "The host");
            address = a;
            if (p is int given)
            {
                port = given;
                _values[1] = given.ToString(System.Globalization.CultureInfo.InvariantCulture);   // the port the address named
            }
            else
                port = Protocol.ParsePort(PortText.Trim(), "The host");
        }
        catch (ArgumentException e)
        {
            return Problem(e.Message);
        }
        return Named(name =>
        {
            Target = new JoinTarget(address, port, name);
            return GoOn();
        });
    }

    // On with the player's name, if it's one.
    private JoinPress Named(Func<string, JoinPress> then)
    {
        string name = NameKept.Trim();
        return name.Length == 0 ? Problem(NoName) : Protocol.PlayerProblem("x", name) is { } problem ? Problem(problem) : then(name);
    }

    // A code: its service, asked about first if it's a stranger's.
    private JoinPress Ask(JoinCode typed, string name)
    {
        var (code, problem) = _lobby.Take(typed);
        if (code is not { Service: { } service })
            return Problem(problem!);
        Target = new JoinTarget("", 0, name, code);
        if (!_lobby.AsksFirst(service))
            return GoOn();
        (State, Message, YesLit) = (JoinState.Asking, LobbyUse.Question(service), false);
        return JoinPress.Changed;
    }

    private JoinPress GoOn()
    {
        (State, Message) = (JoinState.Connecting, ConnectingText(Target!));
        return JoinPress.Connect;
    }

    private JoinPress Problem(string message)
    {
        (State, Message) = (JoinState.Problem, message);
        return JoinPress.Changed;
    }

    /// <summary>The connecting popup's words.</summary>
    public static string ConnectingText(JoinTarget target) => $"{(target.Listed is null ? "Connecting to" : "Joining")} {target}...\n{CancelHint}";

    /// <summary>
    /// The join refused or failed (a refusal's words, the host unreachable
    /// or gone): said in a popup whose Select or Cancel goes back to the
    /// main menu. Only while connecting (false otherwise: nothing changes).
    /// </summary>
    public bool Failed(string why)
    {
        if (State != JoinState.Connecting)
            return false;
        (State, Message) = (JoinState.Refused, why);
        return true;
    }

    /// <summary>The screen as words, for the status lines and the log.</summary>
    public string Describe() => State switch
    {
        JoinState.List => List!.Describe(Name),
        JoinState.Editing when Listing => $"{NameLabel}: {Entry!.Text}_",
        JoinState.Asking => $"{Message}   {(YesLit ? $"> {YesLabel} <" : YesLabel)}   {(YesLit ? NoLabel : $"> {NoLabel} <")}",
        JoinState.Password => $"{Message} {PasswordLabel}: {(Entry!.Length > 0 ? "typed" : "")}",
        JoinState.Problem or JoinState.Connecting or JoinState.Refused => (Message ?? "").Replace('\n', ' '),
        _ => string.Join("  ", Widgets.Select(w =>
        {
            string line = Value(w) is { } v ? $"{Label(w)}: {v}{(State == JoinState.Editing && w == Focus ? "_" : "")}" : Label(w);
            return w == Focus ? $"> {line} <" : line;
        })),
    };
}
