// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The chat's commands (docs/plans/online-lobby.md, "Kick and ban"): how a
/// line is read and completed, the bans and their file, and what the host's
/// commands do to a story game and its guests.
/// </summary>
[Trait("Topic", "world")]
public class CommandTests : IDisposable
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly SystemCatalog Systems = SystemCatalog.Load(DataDir);
    private static readonly DateTimeOffset Noon = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("crateris-bans").FullName;
    private string File_ => Path.Combine(_folder, Bans.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The commands over a game that only notes what they'd do.
    private sealed class Game : ICommandHost
    {
        public List<string> Here { get; } = new() { "Ann", "Big Bob", "Big Bobby", "Cy" };
        public List<string> Gone { get; } = new() { "Dee" };
        public List<string> Done { get; } = new();
        public List<string> Out { get; } = new() { "Eve" };

        public IReadOnlyList<NamedPlayer> Players(bool gone) =>
            Here.Select(n => new NamedPlayer(n, n)).Concat(gone ? Gone.Select(n => new NamedPlayer(n, n, "has left")) : Array.Empty<NamedPlayer>()).ToList();

        public IReadOnlyList<NamedPlayer> Banned => Out.Select(n => new NamedPlayer(n, n, "for good")).ToList();
        public string? BansProblem { get; set; }
        public Dictionary<string, string[]> Were { get; } = new(StringComparer.OrdinalIgnoreCase);   // names that are no one's any more
        public IReadOnlyList<string>? Called(string name, bool unclear) => Were.TryGetValue(name, out var were) ? were
            : Here.Concat(Gone).Concat(Out).Where(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } now ? now : null;
        public IReadOnlyList<string> BanLines => Out.Select(n => $"{n}: for good").ToList();

        public IReadOnlyList<string> Kick(string id) => Note($"kick {id}");
        public IReadOnlyList<string> Ban(string id, TimeSpan? time) => Note($"ban {id} {time?.TotalMinutes}");
        public IReadOnlyList<string> Unban(string id) => Note($"unban {id}");
        public List<string> Askers { get; } = new() { "Dee" };
        public IReadOnlyList<NamedPlayer> Asking => Askers.Select(n => new NamedPlayer(n, n, "asks for their ship")).ToList();
        public IReadOnlyList<string> Signs(string id) => id == "Dee" ? new[] { "K7M2-QXBD-9FGH" } : Array.Empty<string>();
        public IReadOnlyList<string> Allow(string id, string? sign) => Note($"allow {id} {sign}");

        public IReadOnlyList<HostSetting> Settings => new[]
        {
            HostSetting.Switch("light", "whether it's lit", () => true, on => Note($"light {on}")),
            HostSetting.Number("speed", "how fast it goes", 1, 20, 3, () => "2.5", n => Note($"speed {n}")),
            new("word", "what it's called", "WORD|none", () => "set", new[] { ("none", (string?)null) }, _ => null, word => Note($"word {word}")),
        };

        private IReadOnlyList<string> Note(string what)
        {
            Done.Add(what);
            return new[] { "Done." };
        }
    }

    // ------------------------------------------------------------ a line

    [Theory]
    [InlineData("/kick Ann", "kick Ann")]
    [InlineData("/KICK ann", "kick Ann")]
    [InlineData("/kick a", "kick Ann")]
    [InlineData("/kick Big Bob", "kick Big Bob")]       // whole, though Big Bobby starts so too
    [InlineData("/kick big bobb", "kick Big Bobby")]
    [InlineData("/ban Ann", "ban Ann ")]
    [InlineData("/ban Ann 2h", "ban Ann 120")]
    [InlineData("/ban big bob 30M", "ban Big Bob 30")]
    [InlineData("/ban Big Bobby 7d", "ban Big Bobby 10080")]
    [InlineData("/ban big bobb 1d", "ban Big Bobby 1440")]
    [InlineData("/ban dee", "ban Dee ")]                // who has left
    [InlineData("/unban eve", "unban Eve")]
    [InlineData("/set light ON", "light True")]
    [InlineData("/set Light off", "light False")]
    [InlineData("/set speed 20", "speed 20")]
    [InlineData("/set word two of  Them", "word two of  Them")]
    [InlineData("/allow d", "allow Dee ")]
    [InlineData("/allow dee k7m2-qxbd-9fgh", "allow Dee K7M2-QXBD-9FGH")]
    [InlineData("/allow Dee BBBBBBBBBBBB", "allow Dee BBBB-BBBB-BBBB")]
    public void ACommandDoesWhatItSays(string line, string done)
    {
        var game = new Game();
        Assert.Equal(new[] { "Done." }, new ChatCommands(game).Run(line).Lines);
        Assert.Equal(new[] { done }, game.Done);
    }

    [Theory]
    [InlineData("/", "There's no command /.")]
    [InlineData("/kcik Ann", "There's no command /kcik.")]
    [InlineData("/kick", "It's written /kick NAME.")]
    [InlineData("/kick Zed", "No player called \"Zed\" is in the game.")]
    [InlineData("/kick Dee", "No player called \"Dee\" is in the game.")]
    [InlineData("/kick De", "No player called \"De\" is in the game.")]
    [InlineData("/kick big", "More than one fits \"big\": Big Bob, Big Bobby")]
    [InlineData("/kick Ann now", "No player called \"Ann now\"")]
    [InlineData("/ban big 2h", "More than one fits \"big\"")]
    [InlineData("/ban Ann 2", "\"2\" isn't a time")]
    [InlineData("/ban Ann 0h", "\"0h\" isn't a time")]
    [InlineData("/ban Ann 2w", "\"2w\" isn't a time")]
    [InlineData("/ban Ann forever", "\"forever\" isn't a time")]
    [InlineData("/ban Ann 2h please", "That's too much: it's written /ban NAME [TIME].")]
    [InlineData("/allow Dee K7M2", "\"K7M2\" isn't a sign")]
    [InlineData("/allow Dee K7M2-QXBD-9FGA", "\"K7M2-QXBD-9FGA\" isn't a sign")]
    [InlineData("/set sped 3", "There's no such setting: it's one of light, speed, word.")]
    [InlineData("/set word=correct3horse", "There's no such setting: it's one of light, speed, word.")]
    [InlineData("/word=correct3horse", "There's no such command. /help lists them.")]
    [InlineData("/help word=correct3horse", "There's no such command. /help lists them.")]
    [InlineData("/set, light on", "There's no such command. /help lists them.")]
    [InlineData("/help set word correct3horse", "That's too much: it's written /help [COMMAND].")]
    [InlineData("/set light of", "It's written /set light on, or /set light off.")]
    [InlineData("/set speed 21", "It's written /set speed and a whole number from 1 to 20.")]
    [InlineData("/set speed 2 3", "It's written /set speed and")]
    [InlineData("/unban Ann", "No player called \"Ann\" is banned.")]
    [InlineData("/bans x", "\"x\" isn't a page's number.")]
    [InlineData("/help fly", "There's no command /fly.")]
    public void ALineThatIsntRightDoesNothingAndSaysWhy(string line, string why)
    {
        var game = new Game();
        var answer = new ChatCommands(game).Run(line);
        Assert.StartsWith(why, Assert.Single(answer.Lines));
        Assert.False(answer.StayOpen);
        Assert.Empty(game.Done);
        // Each fits a line of the chat whole.
        string longOne = Assert.Single(new ChatCommands(game).Run(line + new string('x', 150)).Lines);
        Assert.Equal(longOne, ChatMessage.Clean(longOne));
    }

    [Fact]
    public void HelpListsTheCommandsOneMayUse()
    {
        var host = new ChatCommands(new Game()).Run("/help");
        Assert.True(host.StayOpen);
        Assert.Equal(new[] { "/kick NAME", "/ban NAME [TIME]", "/bans [PAGE]", "/unban NAME", "/allow NAME [SIGN]", "/set [SETTING] [VALUE]", "/help [COMMAND]" }, host.Lines.Select(l => l.Split(':')[0]));
        Assert.Contains("/ban Bob 2h", string.Concat(new ChatCommands(new Game()).Run("/help ban").Lines));
        Assert.Equal(new ChatCommands(new Game()).Run("/help ban").Lines, new ChatCommands(new Game()).Run("/help /BAN").Lines);
        Assert.StartsWith("/help [COMMAND]", Assert.Single(ChatCommands.Guest.Run("/help").Lines));
        // The host's are named as such, to a guest.
        Assert.Equal(new[] { "Only the host can use /kick." }, ChatCommands.Guest.Run("/kick Ann").Lines);
        Assert.Equal(new[] { "Only the host can use /ban." }, ChatCommands.Guest.Run("/help ban").Lines);
        Assert.All(host.Lines, l => Assert.Equal(l, ChatMessage.Clean(l)));
    }

    [Fact]
    public void SetWithoutAValueTellsWhatThereIs()
    {
        var game = new Game();
        var commands = new ChatCommands(game);
        var all = commands.Run("/set");
        Assert.True(all.StayOpen);
        Assert.Equal(new[] { "light on, speed 2.5, word set.", "/set and a setting's name says what it is, and with a value after it changes it." }, all.Lines);
        Assert.Equal(all.Lines, commands.Run("/help set").Lines.Skip(2));
        Assert.Equal("light on|off: whether it's lit. Now: on.", Assert.Single(commands.Run("/set light").Lines));
        Assert.Equal("speed 1-20: how fast it goes. Now: 2.5.", Assert.Single(commands.Run("/set speed").Lines));
        Assert.Equal("word WORD|none: what it's called. Now: set.", Assert.Single(commands.Run("/set word").Lines));
        Assert.Empty(game.Done);
        Assert.Equal("2.5: how fast it goes", commands.Look("/set sp").Choices[0].About);
        Assert.Equal(new[] { "Only the host can use /set." }, ChatCommands.Guest.Run("/set light on").Lines);
    }

    [Fact]
    public void ALongListOfBansComesInParts()
    {
        var game = new Game();
        game.Out.Clear();
        var commands = new ChatCommands(game);
        Assert.Equal(new[] { "No one is banned." }, commands.Run("/bans").Lines);
        game.BansProblem = "They couldn't be read.";
        Assert.Equal(new[] { "They couldn't be read." }, commands.Run("/bans").Lines);
        game.Out.AddRange(Enumerable.Range(1, 20).Select(i => $"P{i}"));
        Assert.Equal(new[] { "Banned (1 of 3; /bans 2 for the next):", "P1: for good" }, commands.Run("/bans").Lines.Take(2));
        var last = commands.Run("/bans 3");
        Assert.Equal((5, "P20: for good", true), (last.Lines.Count, last.Lines[^1], last.StayOpen));
        Assert.Equal(last.Lines, commands.Run("/bans 9").Lines);
        Assert.True(ChatCommands.BansAPage + 1 <= PlayerChat.MostShownOpen);   // a part shows whole
    }

    // ------------------------------------------------------------ completing it

    private static string Choices(CommandLook look) => string.Join("|", look.Choices.Select(c => c.Text));

    [Theory]
    [InlineData("hello", "", "", null)]
    [InlineData("/", "kick|ban|bans|unban|allow|set|help", "", null)]
    [InlineData("/b", "ban|bans", "", null)]
    [InlineData("/ban", "ban|bans", " NAME [TIME]", null)]
    [InlineData("/x", "", "", 1)]
    [InlineData("/x y", "", "", 1)]
    [InlineData("/ban ", "Ann|Big Bob|Big Bobby|Cy|Dee", "NAME [TIME]", null)]
    [InlineData("/kick ", "Ann|Big Bob|Big Bobby|Cy", "NAME", null)]
    [InlineData("/ban b", "Big Bob|Big Bobby", "", null)]
    [InlineData("/ban big ", "Big Bob|Big Bobby", "", null)]
    [InlineData("/ban Ann", "Ann", " [TIME]", null)]
    [InlineData("/kick Zed", "", "", 6)]
    [InlineData("/kick Ann ", "", "", null)]           // Enter does it, so it isn't wrong
    [InlineData("/unban eve  ", "", "", null)]
    [InlineData("/kick Ann x", "", "", 6)]
    [InlineData("/ban Ann 2h ", "", "", null)]
    [InlineData("/ban Ann ", "30m|2h|1d|7d", "[TIME]", null)]
    [InlineData("/ban  Ann  3", "30m|3m|3h|3d", "", null)]
    [InlineData("/ban Ann 45", "45m|45h|45d", "", null)]
    [InlineData("/ban Ann 45m", "", "", null)]
    [InlineData("/ban Ann soon", "", "", 9)]
    [InlineData("/ban Ann 2h x", "", "", 12)]
    [InlineData("/unban ", "Eve", "NAME", null)]
    [InlineData("/help ", "kick|ban|bans|unban|allow|set|help", "[COMMAND]", null)]
    [InlineData("/help un", "unban", "", null)]
    [InlineData("/bans 2", "", "", null)]
    [InlineData("/bans two", "", "", 6)]
    [InlineData("/set ", "light|speed|word", "[SETTING] [VALUE]", null)]
    [InlineData("/set s", "speed", "", null)]
    [InlineData("/set light", "light", " [on|off]", null)]
    [InlineData("/set LIGHT ", "on|off", "[on|off]", null)]
    [InlineData("/set light o", "on|off", "", null)]
    [InlineData("/set light of ", "", "", 11)]
    [InlineData("/set speed ", "3", "[1-20]", null)]
    [InlineData("/set speed 1", "", "", null)]
    [InlineData("/set speed 21", "", "", 11)]
    [InlineData("/set speed 0", "", "", null)]         // (Enter says)
    [InlineData("/set speed x", "", "", 11)]
    [InlineData("/set word two of them", "", "", null)]
    [InlineData("/set sped 2", "", "", 5)]
    public void TheChoicesFitWhatsTyped(string line, string choices, string hint, int? wrong)
    {
        var look = new ChatCommands(new Game()).Look(line);
        Assert.Equal((choices, hint, wrong), (Choices(look), look.Hint, look.Wrong));
    }

    [Fact]
    public void ANameThatGoesOnPastASpaceIsOfferedWithTheTime()
    {
        var game = new Game();
        game.Here.Add("Big");
        var commands = new ChatCommands(game);
        Assert.Equal("Big Bob|Big Bobby|30m|2h|1d|7d", Choices(commands.Look("/ban Big ")));
        commands.Run("/ban Big 2h");
        commands.Run("/ban Big Bob 2h");
        Assert.Equal(new[] { "ban Big 120", "ban Big Bob 120" }, game.Done);
        // A guest is offered only what they may use.
        Assert.Equal("help", Choices(ChatCommands.Guest.Look("/")));
        Assert.Equal(1, ChatCommands.Guest.Look("/kick ").Wrong);
    }

    private static PlayerChat Typing(ICommandHost game, string text)
    {
        var chat = new PlayerChat { Commands = new ChatCommands(game) };
        chat.Open();
        chat.Press(null, text);
        return chat;
    }

    [Fact]
    public void TabPutsTheLitChoiceInAndGoesOnToTheNext()
    {
        var chat = Typing(new Game(), "/k");
        Assert.Equal(0, chat.Lit(chat.Look));
        chat.Complete();
        Assert.Equal("/kick", chat.Entry!.Text);
        chat.Press(null, " ");
        chat.Complete();
        Assert.Equal("/kick Ann", chat.Entry!.Text);
        chat.Complete();
        Assert.Equal("/kick Big Bob", chat.Entry!.Text);
        Assert.Equal(("Ann|Big Bob|Big Bobby|Cy", 1), (Choices(chat.Look), chat.Lit(chat.Look)));   // all still there
        chat.Complete(back: true);
        chat.Complete(back: true);
        Assert.Equal("/kick Cy", chat.Entry!.Text);   // round from the first to the last
        // Another key keeps what's there.
        chat.Press(TextKey.Backspace, null);
        Assert.Equal(("/kick C", "Cy"), (chat.Entry!.Text, Choices(chat.Look)));
        // Up and Down move the light, not the line; Tab then takes it.
        chat = Typing(new Game(), "/ban ");
        chat.Press(TextKey.Down, null);
        chat.Press(TextKey.Down, null);
        chat.Press(TextKey.Up, null);
        Assert.Equal(("/ban ", 1), (chat.Entry!.Text, chat.Lit(chat.Look)));
        chat.Complete();
        Assert.Equal("/ban Big Bob", chat.Entry!.Text);
        chat.Press(null, " ");
        chat.Complete();
        Assert.Equal("/ban Big Bob 30m", chat.Entry!.Text);
    }

    [Fact]
    public void TabDoesNothingInAMessageNorBeforeTheEndOfACommand()
    {
        var chat = Typing(new Game(), "kick A");
        chat.Complete();
        Assert.Equal("kick A", chat.Entry!.Text);
        Assert.Equal(PlayerChat.Keys, chat.KeysNow);
        chat = Typing(new Game(), "/kick A");
        Assert.Equal(PlayerChat.CommandKeys, chat.KeysNow);
        chat.Press(TextKey.Left, null);
        chat.Complete();
        Assert.Equal("/kick A", chat.Entry!.Text);
        Assert.Empty(chat.Look.Choices);
        chat.Close();
        chat.Complete();
        Assert.Null(chat.Entry);
    }

    [Fact]
    public void TheLightStaysOnItsPlayerAsOthersLeave()
    {
        var game = new Game();
        var chat = Typing(game, "/kick ");
        chat.Press(TextKey.Up, null);   // round to Cy
        game.Here.Remove("Ann");
        Assert.Equal(2, chat.Lit(chat.Look));
        chat.Complete();
        Assert.Equal("/kick Cy", chat.Entry!.Text);
    }

    [Fact]
    public void ACommandIsDoneNeverSent()
    {
        var game = new Game();
        var chat = Typing(game, "/kick a");
        chat.Press(TextKey.Down, null);   // Enter does the line as it's typed, whatever is lit
        Assert.Equal(PlayerChat.Pressed.Done, chat.Press(TextKey.Select, null));
        Assert.Null(chat.Entry);
        Assert.Equal(new[] { "kick Ann" }, game.Done);
        Assert.Equal(new[] { ChatMessage.Notice("Done.") }, chat.TakeAnswers());
        Assert.Empty(chat.TakeAnswers());
        // However many, and with spaces before them, as cleaning takes those off.
        for (int i = 0; i < 3 * PlayerChat.Burst; ++i)
            Assert.True(chat.Say("  /unban Eve"));
        Assert.Equal(1 + 3 * PlayerChat.Burst, game.Done.Count);
        Assert.Empty(chat.TakeSent());
        // The long answers leave the line open, empty.
        chat.Open();
        chat.Press(null, "/help");
        Assert.Equal(PlayerChat.Pressed.Done, chat.Press(TextKey.Select, null));
        Assert.Equal("", chat.Entry!.Text);
        // The host passes none on, whatever a guest's game sent.
        var host = new HostChat();
        Assert.False(host.Take(1, "a", "Ann", " /kick Bob", 0, _ => { }));
        Assert.True(host.Take(1, "a", "Ann", "and/or", 0, _ => { }));
        Assert.Equal(new[] { "and/or" }, host.TakeAll().Select(m => m.Text));
    }

    [Fact]
    public void ALineOfTheGamesOwnHasNoWriter()
    {
        var chat = new PlayerChat();
        Assert.Equal(new ChatMessage("", "", "Bob was removed"), chat.Show(new ChatMessage("", "Mallory", " Bob  was removed")));
        Assert.Equal("?", chat.Show(new ChatMessage("a", "", "Hi"))!.From);
    }

    // ------------------------------------------------------------ the bans

    [Fact]
    public void ABanHoldsForItsTimeAndItsAddressAWeekAtMost()
    {
        var now = Noon;
        var bans = new Bans { Clock = () => now };
        bans.Add("b", "Bob", TimeSpan.FromHours(2), "203.0.113.9", out _);
        bans.Add("c", "Cy", null, "198.51.100.7", out _);
        Assert.Equal(("b", false), (bans.Of("b", null)!.Value.Ban.Id, bans.Of("b", null)!.Value.ByAddress));
        Assert.Equal(("b", true), (bans.Of("new", "203.0.113.9")!.Value.Ban.Id, bans.Of("new", "::ffff:203.0.113.9")!.Value.ByAddress));
        Assert.Null(bans.Of("new", "203.0.113.10"));
        Assert.Null(bans.Of("new", null));
        now = Noon.AddHours(2);
        Assert.Null(bans.Of("b", "203.0.113.9"));
        Assert.Equal(new[] { "c" }, bans.All.Select(b => b.Id));
        now = Noon + Bans.AddressTime;
        Assert.Null(bans.Of("new", "198.51.100.7"));
        Assert.NotNull(bans.Of("c", null));
        // Banned again, the new ban is in the old one's place.
        bans.Add("c", "Cy", TimeSpan.FromMinutes(30), null, out _);
        Assert.Equal(now.AddMinutes(30), Assert.Single(bans.All).Until);
        Assert.True(bans.Remove("c", out _));
        Assert.False(bans.Remove("c", out _));
        Assert.Empty(bans.All);
    }

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]
    [InlineData("100.101.102.103", "100.101.102.103")]   // Tailscale's: one computer's
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("10.1.2.3", null)]
    [InlineData("172.16.0.1", null)]
    [InlineData("172.32.0.1", "172.32.0.1")]
    [InlineData("192.168.1.24", null)]
    [InlineData("::ffff:192.168.1.24", null)]
    [InlineData("169.254.1.1", null)]
    [InlineData("127.0.0.1", null)]
    [InlineData("::1", null)]
    [InlineData("fe80::1", null)]
    [InlineData("fd00::1", null)]
    [InlineData("2001:db8:9:9::77", null)]                // this computer's own network
    [InlineData("198.51.100.1", null)]                    // this computer's own address
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("nowhere", null)]
    public void AnAddressOnTheHostsOwnNetworkIsNeverBanned(string? address, string? banned) =>
        Assert.Equal(banned, BanAddress.Bannable(address, new[] { "198.51.100.1", "2001:db8:9:9::1", "fe80::2%eth0" }));

    [Fact]
    public void TheBansAreKeptInTheirFile()
    {
        var bans = new Bans(File_) { Clock = () => Noon };
        Assert.Null(bans.Problem);
        Assert.False(File.Exists(File_));
        bans.Add("b", "Bøb \"x\"", TimeSpan.FromDays(3), "203.0.113.9", out string? error);
        bans.Add("c", "Cy", null, null, out _);
        Assert.Null(error);
        var again = new Bans(File_) { Clock = () => Noon };
        Assert.Equal(bans.All, again.All);
        // Another game of this computer's bans too: neither loses the other's.
        again.Add("d", "Dee", null, null, out _);
        bans.Remove("c", out _);
        Assert.Equal(new[] { "b", "d" }, new Bans(File_) { Clock = () => Noon }.All.Select(b => b.Id));
        // One that's over is gone from the file at the next change.
        new Bans(File_) { Clock = () => Noon.AddDays(4) }.Add("e", "Eve", null, null, out _);
        Assert.DoesNotContain("203.0.113.9", File.ReadAllText(File_));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{\"Version\":2,\"Bans\":[]}")]
    [InlineData("{\"Version\":1,\"Bans\":[null]}")]
    [InlineData("{\"Version\":1,\"Bans\":[{\"Name\":\"Bob\"}]}")]
    public void ABadFileIsSaidAndKeptBesideBeforeItsWrittenOver(string text)
    {
        File.WriteAllText(File_, text);
        var bans = new Bans(File_);
        Assert.Contains("couldn't be read", bans.Problem);
        Assert.Empty(bans.All);
        Assert.Equal(text, File.ReadAllText(File_));
        bans.Add("b", "Bob", null, null, out string? error);
        Assert.Null(error);
        Assert.Null(bans.Problem);
        bans.Add("c", "Cy", null, null, out _);
        Assert.Equal(2, new Bans(File_).All.Count);
        Assert.Equal(text, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, "*.bad"))));
    }

    [Fact]
    public void ABanThatCantBeWrittenHoldsForTheRun()
    {
        string blocked = Path.Combine(_folder, "file");
        File.WriteAllText(blocked, "");
        var bans = new Bans(Path.Combine(blocked, Bans.FileName));   // a file where its folder should be
        bans.Add("b", "Bob", null, null, out string? error);
        Assert.NotNull(error);
        bans.Add("c", "Cy", null, null, out _);
        Assert.Equal(new[] { "b", "c" }, bans.All.Select(b => b.Id));
    }

    [Fact]
    public void TheWordsSayWhenByTheReadersOwnClock()
    {
        var until = new DateTimeOffset(DateTime.Now.Year, 1, 3, 18, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(DateTime.Now.Year, 1, 3, 18, 0, 0)));
        Assert.Equal("You're banned from this host's games until 3 January, 18:00.", Bans.Refusal(false, until));
        Assert.Equal("Your internet address is banned from this host's games until 3 January, 18:00.", Bans.Refusal(true, until.ToUniversalTime()));
        Assert.Equal("You're banned from this host's games.", Bans.Refusal(false, null));
        Assert.Equal("The host removed you from the game.", Bans.PutOut(false, null));
        Assert.Equal("The host banned you from their games for good.", Bans.PutOut(true, null));
        Assert.Equal(until, Bans.Received(Bans.Sent(until)));
        Assert.Null(Bans.Received(Bans.Sent(null)));
        Assert.Null(Bans.Received(long.MaxValue));   // whatever a host sends
        Assert.Null(Bans.Received(-5));
        Assert.NotNull(Bans.When(Bans.Received(DateTimeOffset.MaxValue.AddDays(-2).ToUnixTimeSeconds())!.Value));
        // A guest's game says it afresh, not in the host's words.
        var sent = new Protocol.Welcome(JoinResult.Banned, "", 0, "the host's words", Until: Bans.Sent(until));
        Assert.Equal(Bans.Refusal(false, until), Protocol.ReadWelcome(Protocol.EncodeHandshake(sent)).Message);
        Assert.Equal(Protocol.WelcomeAction.Leave, Protocol.OnWelcome(sent, alreadyIn: false));
    }

    // ------------------------------------------------------------ the host's game

    private static HostSession NewHost()
    {
        var host = HostSession.New(new GameSettings(), NewGameData.Load(DataDir, Systems.Map), "host", "Host", Systems, TestContent.Shapes);
        host.Connections.AddressOf = peer => $"203.0.113.{peer}";
        return host;
    }

    private static JoinResult Join(HostSession host, long peer, string id, string name, bool intro = false) =>
        host.Hello(peer, id, name, Protocol.Version, intro).Result;

    private static string[] Said(HostSession host) => host.TakeChat().Select(m => m.Text).ToArray();

    private static string[] Names(HostSession host, bool gone = false) => host.Players(gone).Select(p => p.Name).ToArray();

    [ContentFact]
    public void AKickedPlayerIsOutTheirShipWaitingAndMayJoinAgain()
    {
        var host = NewHost();
        Assert.Equal(JoinResult.Joined, Join(host, 1, "a", "Ann"));
        Assert.Equal(JoinResult.Joined, Join(host, 2, "b", "Bob"));
        var commands = new ChatCommands(host);
        Assert.Empty(commands.Run("/kick bob").Lines);   // everyone is told
        Assert.Equal(new[] { "Bob was removed by the host." }, Said(host));
        Assert.Equal(new[] { new PutOutGuest(2, false, null) }, host.TakePutOut());
        Assert.Empty(host.TakePutOut());
        Assert.False(host.InGame(2));
        Assert.Equal(new long[] { 1 }, host.GuestPeers);
        Assert.False(host.World.Find("b")!.Present);
        // Nothing more is taken from that connection, a hello neither; the one closed, they may come back.
        Assert.False(host.GuestChat(2, "Hey"));
        Assert.Null(host.Greeted(2, new Protocol.Hello("b", "Bob", false)));
        host.GuestLeft(2);
        Assert.Equal(JoinResult.Rejoined, Join(host, 3, "b", "Bob"));
        Assert.Equal(new[] { "Ann", "Bob" }, Names(host));
    }

    [ContentFact]
    public void ABannedPlayerIsRefusedByTheirIdAndByTheirAddress()
    {
        var host = NewHost();
        var now = Noon;
        host.Connections.Bans.Clock = () => now;
        Join(host, 7, "b", "Bob");
        var said = new ChatCommands(host).Run("/ban Bob 2h").Lines;
        Assert.Equal($"Bob is banned until {Bans.When(Noon.AddHours(2))}.", said[0]);
        Assert.Contains("internet address is kept out too", said[1]);
        Assert.Equal(new[] { new PutOutGuest(7, true, Noon.AddHours(2)) }, host.TakePutOut());
        host.GuestLeft(7);
        var refused = host.Hello(8, "b", "Robert", Protocol.Version);
        Assert.Equal((JoinResult.Banned, Bans.Sent(Noon.AddHours(2))), (refused.Result, refused.Until));
        Assert.False(host.InGame(8));
        host.Connections.AddressOf = _ => "203.0.113.7";
        Assert.Equal(JoinResult.AddressBanned, Join(host, 9, "new", "New"));
        Assert.DoesNotContain("New", Names(host, gone: true));
        now = Noon.AddHours(2);
        Assert.Equal(JoinResult.Joined, Join(host, 9, "new", "New"));
        Assert.Equal(JoinResult.Rejoined, Join(host, 10, "b", "Bob"));
    }

    [ContentFact]
    public void OneWhoHasLeftCanStillBeBannedAndLetBackIn()
    {
        var host = NewHost();
        Join(host, 1, "b", "Big Bob");
        host.GuestLeft(1);
        Assert.Empty(Names(host));
        Assert.Equal("has left", Assert.Single(host.Players(gone: true)).About);
        var commands = new ChatCommands(host);
        Assert.Equal("No player called \"big bob\" is in the game.", commands.Run("/kick big bob").Lines[0]);
        Assert.Equal("Big Bob is banned for good.", commands.Run("/ban big bob").Lines[0]);
        Assert.Empty(host.TakePutOut());
        Assert.Empty(Said(host));   // the others saw them leave
        Assert.Equal(new[] { "Banned:", "Big Bob: for good" }, commands.Run("/bans").Lines);
        Assert.Equal(JoinResult.Banned, Join(host, 2, "b", "Big Bob"));
        Assert.Equal(new[] { "Big Bob may join again." }, commands.Run("/unban big").Lines);
        Assert.Equal(JoinResult.Rejoined, Join(host, 2, "b", "Big Bob"));
    }

    [ContentFact]
    public void AnAddressAtHomeIsntBannedAndOthersThereGetIn()
    {
        var host = NewHost();
        host.Connections.AddressOf = _ => "192.168.1.24";
        Join(host, 1, "b", "Bob");
        Assert.Contains("your own network", new ChatCommands(host).Run("/ban Bob").Lines[1]);
        Assert.Equal(JoinResult.Banned, Join(host, 2, "b", "Bob"));
        Assert.Equal(JoinResult.Joined, Join(host, 3, "a", "Ann"));
    }

    [ContentFact]
    public void PlayersOfTheSameNameHaveNumbersThatStayTheirs()
    {
        var host = NewHost();
        Join(host, 1, "b1", "Bob");
        Assert.Equal(new[] { "Bob" }, Names(host));
        Join(host, 2, "b2", "bob");
        Assert.Equal(new[] { "Bob #1", "bob #2" }, Names(host));
        // One who takes a number for a name doesn't move anyone else's.
        Join(host, 3, "b3", "Bob #1");
        Assert.Equal(new[] { "Bob #1", "bob #2", "Bob #1 #1" }, Names(host));
        Assert.Equal("\"bob\" has been the name of Bob #1, bob #2. Write which.", new ChatCommands(host).Run("/kick bob").Lines[0]);
        // Nor does one leaving, nor coming back under another name; whose number that was is no one's then.
        host.GuestLeft(1);
        Assert.Equal(new[] { "bob #2", "Bob #1 #1" }, Names(host));
        Join(host, 1, "b1", "Rob");
        Assert.Equal(new[] { "bob #2", "Bob #1 #1", "Rob" }.Order(), Names(host).Order());
        host.GuestLeft(1);   // (four players at most)
        Assert.Equal(JoinResult.Joined, Join(host, 4, "b4", "Bob"));
        Assert.Equal(new[] { "bob #2", "Bob #1 #1", "Bob #3" }.Order(), Names(host).Order());
        host.GuestLeft(4);
        Join(host, 4, "b4", "Bob");
        Assert.Contains("Bob #3", Names(host));
        new ChatCommands(host).Run("/kick bob #2");
        Assert.False(host.World.Find("b2")!.Present);
        Assert.Equal(new[] { "bob #2 was removed by the host." }, Said(host));
        Assert.True(host.World.Find("b3")!.Present);
        host.GuestLeft(4);
        // The host isn't among them, nor one the game refused.
        Join(host, 4, "host", "Host");
        Assert.DoesNotContain("Host", Names(host, gone: true));
    }

    [ContentFact]
    public void OneWatchingTheIntroOrRejoiningALoadedGameCanBePutOut()
    {
        var host = NewHost();
        Assert.Equal(JoinResult.Intro, Join(host, 1, "a", "Ann", intro: true));
        Join(host, 2, "b", "Bob");
        Assert.Equal("watching the intro", host.Players(gone: false)[0].About);
        var commands = new ChatCommands(host);
        commands.Run("/kick Ann");
        Assert.Empty(host.World.WatchingIntro);
        Assert.Null(host.GuestIntroShown(1));
        host.GuestLeft(1);
        // A load in the session: Bob is told, and hasn't said hello again yet.
        host.LoadInSession(host.SaveJson()!, Systems, TestContent.Shapes);
        Assert.Equal(new[] { "Bob" }, Names(host));
        host.TakePutOut();
        commands.Run("/ban Bob");
        Assert.Equal(2, Assert.Single(host.TakePutOut()).Peer);
        Assert.Null(host.Greeted(2, new Protocol.Hello("b", "Bob", false, host.Game)));
        host.GuestLeft(2);
        Assert.Equal(JoinResult.Banned, Join(host, 3, "b", "Bob"));
    }

    [ContentFact]
    public void AnotherAtABannedAddressStaysInThroughALoad()
    {
        var host = NewHost();
        host.Connections.AddressOf = _ => "203.0.113.5";   // both behind one address
        Join(host, 1, "a", "Ann");
        Join(host, 2, "b", "Bob");
        new ChatCommands(host).Run("/ban Bob");
        Assert.True(host.InGame(1));
        host.LoadInSession(host.SaveJson()!, Systems, TestContent.Shapes);
        Assert.Equal(JoinResult.Rejoined, Join(host, 1, "a", "Ann"));
        host.GuestLeft(1);
        Assert.Equal(JoinResult.AddressBanned, Join(host, 3, "a", "Ann"));   // but not anew
    }

    [ContentFact]
    public void AConnectionPutOutIsClosedInTimeWhateverItDoes()
    {
        var host = NewHost();
        double now = 100;
        host.Clock = () => now;
        Join(host, 1, "b", "Bob");
        new ChatCommands(host).Run("/kick Bob");
        Assert.Empty(host.TakePeersToDrop());
        now += HostSession.HelloSeconds;
        Assert.Equal(new long[] { 1 }, host.TakePeersToDrop());
    }

    [ContentFact]
    public void AHostWhosAloneHasTheCommandsButNoOneToWriteTo()
    {
        var host = NewHost();
        var me = new PlayerSession(Systems, null, "host", 32) { ChatReaders = () => host.GuestPeers.Count() };
        me.Chat.Commands = new ChatCommands(host);
        me.Observe(host.World.Snapshot());
        var log = new List<string>();
        me.Logged += log.Add;
        me.OpenChat();
        me.PressChat(null, "Hello?");
        me.PressChat(TextKey.Select, null);
        Assert.Equal(("Hello?", PlayerSession.ChatAlone), (me.Chat.Entry!.Text, me.Notice));
        Assert.Empty(me.Chat.TakeSent());
        me.PressChat(TextKey.Cancel, null);
        me.OpenChat();
        me.PressChat(TextKey.Select, null);   // nothing written: it only closes
        Assert.Null(me.Chat.Entry);
        me.OpenChat();
        me.PressChat(null, "/bans");
        Assert.Contains(PlayerChat.CommandKeys, me.MessageLines());
        me.PressChat(TextKey.Select, null);
        foreach (var answer in me.Chat.TakeAnswers())
            me.ShowChat(answer);
        Assert.Equal(new[] { PlayerSession.ChatAlone, "Chat: No one is banned." }, log);
        // A load in the session keeps the commands.
        Assert.Equal(7, me.ForLoadedGame(1).Chat.Commands.Look("/").Choices.Count);
    }

    [ContentTheory]
    [InlineData("203.0.113.5")]
    [InlineData("2001:db8:1:2::5")]
    public void OneLetBackInWhoseAddressIsStillKeptOutWithAnotherIsSaid(string address)
    {
        var host = NewHost();
        host.Connections.AddressOf = _ => address;   // both behind one
        Join(host, 1, "a", "Ann");
        Join(host, 2, "b", "Bob");
        var commands = new ChatCommands(host);
        commands.Run("/ban Ann");
        commands.Run("/ban Bob");
        Assert.StartsWith("Bob isn't banned any more, but their internet address still is, with Ann's ban, until ", commands.Run("/unban Bob").Lines[0]);
        Assert.Equal(JoinResult.AddressBanned, Join(host, 3, "b", "Bob"));
        Assert.Equal(new[] { "Ann may join again." }, commands.Run("/unban Ann").Lines);
        Assert.Equal(JoinResult.Rejoined, Join(host, 3, "b", "Bob"));
    }

    [ContentFact]
    public void OnlyTheLatestToLeaveAreKeptAndAConnectionIsOnePlayers()
    {
        var host = NewHost();
        Join(host, 1, "a", "Ann");
        for (int i = 0; i < HostRoster.MostGone + 20; ++i)
        {   // a game that isn't ours, each time as someone new
            Join(host, 100 + i, $"x{i}", "X", intro: true);
            host.GuestLeft(100 + i);
        }
        var gone = host.Players(gone: true).Where(p => p.About == "has left").ToList();
        Assert.Equal((HostRoster.MostGone, $"x{HostRoster.MostGone + 19}"), (gone.Count, gone[0].Id));   // the last to leave first
        Assert.Equal(gone.Count, gone.Select(p => p.Name).Distinct().Count());
        // After a load in the session, someone else on the same connection: the one before has left.
        host.LoadInSession(host.SaveJson()!, Systems, TestContent.Shapes);
        Join(host, 1, "z", "Zed");
        Assert.Equal(new[] { "Zed" }, Names(host));
        host.GuestLeft(1);
        Assert.Empty(Names(host));
    }

    [ContentFact]
    public void BansOfTheSameNameAreNumberedAndABadFileIsSaid()
    {
        var host = NewHost();
        Assert.Null(host.BansProblem);
        foreach (string id in new[] { "b1", "b2" })
            host.Connections.Bans.Add(id, "Bob", null, null, out _);
        Assert.Equal(new[] { "Bob #1", "Bob #2" }, host.Banned.Select(b => b.Name));
        new ChatCommands(host).Run("/unban Bob #1");
        Assert.Equal("b2", Assert.Single(host.Banned).Id);
        File.WriteAllText(File_, "?");
        host.Connections.Bans = new Bans(File_);
        Assert.StartsWith("bans.json couldn't be read", Assert.Single(new ChatCommands(host).Run("/bans").Lines));
    }

    [Fact]
    public void AWholeNameThatWasAnothersIsNeverTakenForTheStartOfOne()
    {
        var game = new Game();
        game.Here.Add("Deena");   // Dee has left
        game.Were["Bob"] = new[] { "Rob", "Bob #2" };
        game.Here.Add("Bob #2");
        var commands = new ChatCommands(game);
        Assert.StartsWith("No player called", commands.Run("/kick Dee").Lines[0]);
        foreach (string line in new[] { "/kick Bob", "/ban Bob", "/ban Bob 2h", "/unban bob" })
            Assert.Equal($"\"{(line.EndsWith("bob") ? "bob" : "Bob")}\" has been the name of Rob, Bob #2. Write which.", commands.Run(line).Lines[0]);
        Assert.Empty(game.Done);
        Assert.Equal(("Bob #2", null), (Choices(commands.Look("/kick Bob")), commands.Look("/kick Bob").Wrong));   // still offered
        commands.Run("/kick Bo");   // a start isn't a name
        commands.Run("/ban Bob #2 2h");
        Assert.Equal(new[] { "kick Bob #2", "ban Bob #2 120" }, game.Done);
    }

    [ContentFact]
    public void ANameTypedNeverComesToMeanAnotherPlayer()
    {
        // One leaves, of two.
        var host = NewHost();
        var commands = new ChatCommands(host);
        Join(host, 1, "b1", "Bob");
        Join(host, 2, "b2", "Bob");
        host.GuestLeft(1);
        Assert.StartsWith("\"Bob\" has been the name of", commands.Run("/kick Bob").Lines[0]);
        Assert.True(host.InGame(2));
        // One comes back under another name; another then takes theirs.
        host = NewHost();
        commands = new ChatCommands(host);
        Join(host, 1, "b1", "Bob");
        Join(host, 2, "x", "Bobby");
        host.GuestLeft(1);
        Join(host, 1, "b1", "Rob");
        Assert.Equal("\"Bob\" has been the name of Rob. Write which.", commands.Run("/kick Bob").Lines[0]);
        Join(host, 3, "b3", "Bob");
        Assert.Equal(new[] { "Bob #1", "Bobby", "Rob" }, Names(host).Order(StringComparer.Ordinal));
        commands.Run("/ban Bob");
        Assert.Equal(3, host.GuestPeers.Count());
        // Back under the first again, it's still not theirs alone.
        host.GuestLeft(1);
        Join(host, 1, "b1", "Bob");
        Assert.Contains("Bob #2", Names(host));
        // One whose name ends as a time does.
        host = NewHost();
        host.Connections.Bans.Clock = () => Noon;
        Join(host, 1, "b1", "Bob");
        Join(host, 2, "x", "Bob 2h");
        Assert.Equal(new[] { "Bob", "Bob 2h #1" }, Names(host));
        new ChatCommands(host).Run("/ban Bob 2h");
        Assert.Equal(("b1", Noon.AddHours(2)), (Assert.Single(host.Connections.Bans.All).Id, host.Connections.Bans.All[0].Until));
    }

    [ContentFact]
    public void ABanIsCalledAsItsPlayerIsAndStaysSo()
    {
        var host = NewHost();
        var now = Noon;
        host.Connections.Bans.Clock = () => now;
        host.Connections.Bans.Add("old", "Bob", null, null, out _);   // from another day
        var commands = new ChatCommands(host);
        for (int i = 1; i <= 3; ++i)
            Join(host, i, $"b{i}", "Bob");
        commands.Run("/ban Bob #2 2h");
        commands.Run("/ban Bob #1");
        commands.Run("/ban Bob #3");
        Assert.Equal(new[] { "old Bob #4", "b2 Bob #2", "b1 Bob #1", "b3 Bob #3" }, host.Banned.Select(b => $"{b.Id} {b.Name}"));
        now = Noon.AddHours(2);   // one runs out
        Assert.Equal(new[] { "Bob #1 may join again." }, commands.Run("/unban Bob #1").Lines);
        Assert.StartsWith("No player called \"Bob #1\" is banned", commands.Run("/unban Bob #1").Lines[0]);
        Assert.Equal(new[] { "old", "b3" }, host.Banned.Select(b => b.Id));
    }

    [Fact]
    public void TheNamesGivenAreKeptToSoMany()
    {
        var names = new PlayerNames();
        Assert.Equal("Bob", names.Name("b1", "Bob"));
        Assert.Equal("bob #2", names.Name("b2", "bob"));
        Assert.Equal("Bob #1", names.Called("b1"));
        for (int i = 0; i < 3 * PlayerNames.MostKept; ++i)   // one player over and over, as someone else each time
            names.Name("x", $"X{i}");
        Assert.Null(names.Whose("X0"));
        Assert.Equal(new[] { $"X{3 * PlayerNames.MostKept - 1}" }, names.Whose($"X{3 * PlayerNames.MostKept - 2}"));
        // Those of the players there stay, the name they share too.
        Assert.Equal(new[] { "Bob #1", "bob #2" }, names.Whose("BOB"));
        Assert.Equal("Bob #3", names.Name("b3", "Bob"));
        names.Forget("b2");
        Assert.Equal(new[] { "Bob #1", "Bob #3" }, names.Whose("Bob"));
        Assert.Empty(names.Whose("Bob #2")!);
        Assert.Equal("Bob #4", names.Name("b4", "Bob"));
        Assert.Equal("Bob #2", names.Name("b2", "Bob"));   // their own again
    }

    [ContentFact]
    public void ANameThatEndsAsANumberOrATimeNeverComesToMeanAnotherEither()
    {
        // Two of one such name, one of whom leaves.
        foreach (string name in new[] { "Bob 2h", "Bob #1", "Alex 3D" })
        {
            var game = NewHost();
            Join(game, 1, "x", name);
            Join(game, 2, "y", name);
            string said = $"\"{name}\" has been the name of {name} #1, {name} #2. Write which.";
            Assert.Equal(said, new ChatCommands(game).Run($"/kick {name}").Lines[0]);
            game.GuestLeft(1);
            Assert.Equal(said, new ChatCommands(game).Run($"/kick {name}").Lines[0]);
            Assert.True(game.InGame(2));
            new ChatCommands(game).Run($"/kick {name} #2");
            Assert.False(game.InGame(2));
        }
        // One leaves, another's name going on from theirs.
        var host = NewHost();
        Join(host, 1, "x", "Ann 2d");
        Join(host, 2, "y", "Ann 2days");
        host.GuestLeft(1);
        new ChatCommands(host).Run("/kick Ann 2d");
        Assert.True(host.InGame(2));
        // The number one has for a name isn't given to another.
        host = NewHost();
        Join(host, 1, "x", "Bob #1");
        Join(host, 2, "b1", "Bob");
        Join(host, 3, "b2", "Bob");
        Assert.Equal(new[] { "Bob #1 #1", "Bob #2", "Bob #3" }, Names(host).Order(StringComparer.Ordinal));
        Assert.Equal("\"Bob #1\" has been the name of Bob #1 #1. Write which.", new ChatCommands(host).Run("/kick Bob #1").Lines[0]);
        Assert.Equal("\"Bob #1\" has been the name of Bob #1 #1. Write which.", new ChatCommands(host).Run("/ban Bob #1").Lines[0]);
        host.GuestLeft(1);
        Join(host, 1, "x", "Bob");
        Assert.Equal(new[] { "Bob #2", "Bob #3", "Bob #4" }, Names(host).Order(StringComparer.Ordinal));   // nor to them
        // Nor is a number another's name: it's said who has it for one, once whose it was has left.
        host = NewHost();
        Join(host, 1, "b1", "Bob");
        Join(host, 2, "b2", "Bob");
        Join(host, 3, "x", "Bob #1");
        host.GuestLeft(1);
        Assert.Equal("No player called \"Bob #1\" is in the game. It has been the name of Bob #1 #1 too.", new ChatCommands(host).Run("/kick Bob #1").Lines[0]);
        host = NewHost();
        Join(host, 1, "x", "Bob #1");
        Join(host, 2, "b", "Bob");
        Assert.Equal("\"Bob #1\" has been the name of Bob #1 #1. Write which.", new ChatCommands(host).Run("/ban Bob #1").Lines[0]);   // not Bob, and no time
        // Two Bobs, and one called as the ban of one is written: it's the Bobs who are said.
        host = NewHost();
        Join(host, 1, "b1", "Bob");
        Join(host, 2, "b2", "Bob");
        Join(host, 3, "x", "Bob 2h");
        Assert.Equal("\"Bob\" has been the name of Bob #1, Bob #2. Write which.", new ChatCommands(host).Run("/ban Bob 2h").Lines[0]);
        Assert.Empty(host.Connections.Bans.All);
        // A ban for a time is still read so, though one is called that and the other has left; and shows no red.
        host = NewHost();
        Join(host, 1, "b", "Bob");
        Join(host, 2, "x", "Bob 2h");
        host.GuestLeft(1);
        Assert.Null(new ChatCommands(host).Look("/ban Bob 2h").Wrong);
        new ChatCommands(host).Run("/ban Bob 2h");
        Assert.Equal("b", Assert.Single(host.Connections.Bans.All).Id);
    }

    [Fact]
    public void OfANameManyHaveHadTheLatestAreSaid()
    {
        var names = new PlayerNames();
        for (int i = 0; i < 125; ++i)
        {
            names.Name($"b{i}", "Bob");
            if (i < 124)
                names.Forget($"b{i}");
        }
        Assert.Equal(new[] { names.Called("b124")! }, names.Whose("Bob"));
        // One who's still there stays noted however many come and go.
        names = new PlayerNames();
        names.Name("stays", "Bob");
        for (int i = 0; i < 50; ++i)
        {
            names.Name($"b{i}", "Bob");
            names.Forget($"b{i}");
        }
        Assert.Equal(new[] { "Bob #1" }, names.Whose("Bob"));
    }

    [Fact]
    public void WhoseALabelIsStaysNotedHoweverManyHaveItForAName()
    {
        var names = new PlayerNames();
        names.Name("b1", "Bob");
        names.Name("b2", "Bob");
        names.Forget("b1");
        for (int i = 0; i < 25; ++i)
        {
            names.Name($"x{i}", "Bob #1");
            names.Forget($"x{i}");
        }
        Assert.Equal("Bob #1", names.Name("b1", "Bob"));
        for (int i = 0; i < PlayerNames.MostKept + 100; ++i)
            names.Name("y", $"Y{i}");
        Assert.Equal("Bob #3", names.Name("b3", "Bob"));
    }
}
