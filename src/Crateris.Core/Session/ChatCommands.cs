// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Globalization;

namespace Crateris.Core.Session;

/// <summary>A player as a command names them: their name in the chat, numbered if another has had the same (<see cref="PlayerNames"/>), and what else to say of them.</summary>
public sealed record NamedPlayer(string Name, string Id, string? About = null);

/// <summary>What the host's commands act on: the game this program hosts.</summary>
public interface ICommandHost
{
    /// <summary>The players connected, the host left out; with <paramref name="gone"/>, after them those who have left since hosting began.</summary>
    IReadOnlyList<NamedPlayer> Players(bool gone);

    /// <summary>The players banned.</summary>
    IReadOnlyList<NamedPlayer> Banned { get; }

    /// <summary>Those who have been called this since hosting began, as they're called now, in the game or not; null if no one has.</summary>
    /// <param name="unclear">A name that ends as a number or a time too (<see cref="PlayerNames.Whose"/>).</param>
    IReadOnlyList<string>? Called(string name, bool unclear);

    /// <summary>Puts a player out: what to answer.</summary>
    IReadOnlyList<string> Kick(string id);

    /// <summary>Puts a player out and keeps them out, for good or for a time: what to answer.</summary>
    IReadOnlyList<string> Ban(string id, TimeSpan? time);

    /// <summary>Lets a banned player back in: what to answer.</summary>
    IReadOnlyList<string> Unban(string id);

    /// <summary>The players whose ship someone asks for, with another key than the ship's.</summary>
    IReadOnlyList<NamedPlayer> Asking => Array.Empty<NamedPlayer>();

    /// <summary>The signs of those who ask for this player's ship (<see cref="Net.PlayerKey.SignOf"/>).</summary>
    IReadOnlyList<string> Signs(string id) => Array.Empty<string>();

    /// <summary>Lets whoever has this sign have the player's ship, or without one says which there are: what to answer.</summary>
    IReadOnlyList<string> Allow(string id, string? sign) => Array.Empty<string>();

    /// <summary>Whether the game keeps its players' ships (a melee doesn't).</summary>
    bool KeepsShips => true;

    /// <summary>The settings of the game that may be changed while it's played.</summary>
    IReadOnlyList<HostSetting> Settings => Array.Empty<HostSetting>();

    /// <summary>The bans, a line each.</summary>
    IReadOnlyList<string> BanLines { get; }

    /// <summary>What's wrong with the bans, if they couldn't be read; or null.</summary>
    string? BansProblem { get; }
}

/// <summary>A choice for the word being typed: what Tab puts in the line from <paramref name="From"/> on (a character's place in it), and what it is.</summary>
public sealed record CommandChoice(string Text, int From, string? About = null);

/// <summary>A command's line as it's typed: the choices that fit, what's still to come, and from where on it can't be right (null: nowhere).</summary>
public sealed record CommandLook(IReadOnlyList<CommandChoice> Choices, string Hint = "", int? Wrong = null)
{
    public static readonly CommandLook Nothing = new(Array.Empty<CommandChoice>());
}

/// <summary>What a command answers, to whoever typed it alone, and whether the line stays open to read it.</summary>
public sealed record CommandAnswer(IReadOnlyList<string> Lines, bool StayOpen = false);

/// <summary>
/// The chat's commands, lines that start with <c>/</c> (docs/plans/online-lobby.md,
/// "Kick and ban"): one table, from which come what a line does, what it's
/// answered, <c>/help</c>, and what completes it as it's typed (as
/// Minecraft's). A command added to the table has them all.
/// </summary>
public sealed class ChatCommands
{
    /// <summary>What a command's line starts with.</summary>
    public const char Mark = '/';

    /// <summary>How many bans <c>/bans</c> lists at once.</summary>
    public const int BansAPage = 8;

    /// <summary>A guest's: the host's commands are only refused.</summary>
    public static readonly ChatCommands Guest = new(null);

