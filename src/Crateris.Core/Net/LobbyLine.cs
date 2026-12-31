// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace Crateris.Core.Net;

/// <summary>What's wrong with a lobby service, or with a join through it.</summary>
public enum LobbyTrouble
{
    /// <summary>Nothing answers there.</summary>
    NoAnswer,
    /// <summary>What answers isn't a lobby service.</summary>
    NotALobby,
    /// <summary>It's one for another version of the game.</summary>
    OtherVersion,
    /// <summary>A plain http:// address that isn't close to home.</summary>
    PlainFar,
    /// <summary>It answers no more for now: too many tries, or its day's allowance used up.</summary>
    TooMany,
    /// <summary>No STUN server said what this computer's public address is.</summary>
    NoAddress,
    /// <summary>The join, or the hosting, was refused.</summary>
    Refused,
}

/// <summary>A lobby service that can't be used, or a join it or the host refused, in the words the player is told.</summary>
public sealed class LobbyException : Exception
{
    public LobbyException(LobbyTrouble trouble, string message, string? reason = null) : base(message) => (Trouble, Reason) = (trouble, reason);

    public LobbyTrouble Trouble { get; }

    /// <summary>A refusal's own word.</summary>
    public string? Reason { get; }

    /// <summary>The same as the host's game would say it, joined by address: a password it needs or that was wrong, or a game to be tried again in a while; null for any other trouble.</summary>
    public World.JoinResult? Result => Reason switch
    {
        LobbyJoin.NeedsPassword => World.JoinResult.NeedsPassword,
        LobbyRefusal.WrongPassword => World.JoinResult.WrongPassword,
        LobbyRefusal.NotStarted => World.JoinResult.NotStarted,
        _ => null,
    };

    internal static LobbyException NoAnswer() => new(LobbyTrouble.NoAnswer, "The lobby service doesn't answer.");
}

/// <summary>What a service says it is: the STUN server its players ask.</summary>
public sealed record LobbyGreeting(string Stun);

/// <summary>
/// A WebSocket to a lobby service, over IPv4 (the address the service sees
/// is the one other games send to) and straight there, past any proxy; and
/// its greeting. One reads and one sends at a time.
/// </summary>
internal sealed class LobbyLine : IDisposable
{
    /// <summary>The version of what's said (server/lobby/README.md).</summary>
    public const int Version = 1;

    /// <summary>How long a service has to say what it is.</summary>
    public static readonly TimeSpan GreetTime = TimeSpan.FromSeconds(2);

    /// <summary>How long a WebSocket may take to open.</summary>
    public static readonly TimeSpan OpenTime = TimeSpan.FromSeconds(10);

    /// <summary>How long it has to say its list.</summary>
    public static readonly TimeSpan ListTime = TimeSpan.FromSeconds(5);

    // The longest message or greeting, and the longest list: a hundred games of the longest names, and some.
    private const int MostBytes = 8192, MostListBytes = 65536;

    private readonly ClientWebSocket _socket;
    private readonly HttpMessageInvoker _http;

    private LobbyLine(ClientWebSocket socket, HttpMessageInvoker http) => (_socket, _http) = (socket, http);

    /// <summary>The code the service closed it with (4000: refused, 4001: taken over by another connection), once it has.</summary>
    public int? Closed => (int?)_socket.CloseStatus;

