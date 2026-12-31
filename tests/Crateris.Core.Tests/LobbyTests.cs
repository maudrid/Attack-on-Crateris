// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Crateris.Core.Data;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// Join codes, the game's side (docs/plans/online-lobby.md, items 3 and 4):
/// a service's address and a code as they're typed, the public address from
/// a STUN server, and the host's and the guest's talk with a service.
/// </summary>
[Trait("Topic", "net")]
public class LobbyTests : IDisposable
{
    private const string Secret = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ", Token = "0123456789abcdefghijkl";
    private static readonly string[] Own = { "127.0.0.1", "192.168.1.20", "fe80::1", "198.51.100.4", "172.17.0.1" };

    private readonly LobbyStandIn _service = new();
    private readonly List<LobbyHost> _hosts = new();
    private readonly List<string> _log = new();
    private double _now = 1000;

    public void Dispose()
    {
        foreach (var host in _hosts)
            host.Dispose();
        _service.Dispose();
    }

    // ------------------------------------------------------------ addresses and codes

    [Fact]
    public void TheNetworkChosenIsUsedIfItsThere()
    {
        var all = new[]
        {
            new NetworkCard("lo", new[] { "127.0.0.1", "::1" }), new NetworkCard("eth0", new[] { "fe80::1", "192.168.1.20", "192.168.1.21" }),
            new NetworkCard("wlan0", new[] { "169.254.3.4" }), new NetworkCard("eth1", new[] { "10.0.0.7" }, Up: false), new NetworkCard("docker0", new[] { "172.17.0.1" }),
        };
        Assert.Equal(new[] { "eth0", "docker0" }, NetworkUse.Usable(all).Select(c => c.Name));
        var one = new NetworkUse("ETH0", all);
        Assert.Equal((IPAddress.Parse("192.168.1.20"), false, null), (one.From, one.Missing, one.MissingText));
        Assert.Equal(new[] { "192.168.1.20" }, one.Addresses);
        foreach (string? none in new[] { null, "eth9", "wlan0", "eth1" })   // (none chosen, not there, there without an address, not connected)
        {
            var any = new NetworkUse(none, all);
            Assert.Equal((null, none is not null, 8), (any.From, any.Missing, any.Addresses.Count));
            Assert.Equal(any.MissingText, any.Hint);
        }
        // What it may be behind says so, in words for where it was chosen; what it can't be doesn't.
        var silent = LobbyException.NoAnswer();
        Assert.Equal("The lobby service doesn't answer. Only the network eth0 is used, as chosen in Setup: Automatic there may do better.", (one with { Chosen = "eth0" }).Said(silent));
        Assert.EndsWith("doesn't answer. Only the network eth0 is used, as --network says.", (one with { ForRun = true }).Said(silent));
        Assert.EndsWith("The network given with --network, eth9, isn't there now: any is used.", new NetworkUse("eth9", all, ForRun: true).Said(silent));
        Assert.Equal(silent.Message, new NetworkUse(null, all).Said(silent));
        Assert.NotNull(one.HintAt(new LobbyException(LobbyTrouble.Refused, "", LobbyJoin.Elsewhere)));
        foreach (var other in new[] { LobbyTrouble.OtherVersion, LobbyTrouble.NotALobby, LobbyTrouble.TooMany, LobbyTrouble.Refused })
            Assert.Equal("Why.", one.Said(new LobbyException(other, "Why.")));
        using var socket = Stun.Open(0, IPAddress.Loopback);
        Assert.Equal(IPAddress.Loopback, ((IPEndPoint)socket.LocalEndPoint!).Address);
    }

    [Fact]
    public void TheAddressAComputerGoesOutWithIsTheFirstOfItsPlace()
    {
        // (A computer with many networks of its own: containers' and virtual machines'.)
        var many = Enumerable.Range(1, 12).Select(n => $"172.{16 + n}.0.1").Append("192.168.1.20").ToArray();
        var at = IPEndPoint.Parse("203.0.113.9:24642");
        string[] Local(IPAddress? main, params string[] own) => LobbyPlace.Of(at, 7, own, main: main).Local.Select(l => l.ToString()).ToArray();
        var local = Local(IPAddress.Parse("192.168.1.20"), many);
        Assert.Equal((LobbyPlace.MostLocal, "192.168.1.20:7", "172.17.0.1:7"), (local.Length, local[0], local[1]));
        Assert.Single(local, "192.168.1.20:7");
        Assert.Equal(new[] { "10.0.0.7:7", "192.168.1.20:7" }, Local(IPAddress.Parse("10.0.0.7"), "192.168.1.20"));   // (one it's got since)
        Assert.Equal(new[] { "192.168.1.20:7" }, Local(IPAddress.Loopback, "192.168.1.20"));
        Assert.Equal(new[] { "192.168.1.20:7" }, Local(null, "192.168.1.20"));
        // A guest on the same computer, whose own they all are, tries it first; its public address after two of them.
        var host = LobbyPlace.Of(at, 7, many, main: IPAddress.Parse("192.168.1.20"));
        Assert.Equal(new[] { "192.168.1.20:7", "172.17.0.1:7", "203.0.113.9:24642", "203.0.113.9:24642" },
            LobbyJoin.Routes(host, LobbyPlace.Of(at, 8, many, main: IPAddress.Parse("192.168.1.20"))).Select(r => r.To.ToString()));
        // One on a home network wider than a /24, both computers with the same containers' networks; and one with an address likelier still.
        string[] Tried(string guest, params string[] hosts) => LobbyJoin.Routes(LobbyPlace.Of(at, 7, hosts, main: IPAddress.Parse(hosts[0])),
            LobbyPlace.Of(at, 8, new[] { "172.17.0.1", "172.18.0.1" }, main: IPAddress.Parse(guest))).Take(LobbyJoin.MostNear).Select(r => r.To.Address.ToString()).ToArray();
        Assert.Equal(new[] { "10.0.1.20", "172.17.0.1" }, Tried("10.0.2.30", "10.0.1.20", "172.17.0.1", "172.18.0.1"));
        Assert.Equal(new[] { "10.0.2.20", "10.8.0.5" }, Tried("10.0.2.30", "10.8.0.5", "172.17.0.1", "10.0.2.20"));   // (the host on a VPN)
        Assert.Empty(LobbyJoin.Routes(new LobbyPlace(at, null, Array.Empty<IPEndPoint>()), host).Where(r => r.To.Port != 24642));
        Assert.Equal(IPAddress.Loopback, Stun.From(new IPEndPoint(IPAddress.Loopback, 9)));
    }