    private readonly ICommandHost? _host;
    private readonly IReadOnlyList<Command> _table;

    /// <param name="host">The game hosted, for the host's own chat; null for a guest's.</param>
    public ChatCommands(ICommandHost? host)
    {
        _host = host;
        var here = new NameWord("NAME", () => _host!.Players(gone: false), (n, unclear) => _host!.Called(n, unclear), "No player called \"{0}\" is in the game.");
        var known = new NameWord("NAME", () => _host!.Players(gone: true), (n, unclear) => _host!.Called(n, unclear), "No player called \"{0}\" has been in the game.");
        var banned = new NameWord("NAME", () => _host!.Banned, (n, unclear) => _host!.Called(n, unclear), "No player called \"{0}\" is banned.");
        var asking = new NameWord("NAME", () => _host!.Asking, (n, unclear) => _host!.Called(n, unclear), "No player called \"{0}\" is asking for their ship.");
        var all = new Command[]
        {
            new("kick", "puts a player out of the game. They may join again at once.", "/kick Bob", false, new Word[] { here },
                w => new(_host!.Kick((string)w[0]!))),
            new("ban", "keeps a player out of your games, for a time or for good.",
                "/ban Bob, or /ban Bob 2h (30m, 2h and 7d are minutes, hours and days)", false, new Word[] { known, new TimeWord() },
                w => new(_host!.Ban((string)w[0]!, (TimeSpan?)w[1]))),
            new("bans", "lists who's banned, and until when.", "/bans, or /bans 2 for more of a long list", false, new Word[] { new PageWord() },
                w => new(BansPage((int?)w[0] ?? 1), StayOpen: true)),
            new("unban", "lets a banned player back in.", "/unban Bob", false, new Word[] { banned },
                w => new(_host!.Unban((string)w[0]!))),
            new("allow", "lets a player who's on another computer than before have their ship.",
                "/allow Bob K7M2-QXBD-9FGH, with the sign that Bob's own screen shows", false, new Word[] { asking, new SignWord(id => _host!.Signs(id)) },
                w => new(_host!.Allow((string)w[0]!, (string?)w[1]), StayOpen: w[1] is null)),
            new("set", "changes a setting of your game, or lists them.", "/set advertise on, or /set for all of them", false,
                new Word[] { new SettingWord(() => _host!.Settings), new ValueWord() },
                w => (HostSetting?)w[0] is not { } setting ? new(_host!.Settings is { Count: > 0 } known ? Listed(known) : new[] { NothingToSet }, StayOpen: true)
                    : (string?)w[1] is { } value ? new(setting.Set(value)) : new(new[] { Shown(setting) })),
            new("help", "lists the commands, or says how one is written.", "/help, or /help COMMAND for one of them", true, new Word[] { new CommandWord(this) },
                w => new(Help((string?)w[0]), StayOpen: true)),
        };
        _table = all.Where(c => c.Name != "allow" || host?.KeepsShips != false).ToList();
    }

    /// <summary>Whether a text is a command's line, not a message.</summary>
    public static bool Is(string? text) => text?.TrimStart().StartsWith(Mark) == true;

    /// <summary>Whether a word is a ban's time, <c>2h</c> say.</summary>
    public static bool IsTime(string word) => !word.Contains(' ') && new TimeWord().Take(word, last: true) is not null;

    private bool Allowed(Command c) => _host is not null || c.ForGuests;

    private IEnumerable<Command> Mine => _table.Where(Allowed);

    private Command? Find(string name) => _table.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // What's typed as an answer quotes it.
    private static string Quoted(string text) => text.Length <= 40 ? text : text[..39] + "…";

