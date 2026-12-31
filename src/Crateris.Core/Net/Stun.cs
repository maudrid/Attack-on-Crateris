// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Crateris.Core.Net;

/// <summary>
/// Asks a STUN server (RFC 8489) for the public address and port this
/// computer's packets come from, as its router has them: of a port, before
/// ENet takes it (docs/plans/online-lobby.md, "How it works").
/// </summary>
public static class Stun
{
    /// <summary>The port a server without one is at.</summary>
    public const int DefaultPort = 3478;

    private const uint Cookie = 0x2112A442;

    // How long each asking waits for its answer, in milliseconds (packets get lost).
    private static readonly int[] Waits = { 400, 600, 1000, 1000 };

    /// <summary>A question: a binding request with a number of its own.</summary>
    public static byte[] Request()
    {
        var packet = new byte[20];
        BinaryPrimitives.WriteUInt16BigEndian(packet, 0x0001);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(4), Cookie);
        RandomNumberGenerator.Fill(packet.AsSpan(8));
        return packet;
    }

    /// <summary>The IPv4 address and port an answer to this question says, or null for anything else.</summary>
    public static IPEndPoint? Read(ReadOnlySpan<byte> answer, ReadOnlySpan<byte> request)
    {
        if (answer.Length < 20 || BinaryPrimitives.ReadUInt16BigEndian(answer) != 0x0101 || !answer[4..20].SequenceEqual(request[4..20]))
            return null;
        var rest = answer[20..Math.Min(answer.Length, 20 + BinaryPrimitives.ReadUInt16BigEndian(answer[2..]))];
        IPEndPoint? plain = null;
        while (rest.Length >= 4)
        {
            int type = BinaryPrimitives.ReadUInt16BigEndian(rest), length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (rest.Length < 4 + length)
                break;
            var value = rest.Slice(4, length);
            if (type is 0x0020 or 0x0001 && length >= 8 && value[1] == 1)
            {
                int port = BinaryPrimitives.ReadUInt16BigEndian(value[2..]);
                uint ip = BinaryPrimitives.ReadUInt32BigEndian(value[4..]);
                if (type == 0x0020)
                    (port, ip) = (port ^ (int)(Cookie >> 16), ip ^ Cookie);
                var bytes = new byte[4];
                BinaryPrimitives.WriteUInt32BigEndian(bytes, ip);
                if (type == 0x0020)   // (what a router can't have changed on the way, as some do an address they see)
                    return port == 0 ? null : new IPEndPoint(new IPAddress(bytes), port);
                plain = port == 0 ? null : new IPEndPoint(new IPAddress(bytes), port);
            }
            rest = rest[Math.Min(rest.Length, 4 + (length + 3) / 4 * 4)..];
        }
        return plain;
    }

    /// <summary>How long a server's name may take to be found.</summary>
    internal static readonly TimeSpan FindTime = TimeSpan.FromSeconds(3);

    /// <summary>A server's address from its name and port ("stun.example.org:3478"), or null if it has none, or none is found in time.</summary>
    public static async Task<IPEndPoint?> Find(string server, CancellationToken cancel)
    {
        int colon = server.LastIndexOf(':');
        int port = DefaultPort;
        if (colon >= 0 && (!int.TryParse(server.AsSpan(colon + 1), out port) || port is < 1 or > 65535))
            return null;
        try
        {
            var found = await NetPlaces.Resolve(colon < 0 ? server : server[..colon], cancel).WaitAsync(FindTime, cancel).ConfigureAwait(false);
            return found.Length > 0 ? new IPEndPoint(found[0], port) : null;
        }
        catch (Exception e) when (e is SocketException or ArgumentException or TimeoutException)
        {
            return null;
        }
    }

    /// <summary>Which of this computer's addresses its packets to there leave with, or null if there's no way there; nothing is sent.</summary>
    public static IPAddress? From(IPEndPoint there)
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(there);
            return ((IPEndPoint)socket.LocalEndPoint!).Address;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Asks from this socket (a bound IPv4 one) where its packets come from; null without an answer.</summary>
    public static async Task<IPEndPoint?> Ask(Socket socket, IPEndPoint server, CancellationToken cancel)
    {
        var request = Request();   // (the same each time: a late answer to the first is as good)
        var buffer = new byte[1500];
        foreach (int wait in Waits)
        {
            using var time = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            time.CancelAfter(wait);
            try
            {
                await socket.SendToAsync(request, SocketFlags.None, server, time.Token).ConfigureAwait(false);
                while (true)
                {
                    try
                    {
                        var got = await socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), time.Token).ConfigureAwait(false);
                        if (Read(buffer.AsSpan(0, got.ReceivedBytes), request) is { } mine)
                            return mine;
                    }
                    catch (SocketException e) when (e.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize)
                    {
                        // (Windows says so here of an earlier packet no one took, or of one too long: neither is the answer.)
                    }
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                // Not in time: asked again.
            }
            catch (SocketException)
            {
                await Task.Delay(wait, cancel).ConfigureAwait(false);   // (no way there just now)
            }
        }
        return null;
    }

    /// <summary>A UDP socket on this port (0: any), on one of this computer's addresses or (null) all, for <see cref="Ask"/>; closed, ENet can take the port. Throws <see cref="SocketException"/> if it's taken.</summary>
    public static Socket Open(int port, IPAddress? from = null)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(from ?? IPAddress.Any, port));
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
