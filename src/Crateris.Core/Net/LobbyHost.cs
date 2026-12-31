// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using Crateris.Core.Session;

namespace Crateris.Core.Net;

/// <summary>Where a hosted game's code stands.</summary>
public enum LobbyState
{
    /// <summary>Asking the service what it is, and a STUN server for this computer's public address: ENet mustn't take the port yet.</summary>
    Starting,
    /// <summary>The port is ENet's; the code is being asked for.</summary>
    Asking,
    /// <summary>There's a code, and friends can join by it.</summary>
    Open,
    /// <summary>The connection to the service broke: it's being made again, the code to be taken back.</summary>
    Lost,
    /// <summary>No code for this game, <see cref="LobbyHost.Problem"/> says why.</summary>
    None,
}

/// <summary>Whether a hosted game is in its lobby service's list of open games.</summary>
public enum LobbyListing
{
    /// <summary>It isn't to be.</summary>
    No,
    /// <summary>It's asked for, now or once the service is connected.</summary>
    Asked,
    /// <summary>It is.</summary>
    Listed,
    /// <summary>The service hides games of such a name.</summary>
    Hidden,
    /// <summary>Too many are listed from the same internet address.</summary>
    Many,
}

/// <summary>Someone let in through a lobby service: the password they knew, or null if none was asked for.</summary>
public sealed record LobbyIntroduction(GamePassword? Knows);

/// <summary>A packet to send from the port ENet has (ENetConnection.SocketSend).</summary>
public readonly record struct LobbyPacket(string Address, int Port, byte[] Bytes);

/// <summary>
/// A hosted game's side of a lobby service (docs/plans/online-lobby.md,
/// "How it works"): it finds the game's public address from the game's own
/// port, gets a code for it, is asked about each who comes by the code, and
/// says which packets open the router's way for them. The connection is
/// looked after in the background; all that's the game's to say or do
/// happens in <see cref="Poll"/>, on the game's thread.
/// </summary>
public sealed class LobbyHost : IDisposable
{
    /// <summary>How often a packet keeps the router's opening for the game's port, in seconds.</summary>
    public const double KeepSeconds = 20;

    /// <summary>How often, and how long, packets go to one who's on their way in, in seconds.</summary>
    public const double PunchSeconds = 0.2, PunchFor = 30;

    /// <summary>How long one let in has to say hello, in seconds: the tries of a slow join, and some; and how long the password's answer is waited for.</summary>
    public const double TokenFor = 120, AnswerFor = 30;

    /// <summary>How long one let in has to say where they come from, in seconds (the service gives them 30).</summary>
    public const double PlaceFor = 45;

    /// <summary>The most guests from one internet address that are on their way in at once (the service lets 3).</summary>
    public const int MostTogether = 6;

    /// <summary>The most guests on their way in and not yet arrived that are kept (the service lets 16 be at once), and the most messages of the service's kept and looked at in a frame: whatever it says, this game isn't one that floods others.</summary>
    public const int MostGuests = 48, MostHeard = 256, MostHeardAtOnce = 16;

    // A packet that opens the way and that ENet throws away unread (shorter than its header).
    private static readonly byte[] Nothing = { 0 };

    private sealed class Guest
    {
        public required LobbyKnock Knock { get; init; }
        public double Until { get; set; }
        public bool LetIn { get; set; }
        public bool Arrived { get; set; }
        public GamePassword? Password { get; init; }   // the one asked for, and once let in, known
        public string Number { get; init; } = "";      // the number it's asked with
        public IReadOnlyList<IPEndPoint> Ways { get; set; } = Array.Empty<IPEndPoint>();
        public double PunchUntil { get; set; }
        public double NextPunch { get; set; }
    }