    [Theory]
    [InlineData("lobby.example.org", "lobby.example.org")]
    [InlineData("  https://Lobby.Example.ORG/ ", "lobby.example.org")]
    [InlineData("HTTPS://lobby.example.org:443", "lobby.example.org")]
    [InlineData("lobby.example.org:8443/Games/", "lobby.example.org:8443/Games")]
    [InlineData("http://192.168.1.5:8787", "http://192.168.1.5:8787")]
    [InlineData("http://192.168.1.5:80/", "http://192.168.1.5")]
    [InlineData("lobby.example.org:80", "lobby.example.org:80")]
    [InlineData("bücher.example", "xn--bcher-kva.example")]
    [InlineData("localhost:8787", "localhost:8787")]
    public void AServicesAddressHasOneForm(string typed, string form)
    {
        var address = LobbyAddress.TryParse(typed);
        Assert.Equal(form, address?.ToString());
        Assert.Equal(address, LobbyAddress.TryParse(form));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://")]
    [InlineData("ftp://lobby.example.org")]
    [InlineData("lobby.example.org:0")]
    [InlineData("lobby.example.org:")]
    [InlineData("lobby.example.org:99999")]
    [InlineData("two words")]
    [InlineData("me@lobby.example.org")]
    [InlineData("lobby.example.org/?a=b")]
    [InlineData("[::1]:8787")]
    [InlineData("::1")]
    [InlineData(":8787")]
    [InlineData("/lobby")]
    public void WhatIsntAnAddressIsnt(string? typed) => Assert.Null(LobbyAddress.TryParse(typed));

    [Fact]
    public void AnAddressSaysWhereItsPagesAre()
    {
        var address = LobbyAddress.TryParse("lobby.example.org/games")!;
        Assert.Equal("https://lobby.example.org/games/", address.Greeting.ToString());
        Assert.Equal("wss://lobby.example.org/games/host", address.Socket("host").ToString());
        Assert.Equal("ws://192.168.1.5:8787/join", LobbyAddress.TryParse("http://192.168.1.5:8787")!.Socket("join").ToString());
        Assert.True(LobbyAddress.TryParse("http://127.0.0.1:8787")!.IsThisComputer);
        Assert.True(LobbyAddress.TryParse("LOCALHOST")!.IsThisComputer);
        Assert.False(address.IsThisComputer);
    }

    [Theory]
    [InlineData("K7M2QX", "K7M 2QX")]
    [InlineData(" k7m-2qx ", "K7M 2QX")]
    [InlineData("k7m 2qx@Lobby.example.org/", "K7M 2QX@lobby.example.org")]
    [InlineData("K7M 2QX @ http://192.168.1.5:8787", "K7M 2QX@http://192.168.1.5:8787")]
    public void ACodeIsTakenAsItsTyped(string typed, string shown)
    {
        var code = JoinCode.TryParse(typed);
        Assert.Equal(shown, code?.ToString());
        Assert.Equal("K7M2QX", code!.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("K7M2Q")]
    [InlineData("K7M2QXX")]
    [InlineData("K7M2QA")]
    [InlineData("K7M201")]
    [InlineData("K7M2QX@")]
    [InlineData("K7M2QX@two words")]
    [InlineData("192.168.1.20")]
    public void WhatIsntACodeIsnt(string typed) => Assert.Null(JoinCode.TryParse(typed));

    [Fact]
    public void AddressesAreAHomesOrPublicOrNeither()
    {
        foreach (var near in new[] { "10.1.2.3", "172.16.0.1", "172.31.255.1", "192.168.1.1", "169.254.3.4", "127.0.0.1", "::1", "fd00::1", "::ffff:192.168.1.1" })
            Assert.True(NetPlaces.IsNear(IPAddress.Parse(near)) && !NetPlaces.IsPublic(IPAddress.Parse(near)), near);
        foreach (var far in new[] { "203.0.113.9", "172.32.0.1", "8.8.8.8", "100.63.0.1" })
            Assert.True(!NetPlaces.IsNear(IPAddress.Parse(far)) && NetPlaces.IsPublic(IPAddress.Parse(far)), far);
        foreach (var neither in new[] { "0.0.0.0", "100.64.0.1", "224.0.0.1", "255.255.255.255", "2001:db8::1" })
            Assert.True(!NetPlaces.IsNear(IPAddress.Parse(neither)) && !NetPlaces.IsPublic(IPAddress.Parse(neither)), neither);
        Assert.Equal(new IPEndPoint(IPAddress.Parse("203.0.113.9"), 24642), NetPlaces.Endpoint("203.0.113.9:24642"));
        foreach (var bad in new[] { null, "", "203.0.113.9", "203.0.113.9:0", "203.0.113.9:70000", "1.2:80", "[::1]:80", "a.b.c.d:1", ":80", "203.0.113.9:+80" })
            Assert.Null(NetPlaces.Endpoint(bad));
    }

    // ------------------------------------------------------------ STUN

    [Fact]
    public void AStunAnswerIsReadAsTheStandardsExample()
    {
        // RFC 5769, 2.2: a sample IPv4 response.
        var answer = Convert.FromHexString("0101003c2112a442b7e7a701bc34d686fa87dfae8022000b7465737420766563746f7220002000080001a147e112a643"
                                           + "000800142b91f599fd9e90c38c7489f92af9ba53f06be7d780280004c07d4c96");
        var request = new byte[20];
        answer.AsSpan(4, 16).CopyTo(request.AsSpan(4));
        Assert.Equal("192.0.2.1:32853", Stun.Read(answer, request)?.ToString());
        Assert.Null(Stun.Read(answer, Stun.Request()));   // another's
        for (int length = 0; length < 48; length++)
            Assert.Null(Stun.Read(answer.AsSpan(0, length), request));
        // An old server's, the address as it is.
        var plain = new byte[32];
        request.CopyTo(plain.AsSpan());
        new byte[] { 0x01, 0x01, 0, 12 }.CopyTo(plain, 0);
        new byte[] { 0x00, 0x01, 0, 8, 0, 1, 0x60, 0x42, 203, 0, 113, 9 }.CopyTo(plain, 20);
        Assert.Equal("203.0.113.9:24642", Stun.Read(plain, request)?.ToString());
    }

    [Fact]
    public async Task ALostStunPacketIsAskedAgain()
    {
        _service.StunLost = 2;
        using var socket = Stun.Open(0);
        var server = await Stun.Find(StunOf(_service.Greeting), default);
        var mine = await Stun.Ask(socket, server!, default);
        Assert.Equal($"203.0.113.9:{((IPEndPoint)socket.LocalEndPoint!).Port}", mine?.ToString());
        Assert.Equal(3, _service.StunAsked);
        Assert.Null(await Stun.Find("127.0.0.1:x", default));
        Assert.Null(await Stun.Find("127.0.0.1:0", default));
        Assert.Equal(Stun.DefaultPort, (await Stun.Find("127.0.0.1", default))!.Port);
    }

    private static string StunOf(string greeting) => JsonDocument.Parse(greeting).RootElement.GetProperty("stun").GetString()!;

    // ------------------------------------------------------------ the host

    private LobbyHost Host(Action<LobbyHost>? with = null)
    {
        var host = new LobbyHost(_service.Address, 0, Own) { Clock = () => _now, PingEvery = TimeSpan.FromSeconds(30), Pauses = new[] { 0.05 } };
        host.Logged += _log.Add;
        with?.Invoke(host);
        _hosts.Add(host);
        return host;
    }

    private static void Until(Func<bool> done, string what)
    {
        for (int i = 0; i < 1000; i++)
        {
            if (done())
                return;
            Thread.Sleep(10);
        }
        Assert.Fail($"Not in 10 s: {what}");
    }

    // A host that has its code, on the connection given back.
    private (LobbyHost Host, LobbyCaller Line) Hosting(Action<LobbyHost>? with = null)
    {
        var host = Host(with);
        Until(() => host.PortFree, "the port is ENet's");
        host.Listening();
        var line = _service.Next();
        Assert.Equal("host", line.Hear()!.Value.GetProperty("type").GetString());
        line.Say(new { type = "hosting", code = "K7M2QX", secret = Secret, seen = "203.0.113.9" });
        Until(() => host.State == LobbyState.Open, "it has a code");
        return (host, line);
    }

    // Polls till there's something to send but what keeps the router's opening.
    private static List<LobbyPacket> Punches(LobbyHost host) => host.Poll().Where(p => p.Bytes.Length == 1).ToList();

    private static string KeyOf(string player) => Hellos.KeyOf(player).Public;

    private void Knock(LobbyHost host, LobbyCaller line, string player, string seen = "203.0.113.77", string token = Token) =>
        Say(host, line, new { type = "knock", token, player = LobbyKnock.Hash(token, player), key = LobbyKnock.Hash(token, KeyOf(player)), seen });

    // The service says something, and the host's game answers it.
    private void Say(LobbyHost host, LobbyCaller line, object said)
    {
        line.Say(said);
        JsonElement? answer = null;
        var hearing = Task.Run(() => answer = line.Hear());
        Until(() => { host.Poll(); return hearing.IsCompleted; }, "the knock is answered");
        Answer = answer!.Value;
    }

    private JsonElement Answer { get; set; }

    [Fact]
    public void AHostGetsACodeAndLetsAGuestIn()
    {
        var host = Host();
        Until(() => host.PortFree, "the port is ENet's");
        Assert.Empty(host.Poll());   // (nothing to send from yet)
        Assert.True(_service.NoneComes(100), "the code isn't asked for before the game listens");
        host.Listening();
        var line = _service.Next();
        Assert.Equal("/host", line.Path);
        var said = line.Hear()!.Value;
        Assert.False(said.TryGetProperty("code", out _));
        var place = said.GetProperty("place");
        Assert.Equal($"203.0.113.9:{_service.LastStunPort}", place.GetProperty("address").GetString());
        Assert.Equal(new[] { "192.168.1.20:0", "172.17.0.1:0" }, place.GetProperty("local").EnumerateArray().Select(l => l.GetString()));   // (the test's port is 0)
        Assert.False(place.TryGetProperty("router", out _));
        line.Say(new { type = "hosting", code = "K7M2QX", secret = Secret, seen = "203.0.113.9" });
        Until(() => host.State == LobbyState.Open, "it has a code");
        Assert.Equal("K7M2QX", host.Code);

        var kept = Assert.Single(host.Poll());   // the router's opening kept
        Assert.Equal((StunOf(_service.Greeting), 20), ($"{kept.Address}:{kept.Port}", kept.Bytes.Length));
        Assert.Contains(_log, l => l.Contains($"K7M 2QX@{_service.Address}"));
        _now += LobbyHost.KeepSeconds - 1;
        Assert.Empty(host.Poll());
        _now += 1;
        Assert.Single(host.Poll());

        Knock(host, line, "guest-1");
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        Assert.Equal(Token, Answer.GetProperty("token").GetString());
        Assert.Empty(Punches(host));   // (where they are isn't known yet)
        line.Say(new { type = "guest", token = Token, place = new { address = "203.0.113.77:5000", local = new[] { "192.168.1.30:5000", "127.0.0.1:5000", "8.8.8.8:53" } } });
        List<LobbyPacket> sent = new();
        Until(() => (sent = Punches(host)).Count > 0, "packets go to the guest");
        Assert.Equal(new[] { "203.0.113.77:5000", "192.168.1.30:5000" }, sent.Select(p => $"{p.Address}:{p.Port}"));   // (nowhere a lobby shouldn't send them)
        Assert.Empty(Punches(host));
        _now += LobbyHost.PunchSeconds + 0.01;
        Assert.Equal(2, Punches(host).Count);

        Assert.Null(host.Introduced(Token, "guest-2", KeyOf("guest-2")));
        Assert.Null(host.Introduced(Token, "guest-1", KeyOf("guest-2")));
        Assert.Null(host.Introduced("other", "guest-1", KeyOf("guest-1")));
        _now += 1;
        Assert.NotEmpty(Punches(host));
        Assert.Null(host.Introduced(Token, "guest-1", KeyOf("guest-1"))!.Knows);
        _now += 1;
        Assert.Empty(Punches(host));   // there: no more
        _now += LobbyHost.TokenFor;
        Assert.Null(host.Introduced(Token, "guest-1", KeyOf("guest-1")));
    }

    [Fact]
    public void PacketsForAGuestWhoNeverComesEnd()
    {
        var (host, line) = Hosting();
        Knock(host, line, "guest-1");
        line.Say(new { type = "guest", token = Token, place = new { address = "203.0.113.77:5000", local = Array.Empty<string>() } });
        Until(() => Punches(host).Count > 0, "packets go to the guest");
        _now += LobbyHost.PunchFor - 1;
        Assert.Single(Punches(host));
        _now += 1;
        Assert.Empty(Punches(host));
    }

    [Fact]
    public void AGuestTheHostHasBannedIsToldSoAndNotWhereItIs()
    {
        var until = DateTimeOffset.FromUnixTimeSeconds(4_000_000_000);
        var (host, line) = Hosting(h => h.Judge = k => k.Is("bad") ? new LobbyRefusal(LobbyRefusal.Banned, until)
            : k.Seen == "203.0.113.66" ? new LobbyRefusal(LobbyRefusal.AddressBanned) : null);
        Knock(host, line, "bad");
        Assert.Equal((false, "banned", 4_000_000_000), (Answer.GetProperty("ok").GetBoolean(), Answer.GetProperty("reason").GetString(), Answer.GetProperty("until").GetInt64()));
        Assert.Null(host.Introduced(Token, "bad", KeyOf("bad")));
        Knock(host, line, "good", "203.0.113.66");
        Assert.Equal("addressbanned", Answer.GetProperty("reason").GetString());
        Assert.False(Answer.TryGetProperty("until", out _));
        Knock(host, line, "good");
        Assert.True(Answer.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void AGamesPasswordIsAskedForFirst()
    {
        var door = new HostDoor { Service = "lobby.example.org" };
        door.Lock("correct horse");
        var (host, line) = Hosting(h => h.Door = door);
        string who = LobbyKnock.Hash(Token, "guest-1");
        string Proof(string word) => JoinProof.Password(GamePassword.Stretch(word, Answer.GetProperty("salt").GetString()!),
            Answer.GetProperty("number").GetString()!, Token, "lobby.example.org", who);

        Knock(host, line, "guest-1");
        Assert.Equal(("ask", Token, "lobby.example.org"), (Answer.GetProperty("type").GetString(), Answer.GetProperty("token").GetString(), Answer.GetProperty("service").GetString()));
        string number = Answer.GetProperty("number").GetString()!;
        Assert.Null(host.Introduced(Token, "guest-1", KeyOf("guest-1")));   // (not in yet)
        Knock(host, line, "guest-1");   // again, as a new connection has it: the same question
        Assert.Equal(number, Answer.GetProperty("number").GetString());
        Say(host, line, new { type = "proof", token = Token, proof = Proof("wrong horse") });
        Assert.Equal((false, "wrongpassword"), (Answer.GetProperty("ok").GetBoolean(), Answer.GetProperty("reason").GetString()));
        // The same answer again, as a new connection has it when the host's went with the one before: said again, the yes too.
        Say(host, line, new { type = "proof", token = Token, proof = "whatever" });
        Assert.Equal((false, "wrongpassword"), (Answer.GetProperty("ok").GetBoolean(), Answer.GetProperty("reason").GetString()));
        Say(host, line, new { type = "proof", token = "unheardof", proof = "whatever" });
        Assert.Equal("late", Answer.GetProperty("reason").GetString());

        Knock(host, line, "guest-1");
        Assert.NotEqual(number, Answer.GetProperty("number").GetString());
        Say(host, line, new { type = "proof", token = Token, proof = Proof("correct horse") });
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        Say(host, line, new { type = "proof", token = Token, proof = "whatever" });
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        Assert.Same(door.Password, host.Introduced(Token, "guest-1", KeyOf("guest-1"))!.Knows);
        // Changed while one's asked: the old one's answer is wrong.
        Knock(host, line, "guest-1", token: Token[1..] + "z");
        door.Lock("battery staple");
        Say(host, line, new { type = "proof", token = Token[1..] + "z", proof = Proof("correct horse") });
        Assert.False(Answer.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void TheWrongTriesOfThoseAskedAlreadyCountToo()
    {
        var door = new HostDoor { Service = "lobby.example.org" };
        door.Lock("correct horse");
        var (host, line) = Hosting(h => h.Door = door);
        var tokens = Enumerable.Range(0, 2).Select(i => Token[1..] + i).ToArray();
        foreach (string token in tokens)
            Knock(host, line, "guest-1", token: token);
        for (int i = 1; i < HostDoor.MostWrong; ++i)
            door.Takes(door.Password!, "wrong", "", "", "", "203.0.113.77");
        Say(host, line, new { type = "proof", token = tokens[0], proof = "wrong" });
        Assert.Equal("wrongpassword", Answer.GetProperty("reason").GetString());
        string right = JoinProof.Password(GamePassword.Stretch("correct horse", door.Password!.Salt), "", tokens[1], "lobby.example.org", "");
        Say(host, line, new { type = "proof", token = tokens[1], proof = right });
        Assert.Equal("tries", Answer.GetProperty("reason").GetString());
        Assert.True(door.Shut("203.0.113.77"));
    }

    [Fact]
    public void AYesThatWasLostIsSaidAgainAndNoOneTakesEveryPlace()
    {
        var (host, line) = Hosting();
        Knock(host, line, "guest-1");
        Knock(host, line, "guest-1");   // (the answer went with the connection before)
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        string Other(int n) => Token[..^2] + n.ToString("00");
        for (int i = 1; i < LobbyHost.MostTogether; ++i)
        {
            Knock(host, line, "guest-1", token: Other(i));
            Assert.True(Answer.GetProperty("ok").GetBoolean());
        }
        Knock(host, line, "guest-1", token: Other(90));
        Assert.Equal("busy", Answer.GetProperty("reason").GetString());
        Knock(host, line, "guest-2", "203.0.113.78", Other(91));
        Assert.True(Answer.GetProperty("ok").GetBoolean());   // (someone elsewhere)
        // One who arrived takes no place, nor for long one who never says where they are.
        Assert.NotNull(host.Introduced(Token, "guest-1", KeyOf("guest-1")));
        Knock(host, line, "guest-1", token: Other(92));
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        _now += LobbyHost.PlaceFor;
        Knock(host, line, "guest-1", token: Other(93));
        Assert.True(Answer.GetProperty("ok").GetBoolean());
        // Nor those on their way in by a code that's changed.
        for (int i = 1; i < LobbyHost.MostTogether; ++i)
            Knock(host, line, "guest-1", token: Other(i));
        Assert.True(host.NewCode());
        Assert.Equal("newcode", line.Hear()!.Value.GetProperty("type").GetString());
        Knock(host, line, "guest-1", token: Other(94));
        Assert.True(Answer.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void ABrokenConnectionIsMadeAgainWithTheSameCode()
    {
        var (host, line) = Hosting();
        Assert.False(host.MayNotWork);
        line.Break();
        var again = _service.Next();
        var said = again.Hear()!.Value;
        Assert.Equal(("K7M2QX", Secret), (said.GetProperty("code").GetString(), said.GetProperty("secret").GetString()));
        Assert.Equal((LobbyState.Lost, "K7M2QX", true), (host.State, host.Code, host.MayNotWork));
        again.Say(new { type = "hosting", code = "BBBBBB", secret = Secret, seen = "203.0.113.9" });   // (the old one wasn't kept)
        Until(() => host.State == LobbyState.Open, "it has a code again");
        Assert.Equal("BBBBBB", host.Code);

        // Refused as late: tried again too; from another address than before: no more.
        again.Say(new { type = "refused", reason = "late" });
        again.Close(4000);
        var third = _service.Next();
        Assert.Equal("BBBBBB", third.Hear()!.Value.GetProperty("code").GetString());
        third.Say(new { type = "refused", reason = "elsewhere" });
        Until(() => host.State == LobbyState.None, "no code any more");
        Assert.StartsWith("Your internet address has changed.", host.Problem);
        Assert.Null(host.Code);
        Assert.True(_service.NoneComes(200));
    }

    [Fact]
    public void AHostsTroubleSaysTheNetworkChosenOnce()
    {
        string? Trouble(NetworkUse network, bool hadACode = false)
        {
            using var host = new LobbyHost(_service.Address, 0, Own, network) { Clock = () => _now, Pauses = new[] { 0.05 } };
            host.Listening();
            var line = _service.Next();
            line.Hear();
            if (hadACode)
            {
                line.Say(new { type = "hosting", code = "K7M2QX", secret = Secret, seen = "203.0.113.9" });
                Until(() => host.State == LobbyState.Open, "it has a code");
                line.Break();
                (line = _service.Next()).Hear();
            }
            line.Say(new { type = "refused", reason = "elsewhere" });
            Until(() => host.State == LobbyState.None, "no code");
            return host.Problem;
        }
        const string why = "This computer reaches the lobby service from another internet address than your friends would find it at (a VPN?).";
        Assert.Equal(why, Trouble(new NetworkUse("gone", Array.Empty<NetworkCard>())));   // (the host screen has a note of its own for it)
        var mine = new NetworkUse("eth0", new[] { new NetworkCard("eth0", new[] { $"{Stun.From(new IPEndPoint(IPAddress.Parse("203.0.113.1"), 9))}" }) });
        if (mine.Card is null)
            return;   // (this computer is on no network that can be chosen)
        Assert.StartsWith($"{why} Only the network eth0 is used", Trouble(mine));
        Assert.Equal("Your internet address has changed. Host the game again for a new code.", Trouble(mine, hadACode: true));   // (not the choice's doing)
    }

    [Fact]
    public void ACodeTakenByAnotherCopyIsLetGo()
    {
        var (host, line) = Hosting();
        line.Close(4001);
        Until(() => host.State == LobbyState.None, "no code any more");
        Assert.True(_service.NoneComes(200));
    }

    [Fact]
    public void ASilentServiceIsLeftAndPingsKeepAHeardOne()
    {
        var (host, line) = Hosting(h => (h.PingEvery, h.Silent) = (TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500)));
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal("ping", line.HearText());
            line.Say("pong");
        }
        Assert.Equal((LobbyState.Open, false), (host.State, host.MayNotWork));
        Assert.Equal("ping", line.HearText());   // not answered from here on
        Assert.Equal("K7M2QX", _service.Next().Hear()!.Value.GetProperty("code").GetString());
    }

    [Fact]
    public void AnOpenedRouterPortIsSaidToTheServiceIfItsAWayIn()
    {
        var (host, _) = Hosting();
        host.RouterOpened(24642, "100.64.0.7");   // (another router before it)
        host.RouterOpened(_service.LastStunPort, "203.0.113.9");   // (the way there is already)
        Assert.True(_service.NoneComes(200));
        host.RouterOpened(24642, "203.0.113.9");
        var again = _service.Next();
        var said = again.Hear()!.Value;
        Assert.Equal((24642, "K7M2QX"), (said.GetProperty("place").GetProperty("router").GetInt32(), said.GetProperty("code").GetString()));
        Assert.False(host.MayNotWork);   // (nothing broke)
    }

    [Fact]
    public void ARouterPortOpenedAsTheCodeIsAskedForIsSaidToo()
    {
        var host = Host();
        Until(() => host.PortFree, "the port is ENet's");
        host.Listening();
        var line = _service.Next();
        Assert.False(line.Hear()!.Value.GetProperty("place").TryGetProperty("router", out _));
        host.RouterOpened(24642, "203.0.113.9");
        line.Say(new { type = "hosting", code = "K7M2QX", secret = Secret, seen = "203.0.113.9" });
        Assert.Equal(24642, _service.Next().Hear()!.Value.GetProperty("place").GetProperty("router").GetInt32());
    }

    [Fact]
    public void WhateverTheServiceSaysTheGameSendsOnlySoMuch()
    {
        var (host, line) = Hosting();
        double now = 1000;
        host.Clock = () => now;
        var place = new { address = "198.51.100.7:4000", local = Array.Empty<string>() };
        for (int i = 0; i < 100; i++)
        {
            line.Say(new { type = "knock", token = $"t{i}", player = "p", seen = $"198.51.100.{i / LobbyHost.MostTogether}" });
            line.Say(new { type = "guest", token = $"t{i}", place });
        }
        var answers = new List<bool>();
        for (int i = 0; i < 100; i++)
        {
            Task<JsonElement?> heard = Task.Run(line.Hear);
            Until(() => { host.Poll(); return heard.IsCompleted; }, "it's answered");
            answers.Add(heard.Result!.Value.GetProperty("ok").GetBoolean());
        }
        Assert.Equal(LobbyHost.MostGuests, answers.Count(ok => ok));
        // Said where they are once more: they've had their packets.
        for (int i = 0; i < 100; i++)
            line.Say(new { type = "guest", token = $"t{i}", place });
        int sent = 0;
        for (int i = 0; i < 2 * LobbyHost.PunchFor / LobbyHost.PunchSeconds; i++, now += LobbyHost.PunchSeconds)
            sent += host.Poll().Count(p => p.Address == "198.51.100.7");
        Assert.InRange(sent, 1, LobbyHost.MostGuests * (int)(LobbyHost.PunchFor / LobbyHost.PunchSeconds + 2));
    }

    [Fact]
    public void WhatIsntTextIsPassedOver()
    {
        var (host, line) = Hosting();
        line.Say("""{"type":"knock","token":"\ud800","player":"x"}""");
        line.Say("""{"type":"\ud800"}""");
        line.Say(new { type = "knock", token = "t", player = "p" });
        Task<JsonElement?> heard = Task.Run(line.Hear);
        Until(() => { host.Poll(); return heard.IsCompleted; }, "the next is answered");
        Assert.Equal("t", heard.Result!.Value.GetProperty("token").GetString());
        Assert.Null(LobbyPlace.Read(LobbySaid.Read("""{"address":"\ud800"}""")!.Value));
        Assert.Empty(LobbyPlace.Read(LobbySaid.Read("""{"address":"203.0.113.9:1","local":["\ud800"]}""")!.Value)!.Local);
    }

    [Fact]
    public void ANewCodeIsAskedFor()
    {
        var (host, line) = Hosting();
        Assert.False(Host().NewCode());   // (one that has none)
        var told = new List<string>();
        host.Told += told.Add;
        Assert.True(host.NewCode());
        Assert.Equal("newcode", line.Hear()!.Value.GetProperty("type").GetString());
        line.Say(new { type = "hosting", code = "BBBBBB", secret = Secret, seen = "203.0.113.9" });
        Until(() => host.Code == "BBBBBB", "it has the new one");
        host.NewCode();
        line.Hear();
        line.Say(new { type = "kept", code = "BBBBBB" });
        Until(() => { host.Poll(); return told.Count == 2; }, "it's said");
        Assert.Equal((LobbyState.Open, "BBBBBB"), (host.State, host.Code));
        Assert.Equal(new[] { $"This game's code is now BBB BBB@{_service.Address}", "This game's code stays as it was: too many new ones were asked for just now." }, told);
    }

    [Fact]
    public void ANewCodeWantedWhileTheConnectionsBrokenIsAskedForAfter()
    {
        var (host, line) = Hosting();
        line.Break();
        var again = _service.Next();
        again.Hear();
        Assert.True(host.NewCode());
        again.Say(new { type = "hosting", code = "K7M2QX", secret = Secret, seen = "203.0.113.9" });
        Assert.Equal("newcode", again.Hear()!.Value.GetProperty("type").GetString());
        again.Say(new { type = "hosting", code = "BBBBBB", secret = Secret, seen = "203.0.113.9" });
        Until(() => host.Code == "BBBBBB", "it has the new one");
        // No more after that, and that a code's no good any more is told too.
        var told = new List<string>();
        host.Told += told.Add;
        again.Break();
        var third = _service.Next();
        third.Hear();
        third.Say(new { type = "refused", reason = "elsewhere" });
        Until(() => { host.Poll(); return told.Count == 2; }, "it's told");
        Assert.StartsWith("Friends can't join by this game's code any more. Your internet address has changed.", told[1]);
    }

    private static readonly LobbyGame Mine = new("Zelnick", GameMode.Story, 2156, 1, 4, true, Protocol.Version);

    [Fact]
    public void AGameIsListedAndEachChangeSaid()
    {
        var (host, line) = Hosting(h => h.List(Mine));   // (wanted before there was a connection)
        var told = new List<string>();
        host.Told += told.Add;
        var said = line.Hear()!.Value;
        Assert.Equal("list", said.GetProperty("type").GetString());
        Assert.Equal($$$"""{"name":"Zelnick","kind":"story","players":1,"seats":4,"password":true,"protocol":{{{Protocol.Version}}},"year":2156}""", said.GetProperty("game").GetRawText());
        Assert.Equal(LobbyListing.Asked, host.Listing);
        line.Say(new { type = "listed" });
        Until(() => host.Listing == LobbyListing.Listed, "it's listed");
        host.List(Mine with { });   // the same: nothing said
        host.List(Mine with { Mode = GameMode.Melee, Players = 2 });
        said = line.Hear()!.Value.GetProperty("game");
        Assert.Equal(("melee", 2, false), (said.GetProperty("kind").GetString(), said.GetProperty("players").GetInt32(), said.TryGetProperty("year", out _)));
        // A new code keeps it listed; a new connection asks again.
        host.NewCode();
        Assert.Equal("newcode", line.Hear()!.Value.GetProperty("type").GetString());
        line.Say(new { type = "hosting", code = "BBBBBB", secret = Secret, seen = "203.0.113.9" });
        Until(() => host.Code == "BBBBBB", "it has the new one");
        line.Break();
        var again = _service.Next();
        again.Hear();
        again.Say(new { type = "hosting", code = "BBBBBB", secret = Secret, seen = "203.0.113.9" });
        Assert.Equal("list", again.Hear()!.Value.GetProperty("type").GetString());
        // A no is told once.
        again.Say(new { type = "unlisted", reason = "hidden" });
        again.Say(new { type = "unlisted", reason = "hidden" });
        Until(() => { host.Poll(); return host.Listing == LobbyListing.Hidden; }, "it's hidden");
        host.List(null);
        Assert.Equal("unlist", again.Hear()!.Value.GetProperty("type").GetString());
        Assert.Equal(LobbyListing.No, host.Listing);
        host.Poll();
        Assert.Single(told, t => t == LobbyHost.NotListed(LobbyListing.Hidden));
        // With too many at its address it's asked for again, till there's room.
        host.List(Mine);
        again.Hear();
        again.Say(new { type = "unlisted", reason = "many" });
        Until(() => { host.Poll(); return host.Listing == LobbyListing.Many; }, "there are too many");
        _now += LobbyHost.AskAgain - 1;
        host.Poll();
        _now += 1;
        host.Poll();
        host.Poll();
        Assert.Equal("list", again.Hear()!.Value.GetProperty("type").GetString());
        again.Say(new { type = "listed" });
        Until(() => host.Listing == LobbyListing.Listed, "there's room");
        _now += LobbyHost.AskAgain;
        host.Poll();
        host.List(null);
        Assert.Equal("unlist", again.Hear()!.Value.GetProperty("type").GetString());   // (nothing asked in between)
        Assert.Single(told, t => t == LobbyHost.NotListed(LobbyListing.Many));
    }

    [Fact]
    public void TheListedNameIsOneTheServiceTakes()
    {
        Assert.Equal("Zel nick", LobbyGame.NameOf(" Zel\u200d \t nick\u202e "));
        Assert.Equal("?", LobbyGame.NameOf("\u200d"));
        Assert.Equal(LobbyGame.MostName, LobbyGame.NameOf(new string('x', 64)).Length);
    }

    [Fact]
    public async Task TheListIsTakenForWhatItIs()
    {
        Assert.Empty(await LobbyList.Ask(_service.Address, default));
        _service.List = """
            {"service":"crateris-lobby","version":1,"games":[
              {"id":"a","name":"Zelnick","kind":"story","year":2156,"players":2,"seats":4,"password":true,"protocol":67,"continent":"EU","ping":30},
              {"id":"b","name":"Hayes\u202e","kind":"melee","players":4,"seats":4,"password":false,"protocol":1},
              {"id":"a","name":"Twice","kind":"melee","players":1,"seats":4,"password":false,"protocol":67},
              {"id":"c","name":"Odd","kind":"chess","players":1,"seats":4,"password":false,"protocol":67},
              {"id":"d","kind":"melee"}, 7, null,
              {"id":"e","name":"Far","kind":"melee","players":-5,"seats":1e9,"password":false,"protocol":"67","ping":-1}
            ]}
            """;
        var games = await LobbyList.Ask(_service.Address, default);
        Assert.Equal(new[] { "a", "b", "e" }, games.Select(g => g.Id));
        Assert.Equal(new OpenGame("a", new LobbyGame("Zelnick", GameMode.Story, 2156, 2, 4, true, 67), "EU", 30), games[0]);
        Assert.Equal((new LobbyGame("Hayes", GameMode.Melee, 0, 4, 4, false, 1), null, null), (games[1].Game, games[1].Continent, games[1].Ping));
        Assert.Equal((true, false, false), (games[0].Joinable, games[0].Full, games[1].Joinable));
        Assert.Equal((0, 0), (games[2].Game.Players, games[2].Ping));

        const string service = "\"service\":\"crateris-lobby\",\"version\":1";
        foreach (var (wrong, trouble) in new[] { ("[]", LobbyTrouble.NotALobby), ("not json", LobbyTrouble.NotALobby), ("{\"games\":[]}", LobbyTrouble.NotALobby), ($"{{{service},\"games\":7}}", LobbyTrouble.NoAnswer),
                     ($"{{{service},\"games\":[\"{new string('x', 70_000)}\"]}}", LobbyTrouble.NotALobby), ($"{{{service},\"games\":[]}}".Replace(":1", ":2"), LobbyTrouble.OtherVersion) })
        {
            _service.List = wrong;
            Assert.Equal(trouble, (await Assert.ThrowsAsync<LobbyException>(() => LobbyList.Ask(_service.Address, default))).Trouble);
        }
        Assert.Equal(0, _service.Greeted);   // (one request each: a service has so many a day)
    }

    [Fact]
    public async Task AListedGameIsJoinedByItsId()
    {
        var joining = Task.Run(() => LobbyJoin.Ask(_service.Address, "dGhlIGdhbWU", "guest-1", Hellos.KeyOf("guest-1"), null, Own, default, listed: true));
        var line = _service.Next();
        var said = line.Hear()!.Value;
        Assert.Equal(("dGhlIGdhbWU", false), (said.GetProperty("game").GetString(), said.TryGetProperty("code", out _)));
        line.Say(new { type = "refused", reason = "gone" });
        Assert.Equal("The game has closed.", (await Assert.ThrowsAsync<LobbyException>(() => joining)).Message);
    }

    [Fact]
    public void WhatsHostedSaysWhatItIs()
    {
        var host = Story();
        host.Connections.Door.Lock("correct horse");
        Assert.Equal(new LobbyGame("Host", GameMode.Story, host.World.Clock.Year, 1, host.World.Settings.MaxPlayers, true, Protocol.Version), host.Listed);
        host.Connections.Door.Lock("");
        host.Greeted(1, new Protocol.Hello("bob", "Bob", false));
        host.Rename("Zelnick");
        Assert.Equal(("Zelnick", 2, false), (host.Listed!.Name, host.Listed.Players, host.Listed.Password));
        Assert.Equal("Zelnick", host.World.Host.Name);
    }

    [Fact]
    public async Task AServiceIsTriedAsItsTypedInSetup()
    {
        Assert.Equal("Works, but only on this computer.", await LobbyTry.Ask(_service.Address));   // (at 127.0.0.1)
        _service.Greeting = """{"service":"crateris-lobby","version":2,"stun":"127.0.0.1:1"}""";
        Assert.Equal("That service is for another version of the game.", await LobbyTry.Ask(_service.Address));
        _service.Greeting = "<html>";
        Assert.Equal("That isn't a lobby service.", await LobbyTry.Ask(_service.Address));
        _service.GreetingStatus = 503;
        Assert.Equal("Nothing answers there.", await LobbyTry.Ask(_service.Address));
        string https = await LobbyTry.Ask(LobbyAddress.TryParse("http://203.0.113.9")!);
        Assert.Contains("https", https);
        // Beside the line in Setup: each on one row, or two at most.
        Assert.All(new[] { LobbyTry.Works, "Works, but only on this computer.", "That service is for another version of the game.", https }, said => Assert.InRange(said.Length, 1, 110));
    }

    [Fact]
    public void WhichServiceIsUsedIsThePlayersOwnThenTheGames()
    {
        var own = LobbyAddress.TryParse("lobby.example.org")!;
        Assert.Equal((LobbyAddress.Default, own, null), (new LobbyUse().Service, new LobbyUse(own).Service, new LobbyUse(own, LobbyUse.OffInSetup).Service));
        Assert.False(new LobbyUse(own).AsksFirst(own));
        Assert.True(new LobbyUse().AsksFirst(own));
        Assert.Equal(own, new LobbyUse().Take(JoinCode.TryParse("K7M2QX@lobby.example.org")!).Code!.Service);
    }

    [Theory]
    [InlineData("""{"service":"crateris-lobby","version":2,"stun":"127.0.0.1:1"}""", 200, "for another version")]
    [InlineData("""{"service":"other"}""", 200, "isn't a lobby service")]
    [InlineData("<html>", 200, "isn't a lobby service")]
    [InlineData("", 404, "isn't a lobby service")]
    [InlineData("", 503, "doesn't answer")]
    [InlineData("", 429, "busy")]
    public void AHostWithoutAServiceItCanUseHasNoCode(string greeting, int status, string why)
    {
        (_service.Greeting, _service.GreetingStatus) = (greeting, status);
        var host = Host();
        Until(() => host.PortFree, "the port is ENet's all the same");
        Until(() => host.State == LobbyState.None, "no code");
        Assert.Contains(why, host.Problem);
        host.Listening();
        Assert.Empty(host.Poll());
        Assert.True(_service.NoneComes(100));
    }

    [Fact]
    public async Task AServiceWithoutHttpsHasToBeCloseAndAPortFree()
    {
        LobbyException far;
        int tries = 0;
        do   // (on a busy computer its 2 seconds may be up before it has begun: again then)
            far = await Assert.ThrowsAsync<LobbyException>(() => LobbyLine.Greet(LobbyAddress.TryParse("http://203.0.113.9:8787")!, default));
        while (far.Trouble == LobbyTrouble.NoAnswer && ++tries < 5);
        Assert.Equal(LobbyTrouble.PlainFar, far.Trouble);
        _service.Dispose();
        Assert.Equal(LobbyTrouble.NoAnswer, (await Assert.ThrowsAsync<LobbyException>(() => LobbyLine.Greet(_service.Address, default))).Trouble);
        using var taken = Stun.Open(0);
        Assert.Throws<SocketException>(() => new LobbyHost(_service.Address, ((IPEndPoint)taken.LocalEndPoint!).Port, Own));
    }

    // ------------------------------------------------------------ the guest

    private Task<LobbyWay> Join(string code = "K7M2QX", CancellationToken cancel = default, string? password = null) =>
        Task.Run(() => LobbyJoin.Ask(_service.Address, code, "guest-1", Hellos.KeyOf("guest-1"), password, new[] { "192.168.1.30", "172.17.0.1" }, cancel), CancellationToken.None);

    [Fact]
    public async Task AGuestFindsItsWayByACode()
    {
        var joining = Join();
        var line = _service.Next();
        Assert.Equal(("/join", "K7M2QX"), (line.Path, line.Hear()!.Value.GetProperty("code").GetString()));
        line.Say(new { type = "token", token = Token });
        var me = line.Hear()!.Value;
        Assert.Equal(LobbyKnock.Hash(Token, "guest-1"), me.GetProperty("player").GetString());
        Assert.Equal(LobbyKnock.Hash(Token, KeyOf("guest-1")), me.GetProperty("key").GetString());
        Assert.Equal(0, _service.StunAsked);   // (not before the host has said yes)
        line.Say(new { type = "welcome" });
        var place = line.Hear()!.Value.GetProperty("place");
        Assert.Equal($"203.0.113.9:{_service.LastStunPort}", place.GetProperty("address").GetString());
        line.Say(new { type = "host", place = new { address = "203.0.113.9:24000", router = 24642, local = new[] { "172.17.0.1:24642", "192.168.7.20:24642", "192.168.1.20:24642" } } });
        var way = await joining;
        Assert.Equal((Token, _service.LastStunPort), (way.Token, way.LocalPort));
        Assert.Equal(new[] { "192.168.1.20:24642 2", "172.17.0.1:24642 2", "203.0.113.9:24000 4", "203.0.113.9:24642 4", "203.0.113.9:24000 4" },
            way.Routes.Select(r => $"{r.To} {r.Seconds}"));
        Assert.True(way.Routes.Sum(r => r.Seconds) < LobbyHost.PunchFor);   // (the host's packets go on that long)
        using var enet = Stun.Open(way.LocalPort);   // free for ENet
        Assert.Null(line.Hear());
    }

    [Fact]
    public async Task AGuestAnswersAPassword()
    {
        string number = JoinProof.Number(), salt = JoinProof.Number(), service = _service.Address.ToString();
        async Task<(LobbyException? Why, JsonElement? Proof)> Try(string? password, object ask)
        {
            var joining = Join(password: password);
            var line = _service.Next();
            line.Hear();
            line.Say(new { type = "token", token = Token });
            line.Hear();
            line.Say(ask);
            var proof = line.Hear();
            if (proof is not null)
            {
                line.Say(new { type = "refused", reason = "wrongpassword" });
                line.Close(4000);
            }
            return (await Record.ExceptionAsync(() => joining) as LobbyException, proof);
        }

        var (why, said) = await Try("swordfish", new { type = "ask", number, salt, service });
        Assert.Equal((JoinResult.WrongPassword, "Wrong password."), (why!.Result, why.Message));
        Assert.Equal(JoinProof.Password(GamePassword.Stretch("swordfish", salt), number, Token, service, LobbyKnock.Hash(Token, "guest-1")),
            said!.Value.GetProperty("proof").GetString());
        (why, said) = await Try(null, new { type = "ask", number, salt, service });
        Assert.Equal((JoinResult.NeedsPassword, null), (why!.Result, said));
        // Nothing's answered for another service's address, nor to what isn't a number.
        (why, said) = await Try("swordfish", new { type = "ask", number, salt, service = "lobby.example.org" });
        Assert.Contains("lobby.example.org", why!.Message);
        Assert.Null(said);
        (why, said) = await Try("swordfish", new { type = "ask", number = "1", salt, service });
        Assert.Equal((LobbyTrouble.NoAnswer, null), (why!.Trouble, said));
    }

    [Theory]
    [InlineData("wait", 0, "Waiting for the host to start...")]
    [InlineData("tries", 0, "Too many wrong passwords. Try again in ten minutes.")]
    [InlineData("nocode", 0, "No game has that code.")]
    [InlineData("addressbanned", 0, "Your internet address is banned from this host's games.")]
    [InlineData("starting", 0, "The lobby service refused the join.")]
    public async Task ARefusedGuestIsToldWhy(string reason, long until, string why)
    {
        var joining = Join();
        var line = _service.Next();
        line.Hear();
        line.Say(new { type = "refused", reason, until });
        line.Close(4000);
        var said = await Assert.ThrowsAsync<LobbyException>(() => joining);
        Assert.Equal((LobbyTrouble.Refused, reason, why), (said.Trouble, said.Reason, said.Message));
    }

    [Fact]
    public async Task ABannedGuestIsToldTillWhen()
    {
        var joining = Join();
        var line = _service.Next();
        line.Hear();
        line.Say(new { type = "token", token = Token });
        line.Hear();
        line.Say(new { type = "refused", reason = "banned", until = 4_000_000_000 });
        Assert.Equal(Bans.Refusal(false, DateTimeOffset.FromUnixTimeSeconds(4_000_000_000)), (await Assert.ThrowsAsync<LobbyException>(() => joining)).Message);
    }

    [Fact]
    public async Task AJoinTheServiceBreaksOffOrTurnsAwayFails()
    {
        var joining = Join();
        _service.Next().Break();
        Assert.Equal(LobbyTrouble.NoAnswer, (await Assert.ThrowsAsync<LobbyException>(() => joining)).Trouble);
        _service.Turned = 429;
        Assert.Equal(LobbyTrouble.TooMany, (await Assert.ThrowsAsync<LobbyException>(() => Join())).Trouble);
        _service.Turned = null;
        // A place no packets should go to isn't taken.
        joining = Join();
        var line = _service.Next();
        line.Hear();
        line.Say(new { type = "token", token = Token });
        line.Hear();
        line.Say(new { type = "welcome" });
        line.Hear();
        line.Say(new { type = "host", place = new { address = "127.0.0.1:22", local = Array.Empty<string>() } });
        await Assert.ThrowsAsync<LobbyException>(() => joining);
    }

    [Fact]
    public async Task AJoinGivenUpEndsAtOnce()
    {
        using var stop = new CancellationTokenSource();
        var joining = Join(cancel: stop.Token);
        var line = _service.Next();
        line.Hear();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => joining.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Null(line.Hear());
    }

    // ------------------------------------------------------------ the host's game

    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly SystemCatalog Systems = SystemCatalog.Load(DataDir);

    private static HostSession Story() =>
        HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Map), "host", "Host", Systems, TestContent.Shapes);

    [Fact]
    public void AHelloWithAnotherGamesTokenIsRefused()
    {
        var story = Story();
        var door = story.Connections;
        door.Introduced = (token, id, key) => (token, id, key) == (Token, "guest-1", Hellos.KeyOf("guest-1").Public) ? new LobbyIntroduction(null) : null;
        static Protocol.Hello Hello(string id, string token) => new(id, id, false, 0, token);
        var refused = story.Greeted(5, Hello("guest-1", "another"))!;
        Assert.Equal((JoinResult.OtherGame, false), (refused.Result, story.InGame(5)));
        Assert.Equal(refused, Protocol.ReadWelcome(Protocol.EncodeHandshake(refused)));
        Assert.Equal(JoinResult.OtherGame, story.Greeted(6, Hello("guest-2", Token))!.Result);
        Assert.Equal(JoinResult.Joined, story.Greeted(7, Hello("guest-1", Token))!.Result);
        Assert.Equal(JoinResult.Joined, story.Greeted(8, Hello("guest-3", ""))!.Result);   // by address
    }

    [Fact]
    public void WhoKnocksIsJudgedByTheBans()
    {
        var door = Story().Connections;
        door.Bans.Add("bad", "Bad", null, "203.0.113.66", out _);
        LobbyKnock From(string id, string seen) => new(Token, LobbyKnock.Hash(Token, id), seen);
        Assert.Equal(new LobbyRefusal(LobbyRefusal.Banned), door.Judge(From("bad", "203.0.113.9")));
        Assert.Equal(LobbyRefusal.AddressBanned, door.Judge(From("good", "203.0.113.66"))?.Reason);
        Assert.NotNull(door.Judge(From("good", "203.0.113.66"))!.Until);
        Assert.Null(door.Judge(From("good", "203.0.113.9")));
        door.Bans.Add("other", "Other", null, null, out _, key: KeyOf("bad"));
        Assert.Equal(LobbyRefusal.Banned, door.Judge(From("new", "203.0.113.9") with { Key = LobbyKnock.Hash(Token, KeyOf("bad")) })?.Reason);
        door.Door.Open = false;
        Assert.Equal(LobbyRefusal.NotStarted, door.Judge(From("good", "203.0.113.9"))?.Reason);
    }
}
