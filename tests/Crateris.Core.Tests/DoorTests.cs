// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Data;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// Who's let in (docs/plans/online-lobby.md, item 5): the players' keys, the
/// game's password, and the ships that only their owners get.
/// </summary>
[Trait("Topic", "net")]
public class DoorTests : IDisposable
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly SystemCatalog Systems = SystemCatalog.Load(DataDir);
    private const string Word = "correct horse", There = "203.0.113.77";

    private readonly string _folder = Directory.CreateTempSubdirectory("crateris-keys").FullName;
    private double _now = 1000;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private HostSession Story()
    {
        var host = HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Map), "host", "Host", Systems, TestContent.Shapes);
        host.Clock = () => _now;
        host.Connections.Door.Clock = () => _now;
        host.Connections.AddressOf = _ => There;
        return host;
    }

    // The world's rules (WorldSettingTests), which every story game has.
    private static readonly string[] WorldSettings = { "encounters", "groups", "journey", "portal", "arena", "reach", "kit", "caps" };

    private static Protocol.Hello Bob(string token = "") => new("bob", "Bob", false, 0, token);

    // ------------------------------------------------------------ keys

    [Fact]
    public void APlayersKeyIsMadeOnceAndKept()
    {
        var key = PlayerKey.Of(_folder, "bob", out string? problem);
        Assert.Null(problem);
        Assert.Equal(key.Public, PlayerKey.Of(_folder, "bob", out _).Public);
        Assert.NotEqual(key.Public, PlayerKey.Of(_folder, "ann", out _).Public);
        string path = PlayerKey.PathOf(_folder, "bob");
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(path)!).Length);   // (nothing left beside)

        Assert.True(PlayerKey.Signed(key.Public, "text", key.Sign("text")));
        Assert.False(PlayerKey.Signed(key.Public, "texts", key.Sign("text")));
        Assert.False(PlayerKey.Signed(PlayerKey.Make().Public, "text", key.Sign("text")));
        foreach (string odd in new[] { "", "?", "AAAA", new string('A', 4000) })
        {
            Assert.False(PlayerKey.Signed(odd, "text", key.Sign("text")));
            Assert.False(PlayerKey.Signed(key.Public, "text", odd));
        }
    }

    [Fact]
    public void AKeyThatCantBeReadIsKeptBesideAndOneThatCantBeWrittenHoldsForTheRun()
    {
        string path = PlayerKey.PathOf(_folder, "bob");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not a key");
        var key = PlayerKey.Of(_folder, "bob", out string? problem);
        Assert.Contains("can't be read", problem);
        Assert.Equal("not a key", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.bad"))));
        Assert.Equal(key.Public, PlayerKey.Of(_folder, "bob", out _).Public);

        string file = Path.Combine(_folder, "file");
        File.WriteAllText(file, "");   // (no folder can be made in it)
        Assert.NotNull(PlayerKey.Of(file, "bob", out problem));
        Assert.Contains("holds for this run", problem);
    }

    // ------------------------------------------------------------ the password

    [Theory]
    [InlineData("1234567", "A password has at least 8 characters.")]
    [InlineData("  1234567  ", "A password has at least 8 characters.")]
    [InlineData("12345678", null)]
    [InlineData("eight éé", null)]
    [InlineData("tab\tand more", "A password can't have such characters.")]
    public void APasswordHasItsLength(string word, string? problem) => Assert.Equal(problem, GamePassword.Problem(word));

    [Fact]
    public void AnAnswerIsGoodForOneJoinAlone()
    {
        var password = new GamePassword($" {Word} ");
        string number = JoinProof.Number(), answer = JoinProof.Password(GamePassword.Stretch(Word, password.Salt), number, "token", "service", "who");
        Assert.True(password.Takes(answer, number, "token", "service", "who"));
        Assert.False(password.Takes(answer, JoinProof.Number(), "token", "service", "who"));
        Assert.False(password.Takes(answer, number, "", "service", "who"));
        Assert.False(password.Takes(answer, number, "token", "", "who"));
        Assert.False(password.Takes(answer, number, "token", "service", "me"));
        Assert.False(password.Takes("", number, "token", "service", "who"));
        Assert.False(new GamePassword(Word).Takes(answer, number, "token", "service", "who"));   // (set again, it's stretched anew)
    }

    [Fact]
    public void WhoeverJoinsByAddressNeedsThePassword()
    {
        var host = Story();
        Assert.True(host.Connections.Door.Lock(Word));
        Assert.False(host.Connections.Door.Lock($"{Word} "));
        Assert.Equal(JoinResult.NeedsPassword, host.Greeted(1, Bob())!.Result);
        Assert.Equal(JoinResult.WrongPassword, host.Greeted(2, Bob(), password: "wrong horse")!.Result);
        Assert.Equal(JoinResult.Joined, host.Greeted(3, Bob(), password: Word)!.Result);
        // Those who play stay, whatever it's changed to; a load doesn't ask them again.
        host.Connections.Door.Lock("battery staple");
        Assert.True(host.InGame(3));
        host.LoadInSession(host.SaveJson()!, Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.Rejoined, host.Hello(3, Protocol.EncodeHandshake(Bob() with { Game = host.Game, Key = Hellos.KeyOf("bob").Public }))!.Result);
        host.GuestLeft(3);
        Assert.Equal(JoinResult.WrongPassword, host.Greeted(4, Bob(), password: Word)!.Result);
        Assert.True(host.Connections.Door.Lock(""));
        Assert.Equal(JoinResult.Rejoined, host.Greeted(5, Bob())!.Result);
    }

    [Fact]
    public void APasswordSetWhileOneIsAskedIsAskedForThen()
    {
        var host = Story();
        var hello = Bob() with { Key = Hellos.KeyOf("bob").Public };
        var ask = host.Hello(1, Protocol.EncodeHandshake(hello))!.Ask!;
        Assert.Null(ask.Salt);
        host.Connections.Door.Lock(Word);
        var answer = JoinProof.Answer(hello, ask, Hellos.KeyOf("bob"), null, "", out _)!;
        var again = host.Hello(1, Protocol.EncodeHandshake(answer))!;
        Assert.Equal((JoinResult.Prove, host.Connections.Door.Password!.Salt), (again.Result, again.Ask!.Salt));
        Assert.Equal(JoinResult.Joined, host.Hello(1, Protocol.EncodeHandshake(JoinProof.Answer(hello, again.Ask, Hellos.KeyOf("bob"), Word, "", out _)!))!.Result);
    }

    [Fact]
    public void OneLetInByALobbyWithThePasswordIsntAskedAgain()
    {
        var host = Story();
        var door = host.Connections;
        door.Door.Service = "lobby.example.org";
        door.Door.Lock(Word);
        var knew = door.Door.Password;
        door.Introduced = (_, _, _) => new LobbyIntroduction(knew);
        Assert.Equal(JoinResult.Joined, host.Greeted(1, Bob("token"), service: "lobby.example.org")!.Result);
        door.Door.Lock("battery staple");   // (changed since they were let in)
        Assert.Equal(JoinResult.NeedsPassword, host.Greeted(2, new Protocol.Hello("ann", "Ann", false, 0, "token"), service: "lobby.example.org")!.Result);
    }

    [Fact]
    public void WrongPasswordsAreCountedByTheirAddress()
    {
        var host = Story();
        string from = There;
        host.Connections.AddressOf = _ => from;
        host.Connections.Door.Lock(Word);
        for (int i = 0; i < HostDoor.MostWrong; ++i)
            Assert.Equal(JoinResult.WrongPassword, host.Greeted(i, Bob(), password: "wrong horse")!.Result);
        Assert.Equal(JoinResult.TooManyTries, host.Greeted(50, Bob(), password: Word)!.Result);
        Assert.Equal(LobbyRefusal.TooManyTries, host.Connections.Judge(new LobbyKnock("t", "p", There))?.Reason);
        from = "203.0.113.78";
        Assert.Equal(JoinResult.Joined, host.Greeted(51, Bob(), password: Word)!.Result);   // others aren't kept out
        host.GuestLeft(51);
        from = There;
        _now += HostDoor.WrongFor;
        Assert.Equal(JoinResult.Rejoined, host.Greeted(52, Bob(), password: Word)!.Result);
    }

    // ------------------------------------------------------------ who's there

    [Fact]
    public void NoOneJoinsAsSomeoneElseNorBeforeTheStart()
    {
        var host = Story();
        host.Connections.Door.Open = false;
        var waits = host.Greeted(1, Bob())!;
        Assert.Equal((JoinResult.NotStarted, "Waiting for the host to start..."), (waits.Result, waits.Message));
        Assert.True(Protocol.ToTryAgain(waits.Result));
        host.Connections.Door.Open = true;

        var hello = Bob() with { Key = Hellos.KeyOf("bob").Public };
        var ask = host.Hello(2, Protocol.EncodeHandshake(hello))!.Ask!;
        // Signed with another's key; for another number, token or service; or an old signature said again.
        Assert.Equal(JoinResult.NotProven, host.Hello(2, Protocol.EncodeHandshake(JoinProof.Answer(hello, ask, PlayerKey.Make(), null, "", out _)! with { Key = hello.Key }))!.Result);
        ask = host.Hello(2, Protocol.EncodeHandshake(hello))!.Ask!;
        var answer = JoinProof.Answer(hello, ask with { Service = "elsewhere" }, Hellos.KeyOf("bob"), null, "elsewhere", out _)!;
        Assert.Equal(JoinResult.NotProven, host.Hello(2, Protocol.EncodeHandshake(answer))!.Result);
        ask = host.Hello(2, Protocol.EncodeHandshake(hello))!.Ask!;
        answer = JoinProof.Answer(hello, ask, Hellos.KeyOf("bob"), null, "", out _)!;
        Assert.Equal(JoinResult.Joined, host.Hello(2, Protocol.EncodeHandshake(answer))!.Result);
        host.GuestLeft(2);
        Assert.Equal(JoinResult.Prove, host.Hello(3, Protocol.EncodeHandshake(answer))!.Result);
    }

    [Fact]
    public void AGuestAnswersOnlyWhatItKnows()
    {
        var hello = Bob();
        var key = Hellos.KeyOf("bob");
        Assert.Null(JoinProof.Answer(hello, new JoinAsk("no number\nat all", ""), key, null, "", out string? problem));
        Assert.NotNull(problem);
        Assert.Null(JoinProof.Answer(hello, new JoinAsk(JoinProof.Number(), "", "salt"), key, Word, "", out _));
        Assert.Null(JoinProof.Answer(hello, new JoinAsk(JoinProof.Number(), "http://192.168.1.5"), key, null, "http://lobby.lan", out problem));
        Assert.Contains("http://192.168.1.5", problem);
    }

    [Fact]
    public void AShipIsItsKeysAndTheHostSaysWhoElseMayHaveIt()
    {
        var host = Story();
        var commands = new ChatCommands(host);
        Assert.Equal(JoinResult.Joined, host.Greeted(1, Bob())!.Result);
        // Someone else with their id: not while they play, though their connection is silent, nor after.
        _now += HostConnections.SilentSeconds + 1;
        var other = PlayerKey.Make();
        Assert.Equal(JoinResult.AlreadyPresent, host.Greeted(2, Bob(), key: other)!.Result);
        Assert.True(host.InGame(1));
        host.GuestLeft(1);
        var asks = host.Greeted(3, Bob() with { Name = "Zelnick" }, key: other)!;
        Assert.Equal(JoinResult.AsksHost, asks.Result);
        Assert.True(Protocol.ToTryAgain(asks.Result));
        string sign = PlayerKey.SignOf(other.Public);
        Assert.EndsWith($"Your sign: {sign}", asks.Message);
        Assert.Equal(new[] { "Someone wants Bob's ship, from another computer than before.", $"If their own screen shows {sign}, /allow Bob {sign} lets them have it." }, host.TakeAsked());   // (by the ship's player's name, not the asker's)
        Assert.Equal(JoinResult.AsksHost, host.Greeted(4, Bob(), key: other)!.Result);
        Assert.Empty(host.TakeAsked());
        // Another asks meanwhile: the host is told of them too, and has to say which, by the sign each sees; one alone too.
        Assert.Equal(new[] { "Which sign does their own screen show?", $"/allow Bob {sign}" }, commands.Run("/allow bob").Lines);
        var third = PlayerKey.Make();
        string another = PlayerKey.SignOf(third.Public);
        Assert.Equal(JoinResult.AsksHost, host.Greeted(5, Bob(), key: third)!.Result);
        Assert.Contains($"/allow Bob {another}", host.TakeAsked()[1]);
        Assert.Equal("Bob", Assert.Single(host.Asking).Name);
        Assert.Equal(new[] { sign, another }, host.Signs("bob"));
        Assert.Equal(new[] { $"/allow Bob {sign}", $"/allow Bob {another}" }, commands.Run("/allow bob").Lines.Skip(1));
        Assert.Equal(JoinResult.AsksHost, host.Greeted(6, Bob(), key: other)!.Result);
        // Once one's let in the other isn't, nor asked about as if there were no one else, while they're on their way.
        Assert.Contains("may have their ship", Assert.Single(commands.Run($"/allow bob {sign.ToLowerInvariant()}").Lines));
        _now += HostSession.ToldEvery;
        Assert.Equal(JoinResult.AsksHost, host.Greeted(6, Bob(), key: third)!.Result);
        Assert.Equal(new[] { $"Someone else wants Bob's ship. You've let the one with the sign {sign} have it.", $"If their own screen shows {another}, /allow Bob {another} lets them have it instead." }, host.TakeAsked());
        Assert.Equal(JoinResult.Rejoined, host.Greeted(7, Bob(), key: other)!.Result);
        host.GuestLeft(7);
        // The ship is the new key's from then on, in the save too.
        Assert.Equal(JoinResult.AsksHost, host.Greeted(8, Bob())!.Result);
        var loaded = HostSession.Load(host.SaveJson()!, "Host", Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.AsksHost, loaded.Greeted(1, Bob())!.Result);
        Assert.Equal(JoinResult.Rejoined, loaded.Greeted(2, Bob(), key: other)!.Result);
        // One who has stopped asking isn't let in unawares.
        _now += HostSession.AsksFor;
        Assert.Contains("No player called", Assert.Single(commands.Run("/allow Bob").Lines));
    }

    [Fact]
    public void HoweverManyAskTheHostCanLetTheRightOneIn()
    {
        var host = Story();
        host.Greeted(1, Bob());
        host.GuestLeft(1);
        for (int i = 0; i < HostSession.MostAsking + 3; ++i)
            host.Greeted(10 + i, Bob(), key: PlayerKey.Make());
        Assert.Equal(2 * HostSession.MostAsking + 1, host.TakeAsked().Count);   // (that there are more, once)
        var mine = PlayerKey.Make();
        Assert.Equal(JoinResult.AsksHost, host.Greeted(30, Bob(), key: mine)!.Result);
        string sign = PlayerKey.SignOf(mine.Public);
        Assert.DoesNotContain(sign, host.Signs("bob"));
        Assert.Contains("when they do", Assert.Single(new ChatCommands(host).Run($"/allow Bob {sign}").Lines));
        Assert.Equal(JoinResult.Rejoined, host.Greeted(31, Bob(), key: mine)!.Result);
    }

    [Fact]
    public void ASignIsForTheShipItAsksFor()
    {
        var host = Story();
        var commands = new ChatCommands(host);
        foreach (var (peer, id, name) in new[] { (1, "ann", "Ann"), (2, "bob", "Bob") })
        {
            host.Greeted(peer, Bob() with { PlayerId = id, Name = name });
            host.GuestLeft(peer);
        }
        PlayerKey anns = PlayerKey.Make(), bobs = PlayerKey.Make();
        host.Greeted(3, Bob() with { PlayerId = "ann", Name = "Ann" }, key: anns);
        host.Greeted(4, Bob(), key: bobs);
        Assert.Equal(new[] { PlayerKey.SignOf(bobs.Public) }, commands.Look("/allow Bob ").Choices.Where(c => c.Text.Length == 14).Select(c => c.Text));
        Assert.Equal("The one with that sign asks for Ann's ship, not this one.", Assert.Single(commands.Run($"/allow Bob {PlayerKey.SignOf(anns.Public)}").Lines));
        Assert.Equal(JoinResult.AsksHost, host.Greeted(5, Bob(), key: anns)!.Result);
        Assert.Contains("may have their ship", Assert.Single(commands.Run($"/allow Bob {PlayerKey.SignOf(bobs.Public)}").Lines));
    }

    [Fact]
    public void WhatTheHostIsToldOfAShipFitsTheChatWhateverTheName()
    {
        var host = Story();
        string name = new('W', 64);
        host.Greeted(1, Bob() with { Name = name });
        host.GuestLeft(1);
        var said = new List<string>();
        for (int i = 0; i < HostSession.MostAsking + 1; ++i)
            host.Greeted(10 + i, Bob(), key: PlayerKey.Make());
        said.AddRange(host.TakeAsked());
        said.AddRange(host.Allow("bob", null));
        Assert.Equal(HostSession.MostAsking + 2, host.Allow("bob", null).Count);
        // All of it at once: the line stays open, which shows more, and the sign is typed next.
        var chat = new PlayerChat { Commands = new ChatCommands(host) };
        chat.Open();
        Assert.Equal(PlayerChat.Pressed.Done, chat.Press(TextKey.Select, "/allow w"));
        Assert.NotNull(chat.Entry);
        foreach (var answer in chat.TakeAnswers())
            chat.Show(answer);
        Assert.Equal(HostSession.MostAsking + 2, chat.Shown.Count);
        said.AddRange(host.Allow("bob", host.Signs("bob")[0]));
        said.AddRange(host.Allow("bob", PlayerKey.SignOf("x")));
        host.Greeted(30, Bob(), key: PlayerKey.Make());
        said.AddRange(host.TakeAsked());
        Assert.All(said, s => Assert.Equal(s, ChatMessage.Notice(s).Cleaned()!.Text));
    }

    // The answer to a command that says one thing.
    private static string Told(HostSession host, string line) => Assert.Single(new ChatCommands(host).Run(line).Lines);

    [Fact]
    public void TheHostSetsTheGameWhileItsPlayed()
    {
        var host = Story();
        host.Clock = () => _now;
        Assert.Equal(new[] { "players", "day" }.Concat(WorldSettings), host.Settings.Select(s => s.Name));
        host.HostScreen = new HostScreen(24642, null, Array.Empty<string>(), false, new LobbyUse(LobbyAddress.TryParse("lobby.example.org")), host.Connections.Door);
        host.HostScreen.Press(TextKey.Select);
        Assert.Equal(new[] { "advertise", "password", "players", "day" }.Concat(WorldSettings), host.Settings.Select(s => s.Name));
        // Who may join: what the host screen chooses, there too.
        Assert.Equal("Anyone can see and join your game, and those who do can learn your internet address.", Told(host, "/set advertise on"));
        Assert.Equal("Anyone can see your game. Only those who know the password can join.", Told(host, $"/set password {Word}"));
        Assert.Equal((true, Word), (host.Connections.Door.Advertised, host.Connections.Door.Password!.Word));
        host.HostScreen.Reopen();
        Assert.Equal((true, Word), (host.HostScreen.Advertise, host.HostScreen.Password));
        host.HostScreen.Press(TextKey.Cancel);
        Assert.Equal(JoinResult.NeedsPassword, host.Greeted(1, Bob())!.Result);
        Assert.StartsWith("A password has at least 8", Told(host, "/set password short"));
        Assert.All(new ChatCommands(host).Run("/set").Lines, l => Assert.DoesNotContain(Word, l));
        Assert.Equal("Only friends with the code or your address can join, and only if they know the password.", Told(host, "/set advertise off"));
        Assert.Equal("Only friends with the code or your address can join.", Told(host, "/set password NONE"));
        Assert.Null(host.Connections.Door.Password);
        var commands = new ChatCommands(host);
        Assert.Equal((null, 14), (commands.Look("/set password " + new string('w', GamePassword.MostBytes)).Wrong, commands.Look("/set password " + new string('w', GamePassword.MostBytes + 1)).Wrong));
        // How many: fewer than there are puts no one out.
        Assert.Equal(JoinResult.Joined, host.Greeted(2, Bob())!.Result);
        Assert.Equal("Up to 1 may be in the game now. No one's put out, but no one else can join.", Told(host, "/set players 1"));
        Assert.True(host.InGame(2));
        Assert.Equal((2, 2), (host.Listed!.Players, host.Listed.Seats));
        Assert.Equal(JoinResult.Full, host.Greeted(3, Bob() with { PlayerId = "ann", Name = "Ann" })!.Result);
        Assert.Equal("Up to 4 may be in the game now.", Told(host, "/set players 4"));
        Assert.Equal(JoinResult.Joined, host.Greeted(4, Bob() with { PlayerId = "ann", Name = "Ann" })!.Result);
        // One watching the intro has a place, and keeps it.
        host.GuestLeft(4);
        Assert.Equal(JoinResult.Intro, host.Greeted(5, Bob() with { PlayerId = "cy", Name = "Cy", Intro = true })!.Result);
        Told(host, "/set players 1");
        Assert.Equal(JoinResult.Joined, host.GuestIntroShown(5)!.Result);
        Assert.Equal("It's for you alone: /set players changes it.", host.HostScreen.Notes()[^1]);
        // So does one whose connection died, on a new one.
        _now += HostConnections.SilentSeconds + 1;
        Assert.Equal(JoinResult.Rejoined, host.Greeted(7, Bob())!.Result);
        host.GuestLeft(7);
        Told(host, "/set players 3");
        Assert.Equal(JoinResult.Rejoined, host.Greeted(2, Bob())!.Result);
        // So do those here as the host loads a save; no one else has their places meanwhile.
        var told = host.LoadInSession(host.SaveJson()!, Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.Full, host.Greeted(8, Bob() with { PlayerId = "ann", Name = "Ann" })!.Result);
        Told(host, "/set players 1");
        // (Bob's program was started again: his own place, on the old connection, doesn't shut him out.)
        Assert.Equal(JoinResult.Rejoined, host.Greeted(10, Bob())!.Result);
        Assert.Contains(2, host.TakePeersToDrop());
        Assert.Equal(new long[] { 2, 5 }, told.Order());
        foreach (long peer in told.Where(p => p != 2))
            Assert.Equal(JoinResult.Rejoined, host.Greeted(peer, Bob() with { PlayerId = "cy", Name = "Cy", Game = host.Game })!.Result);
        Assert.Equal(2, host.Guests);
        Assert.Equal(JoinResult.Full, host.Greeted(6, Bob() with { PlayerId = "ann", Name = "Ann" })!.Result);
        Told(host, "/set players 4");
        Assert.Null(host.SeatsNote);
        // The day, and what the save keeps.
        Assert.Equal("A day in the game takes 60 seconds now.", Told(host, "/set day 60"));
        Told(host, "/set players 3");
        var loaded = HostSession.Load(host.SaveJson()!, "Host", Systems, TestContent.Shapes);
        Assert.Equal((60.0, 3), (loaded.World.Settings.SecondsPerGameDay, loaded.World.Settings.MaxPlayers));
    }

    [Fact]
    public void APlaceHeldAsAnotherGameIsLoadedIsItsKeys()
    {
        // The save has no ship of Bob's, so nothing else tells him from someone with his id.
        var host = Story();
        string before = host.SaveJson()!;
        Assert.Equal(JoinResult.Joined, host.Greeted(2, Bob())!.Result);
        host.LoadInSession(before, Systems, TestContent.Shapes);
        Told(host, "/set players 1");
        Assert.Equal(JoinResult.Full, host.Greeted(3, Bob(), key: PlayerKey.Make())!.Result);
        Assert.Equal(JoinResult.Joined, host.Greeted(2, Bob() with { Game = host.Game })!.Result);
    }

    [Fact]
    public void AGameNoOneCanJoinHasNothingOfThatToSet()
    {
        var host = Story();
        host.HostScreen = new HostScreen(24642, "InUse", Array.Empty<string>(), false, door: host.Connections.Door, again: true);
        Assert.Equal(new[] { "day" }.Concat(WorldSettings), host.Settings.Select(s => s.Name));
        Assert.StartsWith("There's no such setting: it's one of day, encounters, ", Told(host, $"/set password {Word}"));
        Assert.Null(host.Connections.Door.Password);
    }

    [Fact]
    public void AGameIsntAdvertisedFromTheChatWithoutACodeOrAName()
    {
        foreach (var (service, nameless, problem) in new[] { ((string?)null, false, "Your game can't be advertised without a code."), ("lobby.example.org", true, "Everyone would see your name") })
        {
            var host = Story();
            host.HostScreen = new HostScreen(24642, null, Array.Empty<string>(), false, new LobbyUse(service is null ? null : LobbyAddress.TryParse(service), service is null ? LobbyUse.OffInSetup : null),
                host.Connections.Door, again: true, nameless: nameless);
            Assert.StartsWith(problem, Told(host, "/set advertise on"));
            Assert.False(host.Connections.Door.Advertised);
        }
    }

    [Fact]
    public void AKeyIsWrittenInOneWayAlone()
    {
        // (Written in another it would pass for another key, with a sign looked for till it's someone's, or past a ban.)
        var key = PlayerKey.Make();
        string signature = key.Sign("hello");
        Assert.True(PlayerKey.Signed(key.Public, "hello", signature));
        Assert.False(PlayerKey.Signed(key.Public + " ", "hello", signature));
        Assert.False(PlayerKey.Signed(key.Public.Insert(8, "\n"), "hello", signature));
        Assert.False(PlayerKey.Signed(Convert.ToBase64String(Convert.FromBase64String(key.Public).Append((byte)0).ToArray()), "hello", signature));
        Assert.Matches("^[2-9B-Z]{4}-[2-9B-Z]{4}-[2-9B-Z]{4}$", PlayerKey.SignOf(key.Public));
        Assert.Equal(PlayerKey.SignOf(key.Public), PlayerKey.ReadSign(PlayerKey.SignOf(key.Public).Replace("-", "").ToLowerInvariant()));
    }

    [Fact]
    public void AShipFromBeforeThereWereKeysIsAskedForOnce()
    {
        var old = Story();
        old.Hello(1, "bob", "Bob", Protocol.Version);   // (as a test's, with no key)
        old.GuestLeft(1);
        string save = old.SaveJson()!;
        var host = HostSession.Load(save, "Host", Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.AsksHost, host.Greeted(1, Bob())!.Result);
        Assert.Contains("doesn't yet know them", host.TakeAsked()[0]);
        host.Allow("bob", PlayerKey.SignOf(Hellos.KeyOf("bob").Public));
        Assert.Equal(JoinResult.Rejoined, host.Greeted(2, Bob())!.Result);
        // Let in for the session, the old save loaded again too.
        host.LoadInSession(save, Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.Rejoined, host.Hello(2, Protocol.EncodeHandshake(Bob() with { Game = host.Game, Key = Hellos.KeyOf("bob").Public }))!.Result);
    }

    [Fact]
    public void ALoadedSavesShipIsntAStrangersWhoTookItsIdInAnotherGame()
    {
        var first = Story();
        first.Greeted(1, Bob());
        first.GuestLeft(1);
        string save = first.SaveJson()!;
        var host = Story();
        var stranger = PlayerKey.Make();
        Assert.Equal(JoinResult.Joined, host.Greeted(1, Bob(), key: stranger)!.Result);
        host.LoadInSession(save, Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.AsksHost, host.Hello(1, Protocol.EncodeHandshake(Bob() with { Game = host.Game, Key = stranger.Public }))!.Result);
        Assert.False(host.World.Find("bob")!.Present);
    }

    [Fact]
    public void ABanIsTheirKeysToo()
    {
        var host = Story();
        host.Connections.Bans = new Bans(Path.Combine(_folder, Bans.FileName));
        host.Connections.Door.Lock(Word);
        host.Greeted(1, Bob(), password: Word);
        var said = host.Ban("bob", null);
        Assert.Contains(said, l => l.StartsWith("They know the password"));
        host.Connections.AddressOf = _ => "203.0.113.78";
        Assert.Equal(JoinResult.Banned, host.Greeted(2, new Protocol.Hello("someone", "Someone", false), key: Hellos.KeyOf("bob"), password: Word)!.Result);
        Assert.Equal(Hellos.KeyOf("bob").Public, Assert.Single(new Bans(Path.Combine(_folder, Bans.FileName)).All).Key);
        host.Unban("bob");
        Assert.Equal(JoinResult.Rejoined, host.Greeted(3, Bob(), password: Word)!.Result);
    }
}