    private readonly LobbyAddress _service;
    private readonly int _port;
    private readonly IReadOnlyList<string> _own;
    private readonly NetworkUse? _network;
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<JsonElement> _heard = new();
    private readonly ConcurrentQueue<string> _log = new(), _told = new();
    private readonly Dictionary<string, Guest> _guests = new();   // by token
    private readonly Dictionary<string, (LobbyRefusal Why, double Until)> _refused = new();   // by token, for a while
    private readonly object _lock = new();
    // Under the lock: what the background task and the game's thread both have.
    private LobbyState _state = LobbyState.Starting;
    private string? _code, _secret, _problem;
    private bool _moved, _renew, _hosting;   // whether the connection has broken; whether another code is wanted; whether the service has given or kept one on this connection
    private int? _router, _saidRouter;   // the one opened, and the one the service was told of
    private string _external = "";
    private IPEndPoint? _public, _stun;
    private Channel<string>? _out;
    private CancellationTokenSource? _again;
    private double _nextKeep;
    private LobbyGame? _game;            // the game as it's listed, or is to be; none: not listed
    private LobbyListing _listing;

    /// <summary>Starts for a game to be hosted on this port, which must be free: throws <see cref="SocketException"/> if it's taken.</summary>
    /// <param name="own">This computer's addresses.</param>
    /// <param name="network">The network everything goes out over (none given: any).</param>
    public LobbyHost(LobbyAddress service, int port, IReadOnlyList<string> own, NetworkUse? network = null)
    {
        (_service, _port, _own, _network) = (service, port, own, network);
        var socket = Stun.Open(port, network?.From);
        Done = Task.Run(() => Run(socket));
    }

    /// <summary>The time in seconds (tests set their own).</summary>
    public Func<double> Clock { get; set; } = () => Environment.TickCount64 / 1000.0;

    /// <summary>The game's password, asked for before anyone's told where it is.</summary>
    public HostDoor Door { get; set; } = new();

    /// <summary>Why one who knocks isn't let in, or null to let them, a password still to be asked for (<see cref="Session.HostConnections.Judge"/>).</summary>
    public Func<LobbyKnock, LobbyRefusal?> Judge { get; set; } = _ => null;

    /// <summary>Said of what happens, for the game's log.</summary>
    public event Action<string>? Logged;

    /// <summary>What the host is to be told while they play: another code, or that theirs is no good any more.</summary>
    public event Action<string>? Told;

    /// <summary>How often the service is told the game is there; and how long without an answer the connection counts as dead (tests set theirs).</summary>
    internal TimeSpan PingEvery { get; set; } = TimeSpan.FromSeconds(30);
    internal TimeSpan Silent { get; set; } = TimeSpan.FromSeconds(75);

    /// <summary>How long before each new try at a broken connection, the last one for all the rest (tests set theirs).</summary>
    internal double[] Pauses { get; set; } = { 1, 2, 5, 10, 30 };

    /// <summary>The background task, over once it's disposed of or there's no code to be had.</summary>
    internal Task Done { get; }

    public LobbyAddress Service => _service;

    public LobbyState State { get { lock (_lock) return _state; } }

    /// <summary>The game's code, while it has one (kept through a broken connection).</summary>
    public string? Code { get { lock (_lock) return _code; } }

    /// <summary>Why there's no code, once there's none to be had.</summary>
    public string? Problem { get { lock (_lock) return _problem; } }

    /// <summary>Whether the connection has broken since the game was hosted: the router's opening may have gone with it, so the code may no longer work.</summary>
    public bool MayNotWork { get { lock (_lock) return _moved; } }

    /// <summary>Whether ENet may take the port now (its public address is known, or won't be).</summary>
    public bool PortFree { get { lock (_lock) return _state != LobbyState.Starting; } }

    /// <summary>ENet has the port: the code is asked for.</summary>
    public void Listening() => _listening.TrySetResult();

    /// <summary>
    /// The router has opened this port to the internet, its own address being
    /// this one (UPnP): said to the service too, if that's the address the
    /// game is seen at (else another router is before it, and it's no way in).
    /// </summary>
    public void RouterOpened(int port, string external)
    {
        lock (_lock)
        {
            (_router, _external) = (port, external);
            if (_code is not null && Router != _saidRouter)
                _again?.Cancel();   // connected anew, with the code taken back and the place as it now is
        }
    }

    // The port the router opened, if it's a way in the public address isn't already (under the lock).
    private int? Router => _router is { } port && _public is { } at && _external == at.Address.ToString() && port != at.Port ? port : null;

