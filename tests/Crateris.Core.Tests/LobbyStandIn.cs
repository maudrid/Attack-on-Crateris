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
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crateris.Core.Net;

namespace Crateris.Core.Tests;

/// <summary>
/// A lobby service and a STUN server in the test's own hands: the game's
/// connections come out of <see cref="Next"/>, and the test says what the
/// service would (server/lobby/README.md, "What's said"; the real one is
/// tried by its own tests and tools/test_codes.py).
/// </summary>
internal sealed class LobbyStandIn : IDisposable
{
    private readonly TcpListener _http = new(IPAddress.Loopback, 0);
    private readonly Socket _stun = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly BlockingCollection<LobbyCaller> _callers = new();

    public LobbyStandIn()
    {
        _http.Start();
        Address = LobbyAddress.TryParse($"http://127.0.0.1:{((IPEndPoint)_http.LocalEndpoint).Port}")!;
        _stun.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        Greeting = $$"""{"service":"crateris-lobby","version":1,"stun":"127.0.0.1:{{((IPEndPoint)_stun.LocalEndPoint!).Port}}"}""";
        _ = Task.Run(Serve);
        _ = Task.Run(AnswerStun);
    }

    public LobbyAddress Address { get; }
    public string Greeting { get; set; }
    public int GreetingStatus { get; set; } = 200;
    /// <summary>What <c>GET /list</c> answers, and how often it was asked for.</summary>
    public string List { get; set; } = "{\"service\":\"crateris-lobby\",\"version\":1,\"games\":[]}";
    public int ListAsked { get; private set; }
    /// <summary>How often <c>GET /</c> was asked for.</summary>
    public int Greeted { get; private set; }
    /// <summary>How a WebSocket is answered instead of taken: 429.</summary>
    public int? Turned { get; set; }
    /// <summary>The questions not answered first.</summary>
    public int StunLost { get; set; }
    /// <summary>The address players are seen at.</summary>
    public string Seen { get; set; } = "203.0.113.9";
    public int StunAsked { get; private set; }
    public int LastStunPort { get; private set; }

    /// <summary>The game's next connection.</summary>
    public LobbyCaller Next() => _callers.TryTake(out var caller, 10_000) ? caller : throw new TimeoutException("No connection came.");

    public bool NoneComes(int ms) => !_callers.TryTake(out _, ms);

    private async Task Serve()
    {
        try
        {
            while (true)
            {
                var client = await _http.AcceptTcpClientAsync();
                _ = Task.Run(() => Serve(client));
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    private void Serve(TcpClient client)
    {
        try
        {
            var stream = client.GetStream();
            var asked = new StringBuilder();
            while (!asked.ToString().EndsWith("\r\n\r\n"))
                asked.Append(stream.ReadByte() is >= 0 and var b ? (char)b : throw new IOException());
            var lines = asked.ToString().Split("\r\n");
            string? key = lines.FirstOrDefault(l => l.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))?.Split(':')[1].Trim();
            if (key is not null && Turned is null)
            {
                string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
                _callers.Add(new LobbyCaller(client, WebSocket.CreateFromStream(stream, true, null, TimeSpan.Zero), lines[0].Split(' ')[1]));
                return;
            }
            bool list = lines[0].Split(' ')[1] == "/list";
            (ListAsked, Greeted) = (ListAsked + (list ? 1 : 0), Greeted + (list || key is not null ? 0 : 1));
            var body = Encoding.UTF8.GetBytes(list ? List : Greeting);
            stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 {(key is null ? GreetingStatus : Turned)} So\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
            stream.Write(body);
            client.Close();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
        }
    }

    private void AnswerStun()
    {
        var buffer = new byte[1500];
        try
        {
            while (true)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int length = _stun.ReceiveFrom(buffer, ref from);
                if (length != 20)
                    continue;
                LastStunPort = ((IPEndPoint)from).Port;
                if (++StunAsked > StunLost)
                    _stun.SendTo(StunAnswer(buffer.AsSpan(0, length), new IPEndPoint(IPAddress.Parse(Seen), LastStunPort)), from);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    public static byte[] StunAnswer(ReadOnlySpan<byte> request, IPEndPoint seen)
    {
        var answer = new byte[32];
        request.CopyTo(answer);
        (answer[0], answer[3]) = (1, 12);
        (answer[21], answer[23], answer[25]) = (0x20, 8, 1);
        answer[26] = (byte)(seen.Port >> 8 ^ 0x21);
        answer[27] = (byte)(seen.Port ^ 0x12);
        var ip = seen.Address.GetAddressBytes();
        for (int i = 0; i < 4; i++)
            answer[28 + i] = (byte)(ip[i] ^ request[4 + i]);
        return answer;
    }

    public void Dispose()
    {
        _http.Stop();
        _stun.Dispose();
    }
}

/// <summary>A game's connection to the <see cref="LobbyStandIn"/>.</summary>
internal sealed class LobbyCaller(TcpClient client, WebSocket socket, string path)
{
    public string Path { get; } = path;

    /// <summary>What the game says next (pings answered and passed over); null once it's gone.</summary>
    public JsonElement? Hear()
    {
        while (true)
        {
            string? text = HearText();
            if (text is null)
                return null;
            if (text == "ping")
            {
                Say("pong");
                continue;
            }
            return JsonDocument.Parse(text).RootElement;
        }
    }

    public string? HearText()
    {
        var buffer = new byte[8192];
        using var time = new CancellationTokenSource(10_000);
        try
        {
            var got = socket.ReceiveAsync(buffer, time.Token).GetAwaiter().GetResult();
            return got.MessageType == WebSocketMessageType.Close ? null : Encoding.UTF8.GetString(buffer, 0, got.Count);
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    public void Say(string text) => socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, default).Wait(10_000);

    public void Say(object said) => Say(JsonSerializer.Serialize(said));

    public void Close(int code) => socket.CloseOutputAsync((WebSocketCloseStatus)code, null, default).Wait(10_000);

    /// <summary>The connection gone without a word.</summary>
    public void Break() => client.Close();
}
