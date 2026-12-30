// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Crateris.Core.Melee;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.World;
using Godot;

namespace Crateris.Game;

/// <summary>
/// Join codes in the game (docs/plans/online-lobby.md): what's hosted gets
/// one from a lobby service (<see cref="LobbyHost"/>), and a guest finds its
/// way by one (<see cref="LobbyJoin"/>), trying each till the host is there.
/// </summary>
public partial class Main
{
    // The host's side, while a game is hosted with a lobby service; and the guests its server is to take, till ENet may have the port.
    private LobbyHost? _lobby;
    private int? _serverWaits;

    // The guest's side: the service being asked, the ways it gave, the one being tried and until when (in ms), or whether it's no good.
    private Task<LobbyWay>? _asking;
    private CancellationTokenSource? _askingStop;
    private LobbyWay? _way;
    private int _waysTried;
    private ulong _wayUntil;
    private bool _wayOver;
    private string? _wayRefusal;   // what a game of another version there said
    private string _wayService = "";   // the service it came by, as this game has it; none by address

    // What the host asked for being worked out; a join the host didn't let in, looked at once its message has been taken; and when
    // it's tried again (in ms), waiting since when.
    private (Task<(Protocol.Hello? Hello, string? Problem)> Answer, MultiplayerPeer To)? _answering;
    private (JoinResult Result, string Message)? _notIn;
    private ulong? _tryAgainAt;
    private ulong? _waitsSince;
    private Protocol.Hello? _hello;
    private int _answers;   // how many times the host has asked at this try, each a good part of a second's work
    private const int MostAnswers = 5;
    private readonly Dictionary<string, PlayerKey> _keys = new();

    // The host's side: its screen, the game's as long as it's on.
    private HostScreen? _hostScreen;

    /// <summary>The lobby services this run uses: the command line's, else the settings'.</summary>
    private LobbyUse Lobby =>
        _options.NoLobby ? new LobbyUse(Off: LobbyUse.OffForRun)
        : _options.Lobby is { } given ? new LobbyUse(given)
        : new LobbyUse(_settings.Lobby, _settings.Online ? null : LobbyUse.OffInSetup);

    /// <summary>
    /// The port taken for the guests of what's hosted: with a lobby service,
    /// ENet's only once the game's public address is known (moments later:
    /// <see cref="FollowLobby"/>). Said if it can't be.
    /// </summary>
    private Error OpenServer(int port, int connections)
    {
        if (Lobby.Service is not { } service)
            return Listen(port, connections);
        try
        {
            _lobby = new LobbyHost(service, port, IP.GetLocalAddresses());
        }
        catch (SocketException)
        {
            return Listen(port, connections);   // (taken: ENet says so)
        }
        if (Hosting is { } hosted)
        {
            _lobby.Judge = hosted.Connections.Judge;
            _lobby.Door = hosted.Connections.Door;
            hosted.Connections.Door.Service = service.ToString();
            hosted.Connections.Introduced = _lobby.Introduced;
            hosted.Connections.ChangeCode = _lobby.NewCode;
        }
        _lobby.Logged += Log;
        _lobby.Told += text => (_player?.Chat ?? _melee?.Chat)?.Tell(text);
        _serverWaits = connections;
        SetStatus($"Hosting on port {port}.");
        return Error.Ok;
    }