    /// <summary>
    /// Asks for another code, now or once there's a connection again; the old
    /// one leads nowhere then, and those on their way in by it are let go.
    /// The host's told what came of it (<see cref="Told"/>). False if the
    /// game has no code.
    /// </summary>
    public bool NewCode()
    {
        lock (_lock)
        {
            if (_code is null)
                return false;
            // (Those who haven't said yet where they come from are let go with it.)
            foreach (var token in _guests.Where(g => g.Value.Ways.Count == 0).Select(g => g.Key).ToList())
                _guests.Remove(token);
            _renew = true;
            if (_hosting)
                _out?.Writer.TryWrite(LobbySaid.Say(new { type = "newcode" }));
            return true;
        }
    }

    /// <summary>Whether the game is in the service's list.</summary>
    public LobbyListing Listing { get { lock (_lock) return _listing; } }

    /// <summary>The game as it now is, to be in the service's list, or null for one that isn't to be: the service is told of each change, on another connection again.</summary>
    public void List(LobbyGame? game)
    {
        lock (_lock)
        {
            if (game == _game)
                return;
            _game = game;
            if (game is null)
                _listing = LobbyListing.No;
            else if (_listing == LobbyListing.No)
                _listing = LobbyListing.Asked;
            if (_hosting)
                _out?.Writer.TryWrite(game is null ? LobbySaid.Say(new { type = "unlist" }) : Listed(game));
        }
    }

    /// <summary>How often a game that wasn't listed, too many being so from its address, is asked for again, in seconds.</summary>
    public const double AskAgain = 60;
    private double _nextAsk;

    private static string Listed(LobbyGame game) => LobbySaid.Say(new { type = "list", game = game.Said() });