    /// <summary>Does a command's line (<see cref="Is"/>), and answers it.</summary>
    public CommandAnswer Run(string line)
    {
        line = line.Trim();
        string name = line[1..].Split(' ')[0];
        if (Find(name) is not { } command)
            return Say(NoCommand(name));
        if (!Allowed(command))
            return Say($"Only the host can use {Mark}{command.Name}.");
        var values = new List<object?>();
        string rest = line[(1 + name.Length)..].TrimStart();
        for (int i = 0; i < command.Words.Count; ++i)
        {
            var word = command.Words[i].After(values);
            if (rest.Length == 0)
            {
                if (!word.Optional)
                    return Say($"It's written {command.Usage}. For example: {command.Example}.");
                values.Add(null);
                continue;
            }
            bool last = i == command.Words.Count - 1;
            if (word.Take(rest, last) is not { } taken)
                return Say(word.Problem(rest, last));
            values.Add(taken.Value);
            rest = rest[taken.Length..].TrimStart();
        }
        return rest.Length > 0 ? Say($"That's too much: it's written {command.Usage}.") : command.Run(values);
    }

    private static CommandAnswer Say(string line) => new(new[] { line });

    private IReadOnlyList<string> Help(string? name)
    {
        if (name is null)
            return Mine.Select(c => $"{c.Usage}: {c.About}").ToList();
        var command = Find(name)!;
        var said = new List<string> { $"{command.Usage}: {command.About}", $"For example: {command.Example}." };
        if (command.Words is [SettingWord, ..])
            said.AddRange(Listed(_host!.Settings));
        return said;
    }

    // (What isn't a word isn't said again: it may be /password=WORD, and what's answered is in the log.)
    private static string NoCommand(string name) =>
        $"There's no {(name.All(char.IsLetter) ? $"command {Mark}{Quoted(name)}" : "such command")}. {Mark}help lists them.";

    private const string NothingToSet = "There's nothing to set: friends can't join this game.";

    // A setting, what it is now and how it's written.
    private static string Shown(HostSetting s) => $"{s.Name} {s.Values}: {s.About}. Now: {s.Now()}.";

    // All of them as they are, in few enough lines for the chat (PlayerChat.MostShownOpen): those of one value together,
    // then each that has parts. What one is, its choice says as it's typed, and /set and its name.
    private static IReadOnlyList<string> Listed(IReadOnlyList<HostSetting> all) => all.Count == 0 ? Array.Empty<string>()
        : new[] { string.Join(", ", all.Where(s => !s.HasParts).Select(s => $"{s.Name} {s.Now()}")) + "." }
            .Concat(all.Where(s => s.HasParts).Select(s => $"{s.Name}: {s.Now()}."))
            .Append($"{Mark}set and a setting's name says what it is, and with a value after it changes it.").ToList();

    private IReadOnlyList<string> BansPage(int page)
    {
        var all = _host!.BanLines;
        if (all.Count == 0)
            return new[] { _host.BansProblem ?? "No one is banned." };
        int pages = (all.Count + BansAPage - 1) / BansAPage;
        page = Math.Min(page, pages);
        return all.Skip((page - 1) * BansAPage).Take(BansAPage)
            .Prepend(pages == 1 ? "Banned:" : $"Banned ({page} of {pages}; {Mark}bans {(page < pages ? page + 1 : 1)} for the {(page < pages ? "next" : "first")}):").ToList();
    }

