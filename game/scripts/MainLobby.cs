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

    /// <summary>The lobby service this run's hosted games use, or null for none.</summary>
    private LobbyAddress? LobbyService => _options.Lobby;

    /// <summary>
    /// The port taken for the guests of what's hosted: with a lobby service,
    /// ENet's only once the game's public address is known (moments later:
    /// <see cref="FollowLobby"/>). Said if it can't be.
    /// </summary>
    private Error OpenServer(int port, int connections)
    {
        if (LobbyService is not { } service)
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
        }
        _lobby.Logged += Log;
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
        _waysTried = 0;
        if (code.Service is not { } service)
        {
            Fail("That code needs its lobby service's address after it: CODE@ADDRESS.");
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
            Fail(LobbyJoin.NoWay);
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

    // The way being tried is no good: whether it was one of a code's, the next then tried.
    private bool TryNextWay() => _way is not null && (_wayOver = true);

    /// <summary>The report's account of the lobby.</summary>
    private object? LobbyReport() => _lobby is { } l
        ? new { state = l.State.ToString(), code = l.Code, problem = l.Problem, may_not_work = l.MayNotWork }
        : _joinTarget?.Code is not null ? new { tries = _waysTried } : null;
}