    // The service's answer, told to the host if it's a no they haven't been told yet.
    private void Listed(LobbyListing listing)
    {
        lock (_lock)
        {
            if (_game is null || _listing == listing)
                return;
            _listing = listing;
        }
        _log.Enqueue($"The lobby: {(listing == LobbyListing.Listed ? "this game is in the list" : $"this game isn't listed ({listing})")}");
        if (NotListed(listing) is { } why)
            _told.Enqueue(why);
    }

    /// <summary>Why a game isn't listed, in the host's words; null for one that is or will be.</summary>
    public static string? NotListed(LobbyListing listing) => listing switch
    {
        LobbyListing.Hidden => "The lobby service doesn't list a game with this name.",
        LobbyListing.Many => "This game isn't listed: too many are already, from your internet address.",
        _ => null,
    };

    /// <summary>
    /// Whether this token was given to this player, with this key, as they were
    /// let in, and the password they knew then; they've arrived, and no more
    /// packets are sent for them (<see cref="Protocol.Hello.Token"/>). Null if it wasn't.
    /// </summary>
    public LobbyIntroduction? Introduced(string token, string playerId, string key)
    {
        if (!_guests.TryGetValue(token, out var guest) || !guest.LetIn || Clock() >= guest.Until || !guest.Knock.Is(playerId) || !guest.Knock.Has(key))
            return null;
        (guest.PunchUntil, guest.Arrived) = (0, true);
        return new LobbyIntroduction(guest.Password);
    }

    /// <summary>Each frame: answers those who knock, says what's happened, and gives the packets to send now from the game's port.</summary>
    public IReadOnlyList<LobbyPacket> Poll()
    {
        while (_log.TryDequeue(out var line))
            Logged?.Invoke(line);
        while (_told.TryDequeue(out var line))
            Told?.Invoke(line);
        double now = Clock();
        lock (_lock)
        {
            if (_listing != LobbyListing.Many)
                _nextAsk = now + AskAgain;
            else if (now >= _nextAsk && _hosting && _game is { } game)
            {
                _nextAsk = now + AskAgain;
                _out?.Writer.TryWrite(Listed(game));
            }
        }
        for (int i = 0; i < MostHeardAtOnce && _heard.TryDequeue(out var said); ++i)
            Hear(said, now);
        foreach (var (token, guest) in _guests.ToList())
            if (now >= guest.Until)
                _guests.Remove(token);
        foreach (var (token, refused) in _refused.ToList())
            if (now >= refused.Until)
                _refused.Remove(token);
        var packets = new List<LobbyPacket>();
        LobbyState state;
        IPEndPoint? stun;
        lock (_lock)
            (state, stun) = (_state, _stun);
        if (state is LobbyState.Starting or LobbyState.None || !_listening.Task.IsCompleted)
            return packets;
        if (stun is not null && now >= _nextKeep)
        {
            _nextKeep = now + KeepSeconds;
            packets.Add(new LobbyPacket(stun.Address.ToString(), stun.Port, Stun.Request()));   // (ENet throws the answer away)
        }
        foreach (var guest in _guests.Values)
        {
            if (now >= guest.PunchUntil || now < guest.NextPunch)
                continue;
            guest.NextPunch = now + PunchSeconds;
            packets.AddRange(guest.Ways.Select(way => new LobbyPacket(way.Address.ToString(), way.Port, Nothing)));
        }
        return packets;
    }

    private void Hear(JsonElement said, double now)
    {
        string? token = LobbySaid.Text(said, "token");
        switch (LobbySaid.Text(said, "type"))
        {
            case "knock" when token is not null && LobbySaid.Text(said, "player") is { } player:
                var knock = new LobbyKnock(token, player, LobbySaid.Text(said, "seen"), LobbySaid.Text(said, "key"));
                if (Judge(knock) is { } refused)
                {
                    Refuse(token, refused);
                    break;
                }
                if (_guests.TryGetValue(token, out var again) && again.Knock.Player == player)
                {
                    // (Knocked again, as this connection is new and the answer may have gone with the one before.)
                    if (again.LetIn)
                        Say(new { type = "answer", token, ok = true });
                    else
                        Ask(token, again);
                    break;
                }
                var coming = _guests.Values.Where(g => !g.Arrived).ToList();
                if (again is not null || coming.Count >= MostGuests || coming.Count(g => g.Knock.Seen == knock.Seen) >= MostTogether)
                {
                    Say(new { type = "answer", token, ok = false, reason = "busy" });
                    break;
                }
                var come = _guests[token] = new Guest
                {
                    Knock = knock, Password = Door.Password, Number = JoinProof.Number(), LetIn = Door.Password is null,
                    Until = now + (Door.Password is null ? PlaceFor : AnswerFor),
                };
                if (come.LetIn)
                    Say(new { type = "answer", token, ok = true });
                else
                    Ask(token, come);
                break;
            case "proof" when token is not null && LobbySaid.Text(said, "proof") is { } proof:
                if (!_guests.TryGetValue(token, out var asked))
                {
                    // (Said again, as this connection is new and the no may have gone with the one before.)
                    Refuse(token, _refused.TryGetValue(token, out var no) ? no.Why : new LobbyRefusal(LobbyRefusal.Late));
                    break;
                }
                if (asked.LetIn)
                {
                    Say(new { type = "answer", token, ok = true });
                    break;
                }
                if (Door.Shut(asked.Knock.Seen))
                {
                    _guests.Remove(token);
                    Refuse(token, new LobbyRefusal(LobbyRefusal.TooManyTries));
                    break;
                }
                if (asked.Password != Door.Password || !Door.Takes(asked.Password!, proof, asked.Number, token, asked.Knock.Player, asked.Knock.Seen))
                {
                    _guests.Remove(token);
                    Refuse(token, new LobbyRefusal(LobbyRefusal.WrongPassword));
                    break;
                }
                (asked.LetIn, asked.Until) = (true, now + PlaceFor);
                Say(new { type = "answer", token, ok = true });
                break;
            case "guest" when token is not null && _guests.TryGetValue(token, out var guest) && guest.LetIn && guest.Ways.Count == 0 && said.TryGetProperty("place", out var at)
                              && LobbyPlace.Read(at) is { } place:
                Logged?.Invoke("The lobby: someone is on their way in");
                guest.Ways = place.Local.Prepend(place.Address).ToList();
                (guest.PunchUntil, guest.NextPunch, guest.Until) = (now + PunchFor, now, now + TokenFor);
                break;
        }
    }

    private void Ask(string token, Guest guest) =>
        Say(new { type = "ask", token, number = guest.Number, salt = guest.Password!.Salt, service = Door.Service });

    private void Refuse(string token, LobbyRefusal refused)
    {
        if (_refused.Count < MostGuests)
            _refused[token] = (refused, Clock() + PlaceFor);
        Logged?.Invoke($"The lobby: someone refused before they were told where this game is ({refused.Reason})");
        if (refused.Until is { } until)
            Say(new { type = "answer", token, ok = false, reason = refused.Reason, until = until.ToUnixTimeSeconds() });
        else
            Say(new { type = "answer", token, ok = false, reason = refused.Reason });
    }

    private void Say(object said)
    {
        lock (_lock)
            _out?.Writer.TryWrite(LobbySaid.Say(said));
    }

    // ------------------------------------------------------------ in the background

    private async Task Run(Socket socket)
    {
        var stop = _stop.Token;
        try
        {
            using (socket)
                await Prepare(socket, stop).ConfigureAwait(false);
            lock (_lock)
                _state = LobbyState.Asking;   // (the socket closed: the port is ENet's)
            await _listening.Task.WaitAsync(stop).ConfigureAwait(false);
            await Connect(stop).ConfigureAwait(false);
        }
        catch (LobbyException e)
        {
            Without(_network is { Card: not null } ? _network.Said(e) : e.Message);   // (one that isn't there, the host screen says by itself)
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // (The game is over.)
        }
        catch (Exception e)
        {
            Without($"The lobby service can't be used ({e.Message}).");   // (whatever it is, the game goes on without a code)
        }
    }

    private void Without(string why)
    {
        lock (_lock)
        {
            if (_code is not null)
                _told.Enqueue($"Friends can't join by this game's code any more. {why}");
            (_state, _code, _problem) = (LobbyState.None, null, why);
        }
        _log.Enqueue($"The lobby: no code for this game. {why}");
    }

    // The service's greeting, and from the game's own port its public address.
    private async Task Prepare(Socket socket, CancellationToken stop)
    {
        var greeting = await LobbyLine.Greet(_service, stop, _network?.From).ConfigureAwait(false);
        var server = await Stun.Find(greeting.Stun, stop).ConfigureAwait(false);
        var mine = server is null ? null : await Stun.Ask(socket, server, stop).ConfigureAwait(false);
        if (mine is null || !NetPlaces.IsPublic(mine.Address))
            throw new LobbyException(LobbyTrouble.NoAddress, "This computer's internet address couldn't be found.");
        lock (_lock)
            (_public, _stun) = (mine, server);
    }

    // The connection to the service, made again as it breaks.
    private async Task Connect(CancellationToken stop)
    {
        int broken = 0;
        while (true)
        {
            using var again = CancellationTokenSource.CreateLinkedTokenSource(stop);
            lock (_lock)
                _again = again;
            bool opened = false;
            try
            {
                using var line = await LobbyLine.Open(_service, "host", again.Token, _network?.From).ConfigureAwait(false);
                opened = await Talk(line, again).ConfigureAwait(false);
            }
            catch (LobbyException e) when (e.Trouble is LobbyTrouble.NoAnswer or LobbyTrouble.TooMany)
            {
                if (broken == 0)
                    _log.Enqueue($"The lobby: {e.Message}");
            }
            catch (OperationCanceledException) when (again.IsCancellationRequested && !stop.IsCancellationRequested)
            {
                continue;   // (the place has changed: at once)
            }
            finally
            {
                lock (_lock)
                    (_again, _out, _hosting) = (null, null, false);
            }
            stop.ThrowIfCancellationRequested();
            if (again.IsCancellationRequested)
                continue;
            if (opened)
                broken = 0;
            lock (_lock)
            {
                if (_code is not null)
                    (_state, _moved) = (LobbyState.Lost, true);
            }
            if (opened)
                _log.Enqueue("The lobby: the connection broke; making it again");
            await Task.Delay(TimeSpan.FromSeconds(Pauses[Math.Min(broken++, Pauses.Length - 1)]), stop).ConfigureAwait(false);
        }
    }

    // One connection, till it breaks: whether it had given a code.
    private async Task<bool> Talk(LobbyLine line, CancellationTokenSource again)
    {
        var sending = Channel.CreateUnbounded<string>();
        string? code, secret;
        LobbyPlace place;
        lock (_lock)
        {
            _out = sending;
            (code, secret) = (_code, _secret);
            place = LobbyPlace.Of(_public!, _port, _own, _saidRouter = Router, _network?.From ?? Stun.From(_stun!));
            sending.Writer.TryWrite(LobbySaid.Say(code is null ? new { type = "host", place = place.Said() } : new { type = "host", place = place.Said(), code, secret }));   // (before anything else that's said)
        }
        using var over = CancellationTokenSource.CreateLinkedTokenSource(again.Token);
        var writing = Write(line, sending.Reader, over);
        bool opened = false;
        try
        {
            while (true)
            {
                using var quiet = CancellationTokenSource.CreateLinkedTokenSource(over.Token);
                quiet.CancelAfter(Silent);
                string? text;
                try
                {
                    text = await line.Read(quiet.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return opened;   // (over, to be made anew, silent, or its sending failed)
                }
                if (text is null)
                {
                    if (line.Closed == 4001)
                        throw new LobbyException(LobbyTrouble.Refused, "Another copy of the game has taken this game's code.");
                    return opened;
                }
                if (text == "pong" || LobbySaid.Read(text) is not { } said)
                    continue;
                switch (LobbySaid.Text(said, "type"))
                {
                    case "hosting" when LobbySaid.Text(said, "code") is { } mine && JoinCode.TryParse(mine) is not null && LobbySaid.Text(said, "secret") is { } key:
                        opened = true;
                        bool other;
                        lock (_lock)
                        {
                            if (!_hosting && _game is { } game)
                                sending.Writer.TryWrite(Listed(game));   // (each connection asks for it itself)
                            other = _code != mine;
                            if (other && _code is not null)
                                _told.Enqueue($"This game's code is now {new JoinCode(mine, _service)}");
                            (_code, _secret, _state, _renew) = (mine, key, LobbyState.Open, _renew && !other);
                            _hosting = true;
                            if (_renew)
                                sending.Writer.TryWrite(LobbySaid.Say(new { type = "newcode" }));   // (asked for while there was no connection)
                            if (Router != _saidRouter)
                                again.Cancel();   // (opened meanwhile)
                        }
                        _log.Enqueue(other ? $"The lobby: this game's code is {JoinCode.Show(mine)}@{_service}" : "The lobby: connected again, the code as it was");
                        break;
                    case "listed":
                        Listed(LobbyListing.Listed);
                        break;
                    case "unlisted":
                        Listed(LobbySaid.Text(said, "reason") == "many" ? LobbyListing.Many : LobbyListing.Hidden);
                        break;
                    case "kept":
                        lock (_lock)
                            _renew = false;
                        _told.Enqueue("This game's code stays as it was: too many new ones were asked for just now.");
                        break;
                    case "refused":
                        switch (LobbySaid.Text(said, "reason"))
                        {
                            case "elsewhere":
                                throw new LobbyException(LobbyTrouble.Refused, code is null
                                    ? "This computer reaches the lobby service from another internet address than your friends would find it at (a VPN?)."
                                    : "Your internet address has changed. Host the game again for a new code.", code is null ? LobbyJoin.Elsewhere : null);
                            case "bad":
                                throw new LobbyException(LobbyTrouble.Refused, "The lobby service didn't understand this game.");
                        }
                        break;   // (late or slow: closed, and tried again)
                    default:
                        if (_heard.Count < MostHeard)
                            _heard.Enqueue(said);
                        break;
                }
            }
        }
        finally
        {
            sending.Writer.TryComplete();
            over.Cancel();
            await writing.ConfigureAwait(false);
        }
    }

    // Sends what's to be said, and a ping while there's nothing.
    private async Task Write(LobbyLine line, ChannelReader<string> sending, CancellationTokenSource over)
    {
        try
        {
            var ping = DateTime.UtcNow + PingEvery;
            while (true)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(over.Token);
                var left = ping - DateTime.UtcNow;
                wait.CancelAfter(left > TimeSpan.Zero ? left : TimeSpan.Zero);
                string text = "ping";
                try
                {
                    if (!await sending.WaitToReadAsync(wait.Token).ConfigureAwait(false))
                        return;
                    if (!sending.TryRead(out text!))
                        continue;
                }
                catch (OperationCanceledException) when (!over.IsCancellationRequested)
                {
                    ping = DateTime.UtcNow + PingEvery;
                }
                await line.Send(text, over.Token).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            over.Cancel();   // (broken: the reading stops too)
        }
    }

    /// <summary>The game is over: its connection ends, and with it the code leads nowhere.</summary>
    public void Dispose()
    {
        _stop.Cancel();
        // (Not waited for.)
    }
}