    /// <summary>A line as it stands, its cursor at its end: what completes it, and what's wrong with it.</summary>
    public CommandLook Look(string line)
    {
        if (!Is(line))
            return CommandLook.Nothing;
        int at = line.IndexOf(Mark) + 1;
        int end = line.IndexOf(' ', at);
        string name = end < 0 ? line[at..] : line[at..end];
        if (end < 0)
        {
            var fit = Mine.Where(c => c.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToList();
            return new(fit.Select(c => new CommandChoice(c.Name, at, $"{c.Labels(0)}{(c.Words.Count > 0 ? ": " : "")}{c.About}")).ToList(),
                Find(name) is { } whole && Allowed(whole) ? Spaced(whole.Labels(0)) : "", fit.Count == 0 ? at : null);
        }
        if (Find(name) is not { } command || !Allowed(command))
            return CommandLook.Nothing with { Wrong = at };
        var choices = new List<CommandChoice>();
        var values = new List<object?>();
        at = end;
        for (int i = 0; i < command.Words.Count; ++i)
        {
            while (at < line.Length && line[at] == ' ')
                ++at;
            var word = command.Words[i].After(values);
            string rest = line[at..];
            int from = at;
            choices.AddRange(word.Offers(rest).Select(o => new CommandChoice(o.Text, from, o.About)));
            if (rest.Length == 0)
                return new(choices, command.Labels(i, word));
            bool last = i == command.Words.Count - 1;
            var taken = word.Take(last ? rest.TrimEnd() : rest, last);
            // Whole, with a space after it: on to the next word. (A name may go on past the space: both are offered.)
            if (taken is { } t && t.Length < rest.Length)   // (after the last word, only spaces are right)
            {
                at += t.Length;
                values.Add(t.Value);
                continue;
            }
            bool could = taken is not null || word.Could(rest);
            return new(choices, taken is not null && choices.All(c => c.From != from || c.Text.Length == rest.Length) ? Spaced(command.Labels(i + 1, i + 1 < command.Words.Count ? command.Words[i + 1].After(values.Append(taken.Value.Value).ToList()) : null)) : "",
                could || choices.Count > 0 ? null : from);
        }
        while (at < line.Length && line[at] == ' ')
            ++at;
        return new(choices, "", at < line.Length && choices.Count == 0 ? at : null);
    }

    private static string Spaced(string labels) => labels.Length > 0 ? " " + labels : "";

    // ------------------------------------------------------------ the table

    private sealed record Command(string Name, string About, string Example, bool ForGuests, IReadOnlyList<Word> Words, Func<IReadOnlyList<object?>, CommandAnswer> Run)
    {
        public string Usage => $"{Mark}{Name}{Spaced(Labels(0))}";

        /// <summary>The words from one on, as they're to be typed.</summary>
        /// <param name="first">The first of them as it is after those before it.</param>
        public string Labels(int from, Word? first = null) =>
            string.Join(" ", Words.Skip(from).Select((w, i) => i == 0 && first is not null ? first : w).Select(w => w.Optional ? $"[{w.Label}]" : w.Label));
    }

    // A word of a command: what it may be.
    private abstract record Word(string Label, bool Optional = false)
    {
        /// <summary>The word as it is after what the ones before it were taken for.</summary>
        public virtual Word After(IReadOnlyList<object?> before) => this;

        /// <summary>The choices that start with what's typed of it.</summary>
        public abstract IEnumerable<(string Text, string? About)> Offers(string typed);

        /// <summary>Whether what's typed could be the start of one that isn't among the choices.</summary>
        public virtual bool Could(string typed) => false;

        /// <summary>The word at the start of what's typed, up to a space or the end (all of it, if it's the <paramref name="last"/>); null if it isn't one.</summary>
        public abstract (object Value, int Length)? Take(string rest, bool last);

        /// <summary>What to say of what isn't one.</summary>
        public abstract string Problem(string rest, bool last);

        protected static string First(string rest) => rest.Split(' ')[0];
    }

    // A player's name, which may have spaces: the longest whole one that's there, else as much of a name's start as only
    // one has. A whole name that was someone's, but is none of these players' now, is never taken for the start of another's.
    private sealed record NameWord(string Label, Func<IReadOnlyList<NamedPlayer>> Known, Func<string, bool, IReadOnlyList<string>?> Called, string Unknown) : Word(Label)
    {
        private IEnumerable<NamedPlayer> Fit(string typed) => Known().Where(p => p.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase));

        public override IEnumerable<(string, string?)> Offers(string typed) => Fit(typed).Select(p => (p.Name, p.About));

        // The ends the name could have: all that's there, and, if words may follow it, each space before.
        private static IEnumerable<int> Cuts(string rest, bool last)
        {
            for (int cut = rest.Length; cut > 0; cut = last ? 0 : rest.LastIndexOf(' ', cut - 1))
                yield return cut;
        }

        private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

        // Those who have been called this. ("Bob 2h" may be Bob, and a time: not one who only has that for a name.)
        private IReadOnlyList<string>? Were(string name, bool last) => Called(name, last || !IsTime(name[(name.LastIndexOf(' ') + 1)..]));

        public override (object, int)? Take(string rest, bool last)
        {
            var known = Known();
            foreach (int cut in Cuts(rest, last))
            {
                if (known.FirstOrDefault(p => Same(p.Name, rest[..cut])) is { } whole)
                    return (whole.Id, cut);
                if (Were(rest[..cut], last) is not null)
                    return null;
            }
            foreach (int cut in Cuts(rest, last))
                if (Called(rest[..cut], true) is not null)
                    return null;
                else if (Fit(rest[..cut]).ToList() is { Count: > 0 } fit)
                    return fit.Count == 1 ? (fit[0].Id, cut) : null;
            return null;
        }

        public override string Problem(string rest, bool last)
        {
            var cuts = Cuts(rest, last).ToList();
            foreach (var (cut, now) in cuts.Select(c => (c, Were(rest[..c], last))).Concat(cuts.Select(c => (c, Called(rest[..c], true)))))
                if (now is not null)
                {
                    var others = now.Where(n => !Same(n, rest[..cut])).ToList();
                    return others.Count == 0 ? Say(rest[..cut])
                        : others.Count < now.Count ? $"{Say(rest[..cut])} It has been the name of {Listed(others)} too."
                        : $"\"{Quoted(rest[..cut])}\" has been the name of {Listed(others)}. Write which.";
                }
            foreach (int cut in Cuts(rest, last))
                if (Fit(rest[..cut]).ToList() is { Count: > 1 } fit)
                    return $"More than one fits \"{Quoted(rest[..cut])}\": {Listed(fit.Select(p => p.Name).ToList())}";
            return Say(rest);
        }

        private string Say(string name) => string.Format(CultureInfo.InvariantCulture, Unknown, Quoted(name));

        private static string Listed(IReadOnlyList<string> names) => string.Join(", ", names.Take(4).Select(Quoted)) + (names.Count > 4 ? "…" : "");
    }