    // The lobby, each frame: ENet given the port once it may have it, those who knock answered, the packets that open the router's way sent.
    private void FollowLobby()
    {
        if (_lobby is not { } lobby)
            return;
        if (_serverWaits is { } connections && lobby.PortFree)
        {
            _serverWaits = null;
            if (Listen(HostPort, connections) is var err && err != Error.Ok)
            {
                LeaveLobby();
                ClosePortWithUpnp();   // (nothing's there for the router to lead to)
                _hostScreen?.CantListen(err.ToString());
                if (_menu is null && _melee is MeleeHost melee)
                    melee.Notify(NoGuests(err), 20);
                return;
            }
            lobby.Listening();
        }
        foreach (var packet in lobby.Poll())
            (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.Host?.SocketSend(packet.Address, packet.Port, packet.Bytes);
        if (_hostScreen is { } screen && screen.CodeIs(lobby.State, lobby.Code, lobby.Problem, lobby.MayNotWork))
            Log($"The host screen's code: {screen.CodeText}");
    }

    // The game over (a host's, a guest's, or a join given up): nothing of the lobby's goes on.
    private void LeaveLobby()
    {
        _lobby?.Dispose();
        (_lobby, _serverWaits) = (null, null);
        _askingStop?.Cancel();
        (_asking, _askingStop, _way, _wayOver) = (null, null, null, false);
        (_answering, _notIn, _tryAgainAt) = (null, null, null);
    }

    private static string NoGuests(Error err) => $"Could not open port ({err}): friends can't join.";

    /// <summary>The host screen of what's hosted: over the main menu, if that's where it's hosted from, till its Play; opened again from the game's Settings or Super Melee's "Net...".</summary>
    private HostScreen ShowHostScreen(IHosted hosted, int port, Error err)
    {
        var menu = _menu is { Phase: MainMenuPhase.Host } up ? up : null;
        var door = hosted.Connections.Door;
        if (menu is null)
            door.Lock(_options.Password ?? "");
        _hostScreen = new HostScreen(port, err != Error.Ok ? err.ToString() : null, IP.GetLocalAddresses(), err == Error.Ok && UseUpnp, Lobby,
            door, again: menu is null, _saveView.Joystick);
        if (menu is not null)
        {
            menu.Hosting = _hostScreen;
            ++_hostScreens;
            Log($"The host screen: {menu.Describe()}");
        }
        return _hostScreen;
    }

    // A key going down on the host screen opened again: every key is its, a line typed in or not.
    private void HostScreenKey(InputEventKey k)
    {
        var state = _hostScreen!.Entry is not null ? SaveScreenState.Naming : SaveScreenState.List;
        if (_joinKeys.Down(SaveInput(k.Keycode), (int)k.Unicode, k.Echo, state) is not var (key, typed))
            return;
        if (_melee is MeleeHost melee)
            melee.PressHosting(TextKeyOf(key), typed);
        else
            _player?.PressHosting(TextKeyOf(key), typed);
    }

    // ------------------------------------------------------------ a guest

    // A join by code: its service asked for the way to the host.
    private void AskTheWay(JoinCode code)
    {
        (_waysTried, _wayRefusal) = (0, null);
        var (known, problem) = Lobby.Take(code);   // (a code on the join screen's been there; --join's not)
        if (known is not { Service: { } service })
        {
            Fail(problem!);
            return;
        }
        _wayService = service.ToString();
        _askingStop = new CancellationTokenSource();
        var (id, key, password, own, stop) = (_playerId, KeyOf(_playerId), _joinTarget!.Password, IP.GetLocalAddresses(), _askingStop.Token);
        _asking = Task.Run(() => LobbyJoin.Ask(service, code.Code, id, key, password, own, stop));
        if (_waitsSince is null)
            SetStatus($"Looking for the game with the code {code}...");
    }

    // The join by code, each frame: the ways tried in turn, each its time, from the port the host's router was opened for.
    private void FollowWay()
    {
        if (_asking is { IsCompleted: true } asked)
        {
            _asking = null;
            if (!asked.IsCompletedSuccessfully)
            {
                var why = asked.Exception?.GetBaseException();
                if (why is LobbyException { Result: { } result })
                {
                    NotIn(result, why.Message);
                    return;
                }
                Fail(why is LobbyException ? why.Message : $"The lobby service can't be used ({why?.Message}).");
                return;
            }
            (_way, _wayOver) = (asked.Result, true);
        }
        if (_way is not { } way || _failure is not null || (!_wayOver && Time.GetTicksMsec() < _wayUntil))
            return;
        (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.Close();
        if (_waysTried == way.Routes.Count)
        {
            _way = null;
            Fail(_wayRefusal ?? LobbyJoin.NoWay);
            return;
        }
        var (to, seconds) = way.Routes[_waysTried++];
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(to.Address.ToString(), to.Port, localPort: way.LocalPort);
        Log($"The way to the host, try {_waysTried} of {way.Routes.Count}{(NetPlaces.IsNear(to.Address) ? ", on the home network" : "")}{(err != Error.Ok ? $": {err}" : "")}");
        (_wayOver, _wayUntil) = (err != Error.Ok, Time.GetTicksMsec() + (ulong)(seconds * 1000));
        if (err == Error.Ok)
            Multiplayer.MultiplayerPeer = peer;
    }

    /// <summary>The player's key on this computer, beside the settings.</summary>
    private PlayerKey KeyOf(string id)
    {
        if (_keys.TryGetValue(id, out var key))
            return key;
        key = _keys[id] = PlayerKey.Of(SettingsFolder, id, out string? problem);
        if (problem is not null)
        {
            GD.PushWarning(problem);
            Log(problem);
        }
        return key;
    }

    // The host asks for proof of who this is, and the password if it has one: worked out aside (a good part of a second).
    private void AnswerHost(JoinAsk ask)
    {
        if (_hello is not { } hello || Multiplayer.MultiplayerPeer is not { } to || _answering is not null)
            return;   // (one at a time)
        if (++_answers > MostAnswers)
        {
            Fail("The host's game asks for the same again and again.");
            return;
        }
        string? password = _joinTarget?.Password;
        if (ask.Salt is not null && password is null)
        {
            NotIn(JoinResult.NeedsPassword, Protocol.Describe(JoinResult.NeedsPassword));
            return;
        }
        var (key, service) = (KeyOf(hello.PlayerId), hello.Token.Length > 0 ? _wayService : "");
        _answering = (Task.Run(() => (JoinProof.Answer(hello, ask, key, password, service, out string? problem), problem)), to);
    }

    // Not let in, or not yet: done about once the host's message has been taken (FollowJoin).
    private void NotIn(JoinResult result, string message) => _notIn ??= (result, message);

    /// <summary>
    /// A guest's way in, each frame: the answer to what the host asked sent;
    /// a password asked for; and a host that isn't ready for this player yet
    /// tried again in a while: every 5 seconds, or by a code, which costs
    /// the service something, every 10 and after a minute every 30.
    /// </summary>
    private void FollowJoin()
    {
        if (_answering is { Answer.IsCompleted: true } done)
        {
            _answering = null;
            var (hello, problem) = done.Answer.IsCompletedSuccessfully ? done.Answer.Result : (null, done.Answer.Exception?.GetBaseException().Message);
            if (hello is null)
                Fail(problem!);
            else if (Multiplayer.MultiplayerPeer == done.To && done.To.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected)
                Send(hello);
        }
        if (_notIn is var (result, message))
        {
            _notIn = null;
            (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.Close();
            Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
            _way = null;
            _answering = null;
            ulong now = Time.GetTicksMsec();
            if (Protocol.ToTryAgain(result))
            {
                if (_waitsSince is null || _status != message)
                    SetStatus(message);
                _waitsSince ??= now;
                _menu?.JoinWaits(message);
                _tryAgainAt = now + (_joinTarget!.Code is null ? 5_000ul : now - _waitsSince < 60_000 ? 10_000ul : 30_000ul);
            }
            else if (_menu?.JoinNeedsPassword(message) == true)
            {
                Log($"The join screen: {message}");
                EndGame(null, 0);
            }
            else
                Fail(_options.Join ? $"{message} Give it with --password WORD." : message);
        }
        if (_tryAgainAt is { } at && Time.GetTicksMsec() >= at)
        {
            _tryAgainAt = null;
            StartClient();
        }
    }

    // The way being tried is no good, or leads to another game, which said so: whether it was one of a code's, the next then
    // tried. (One of another version may be the host itself: its words are kept for if none of the others leads anywhere.)
    private bool TryNextWay(Protocol.Welcome? refused = null)
    {
        if (_way is null)
            return false;
        if (refused is not null)
            Log($"The way to the host leads to another game: {refused.Message}");
        if (refused?.Result == JoinResult.OtherVersion)
            _wayRefusal = refused.Message;
        return _wayOver = true;
    }

    /// <summary>The report's account of the lobby.</summary>
    private object? LobbyReport() => _lobby is { } l
        ? new { state = l.State.ToString(), code = l.Code, problem = l.Problem, may_not_work = l.MayNotWork }
        : _joinTarget?.Code is not null ? new { tries = _waysTried } : null;
}