    private static SocketsHttpHandler Handler(LobbyAddress service, IPAddress? from) => new()
    {
        UseProxy = false,
        UseCookies = false,
        AllowAutoRedirect = false,
        ConnectCallback = async (context, cancel) =>
        {
            var found = await NetPlaces.Resolve(context.DnsEndPoint.Host, cancel).ConfigureAwait(false);
            if (service.Plain && found.Length > 0 && !(found = found.Where(NetPlaces.IsNear).ToArray()).Any())
                throw new LobbyException(LobbyTrouble.PlainFar, "A lobby service without https has to be on your home network.");
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                if (from is not null && !found.All(IPAddress.IsLoopback))   // (the network chosen in Setup)
                    socket.Bind(new IPEndPoint(from, 0));
                await socket.ConnectAsync(found, context.DnsEndPoint.Port, cancel).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    // What went wrong, in the player's words: our own if it's among the causes, else that nothing answers.
    private static LobbyException Said(Exception e)
    {
        for (Exception? why = e; why is not null; why = why.InnerException)
            if (why is LobbyException ours)
                return ours;
        return LobbyException.NoAnswer();
    }

    /// <summary>Asks a service what it is; throws <see cref="LobbyException"/> if it isn't one this game can use.</summary>
    public static async Task<LobbyGreeting> Greet(LobbyAddress service, CancellationToken cancel, IPAddress? from = null)
    {
        var said = Known(await Get(service, service.Greeting, MostBytes, GreetTime, cancel, from).ConfigureAwait(false));
        return LobbySaid.Text(said, "stun") is { Length: > 0 } stun ? new LobbyGreeting(stun) : throw OtherVersion();
    }

    // What a lobby service of this version says on a page of its own.
    private static JsonElement Known(string text)
    {
        if (LobbySaid.Read(text) is not { } said || LobbySaid.Text(said, "service") != "crateris-lobby")
            throw new LobbyException(LobbyTrouble.NotALobby, "That isn't a lobby service.");
        return LobbySaid.Number(said, "version") == Version ? said : throw OtherVersion();
    }

    private static LobbyException OtherVersion() => new(LobbyTrouble.OtherVersion, "That lobby service is for another version of the game.");

    /// <summary>The service's list, as it says it; throws <see cref="LobbyException"/> if it can't be had, the service being one for another version among it.</summary>
    public static async Task<JsonElement> List(LobbyAddress service, CancellationToken cancel, IPAddress? from = null) =>
        Known(await Get(service, service.List, MostListBytes, ListTime, cancel, from).ConfigureAwait(false));   // (one request: a service has so many a day)

    // A page of the service's: its text, or empty for one that's no answer of a lobby's (too long, or not there).
    private static async Task<string> Get(LobbyAddress service, Uri page, int most, TimeSpan within, CancellationToken cancel, IPAddress? from)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        time.CancelAfter(within);
        try
        {
            using var http = new HttpClient(Handler(service, from)) { MaxResponseContentBufferSize = most };
            using var answer = await http.GetAsync(page, HttpCompletionOption.ResponseHeadersRead, time.Token).ConfigureAwait(false);
            if (answer.StatusCode == HttpStatusCode.TooManyRequests)
                throw TooMany();
            if ((int)answer.StatusCode >= 500)
                throw LobbyException.NoAnswer();
            if (answer.StatusCode != HttpStatusCode.OK)
                return "";
            try
            {
                await answer.Content.LoadIntoBufferAsync(most).WaitAsync(time.Token).ConfigureAwait(false);
                return await answer.Content.ReadAsStringAsync(time.Token).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                return "";   // (more than a lobby says: a page of someone's)
            }
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            throw Said(e);
        }
    }

    private static LobbyException TooMany() => new(LobbyTrouble.TooMany, "The lobby service is busy. Try again in a minute.");

    /// <summary>Opens one of a service's WebSockets; throws <see cref="LobbyException"/> if it can't.</summary>
    public static async Task<LobbyLine> Open(LobbyAddress service, string which, CancellationToken cancel, IPAddress? from = null)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        time.CancelAfter(OpenTime);
        var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.Zero;   // (a host says "ping" itself, which the service answers without waking)
        socket.Options.CollectHttpResponseDetails = true;
        var http = new HttpMessageInvoker(Handler(service, from));
        try
        {
            await socket.ConnectAsync(service.Socket(which), http, time.Token).ConfigureAwait(false);
            return new LobbyLine(socket, http);
        }
        catch (Exception e)
        {
            var status = socket.HttpStatusCode;
            socket.Dispose();
            http.Dispose();
            if (cancel.IsCancellationRequested)
                throw new OperationCanceledException(cancel);
            throw status == HttpStatusCode.TooManyRequests ? TooMany() : Said(e);
        }
    }

    /// <summary>Sends a message.</summary>
    public Task Send(string text, CancellationToken cancel) =>
        _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancel).WaitAsync(OpenTime, cancel);

    /// <summary>The next message, or null once it's closed (by the service, a break, or a message no lobby sends).</summary>
    public async Task<string?> Read(CancellationToken cancel)
    {
        var buffer = new byte[MostBytes];
        int length = 0;
        try
        {
            while (true)
            {
                var got = await _socket.ReceiveAsync(buffer.AsMemory(length), cancel).ConfigureAwait(false);
                if (got.MessageType == WebSocketMessageType.Close)
                    return null;
                length += got.Count;
                if (got.EndOfMessage)
                    return Encoding.UTF8.GetString(buffer, 0, length);
                if (length == buffer.Length)
                    return null;
            }
        }
        catch (Exception e) when (e is WebSocketException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Says it's leaving, if that can be said quickly.</summary>
    public async Task Leave()
    {
        try
        {
            using var time = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, time.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or IOException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            // (Gone already.)
        }
    }

    public void Dispose()
    {
        _socket.Dispose();
        _http.Dispose();
    }
}