    // How long a ban is: minutes, hours or days.
    private sealed record TimeWord() : Word("TIME", Optional: true)
    {
        private static readonly string[] Usual = { "30m", "2h", "1d", "7d" };

        public override IEnumerable<(string, string?)> Offers(string typed) =>
            (Number(typed) is not null ? Usual.Concat(new[] { typed + "m", typed + "h", typed + "d" }).Distinct() : Usual)
            .Where(t => t.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Select(t => (t, (string?)null));

        private static int? Number(string text) =>
            text.Length <= 4 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : null;

        public override (object, int)? Take(string rest, bool last)
        {
            string word = First(rest);
            if (word.Length < 2 || Number(word[..^1]) is not { } n)
                return null;
            TimeSpan? time = char.ToLowerInvariant(word[^1]) switch
            {
                'm' => TimeSpan.FromMinutes(n),
                'h' => TimeSpan.FromHours(n),
                'd' => TimeSpan.FromDays(n),
                _ => null,
            };
            return time is { } t ? (t, word.Length) : null;
        }

        public override string Problem(string rest, bool last) => $"\"{Quoted(rest)}\" isn't a time: 30m, 2h or 7d. Without one a ban is for good.";
    }

    // The sign of a player's key: of those who ask for the ship of the player named before it.
    private sealed record SignWord(Func<string, IReadOnlyList<string>> Known, string? Ship = null) : Word("SIGN", Optional: true)
    {
        public override Word After(IReadOnlyList<object?> before) => this with { Ship = (string?)before[^1] };

