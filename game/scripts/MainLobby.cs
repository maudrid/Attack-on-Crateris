// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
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
            if (Listen(HostPort, connections) != Error.Ok)
            {
                LeaveLobby();
                return;
            }
            lobby.Listening();
        }
        foreach (var packet in lobby.Poll())
            (Multiplayer.MultiplayerPeer as ENetMultiplayerPeer)?.Host?.SocketSend(packet.Address, packet.Port, packet.Bytes);
        if (_menu?.Hosting is { } screen && screen.CodeIs(lobby.State, lobby.Code, lobby.Problem, lobby.MayNotWork))
            Log($"The host screen's code: {screen.CodeText}");
    }

    // The game over (a host's, a guest's, or a join given up): nothing of the lobby's goes on.
    private void LeaveLobby()
    {
        _lobby?.Dispose();
        (_lobby, _serverWaits) = (null, null);
        _askingStop?.Cancel();
        (_asking, _askingStop, _way, _wayOver) = (null, null, null, false);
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
        _askingStop = new CancellationTokenSource();
        var (id, own, stop) = (_playerId, IP.GetLocalAddresses(), _askingStop.Token);
        _asking = Task.Run(() => LobbyJoin.Ask(service, code.Code, id, own, stop));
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
