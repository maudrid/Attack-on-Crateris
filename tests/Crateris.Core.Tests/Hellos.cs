// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Collections.Concurrent;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>A guest's hello as its game says it: then said again with what the host asks for, signed with the player's key.</summary>
internal static class Hellos
{
    private static readonly ConcurrentDictionary<string, PlayerKey> Keys = new();

    /// <summary>The key a player of this id has in the tests.</summary>
    public static PlayerKey KeyOf(string id) => Keys.GetOrAdd(id, _ => PlayerKey.Make());

    public static Protocol.Welcome? Greeted(this IHosted host, long peer, Protocol.Hello hello, int version = Protocol.Version,
        PlayerKey? key = null, string? password = null, string service = "")
    {
        key ??= KeyOf(hello.PlayerId);
        hello = hello with { Key = key.Public };
        var welcome = host.Hello(peer, Protocol.EncodeHandshake(hello, version));
        if (welcome is not { Result: JoinResult.Prove, Ask: { } ask })
            return welcome;
        Assert.False(host.InGame(peer));
        Assert.Equal(Protocol.WelcomeAction.Prove, Protocol.OnWelcome(Protocol.ReadWelcome(Protocol.EncodeHandshake(welcome, version), version), alreadyIn: false));
        var answer = JoinProof.Answer(hello, ask, key, password, service, out string? problem);
        Assert.Null(problem);
        return host.Hello(peer, Protocol.EncodeHandshake(answer!, version));
    }
}