        public override IEnumerable<(string, string?)> Offers(string typed) =>
            (Ship is null ? Array.Empty<string>() : Known(Ship)).Where(s => s.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Select(s => (s, (string?)null));

        public override bool Could(string typed) => typed.All(c => c == '-' || Net.JoinCode.Letters.Contains(char.ToUpperInvariant(c)));

        public override (object, int)? Take(string rest, bool last) =>
            Net.PlayerKey.ReadSign(First(rest)) is { } sign ? (sign, First(rest).Length) : null;

        public override string Problem(string rest, bool last) => $"\"{Quoted(rest)}\" isn't a sign: twelve letters and numbers, as the player's own screen shows them.";
    }

    // A setting of the game.
    private sealed record SettingWord(Func<IReadOnlyList<HostSetting>> Known) : Word("SETTING", Optional: true)
    {
        public override IEnumerable<(string, string?)> Offers(string typed) =>
            Known().Where(s => s.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).Select(s => (s.Name, (string?)$"{s.Now()}: {s.About}"));

        public override (object, int)? Take(string rest, bool last) =>
            Known().FirstOrDefault(s => s.Name.Equals(First(rest), StringComparison.OrdinalIgnoreCase)) is { } setting ? (setting, setting.Name.Length) : null;

        // (What was typed isn't said again: it may have a password in it, password=WORD say, and what's answered is in the log.)
        public override string Problem(string rest, bool last) => Known() is { Count: > 0 } known ? $"There's no such setting: it's one of {string.Join(", ", known.Select(s => s.Name))}." : NothingToSet;
    }

    // What the setting before it is to be: all that's left of the line (a password may have spaces).
    private sealed record ValueWord(HostSetting? Of = null) : Word(Of?.Values ?? "VALUE", Optional: true)
    {
        public override Word After(IReadOnlyList<object?> before) => new ValueWord((HostSetting?)before[^1]);

        public override IEnumerable<(string, string?)> Offers(string typed) =>
            (Of?.Offers ?? Array.Empty<(string, string?)>()).Where(o => o.Item1.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                && o.Item1.IndexOf(' ', typed.Length) < 0);   // (a part's number once the part is typed)

        public override bool Could(string typed) => Of?.Could?.Invoke(typed) == true;

        public override (object, int)? Take(string rest, bool last) => Of is not null && Of.Problem(rest) is null ? (rest, rest.Length) : null;

        public override string Problem(string rest, bool last) => Of!.Problem(rest)!;
    }

    // A part of a long list.
    private sealed record PageWord() : Word("PAGE", Optional: true)
    {
        public override IEnumerable<(string, string?)> Offers(string typed) => Array.Empty<(string, string?)>();

        public override (object, int)? Take(string rest, bool last) =>
            int.TryParse(First(rest), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0 ? (n, First(rest).Length) : null;

        public override string Problem(string rest, bool last) => $"\"{Quoted(rest)}\" isn't a page's number.";
    }

    // A command's name, for /help, with its mark or without.
    private sealed record CommandWord(ChatCommands Of) : Word("COMMAND", Optional: true)
    {
        public override IEnumerable<(string, string?)> Offers(string typed) =>
            Of.Mine.Where(c => c.Name.StartsWith(typed.TrimStart(Mark), StringComparison.OrdinalIgnoreCase)).Select(c => (c.Name, (string?)null));

        public override (object, int)? Take(string rest, bool last) =>
            First(rest) is var word && Of.Mine.Any(c => c.Name.Equals(word.TrimStart(Mark), StringComparison.OrdinalIgnoreCase)) ? (word.TrimStart(Mark), word.Length) : null;

        public override string Problem(string rest, bool last) =>
            Of.Find(First(rest).TrimStart(Mark)) is { } other ? $"Only the host can use {Mark}{other.Name}."
            : NoCommand(First(rest).TrimStart(Mark));
    }
}
