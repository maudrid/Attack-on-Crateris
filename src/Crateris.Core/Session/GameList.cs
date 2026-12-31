// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Net;
using Crateris.Core.World;

namespace Crateris.Core.Session;

/// <summary>The lines of the list of open games, in order; Refresh and Cancel are beside each other.</summary>
public enum ListLine { Code, Name, Game, Refresh, Cancel }

/// <summary>
/// The open games of a lobby service as Join a game shows them
/// (docs/plans/online-lobby.md, "Joining: Join a game"), before the join
/// screen's own lines (<see cref="JoinScreen"/>, which has the keys): those
/// that can be joined first, six to a page, with the light on one of them or
/// on a line round them. It's asked for as it opens, every 15 seconds, and
/// at once by Refresh, but no more after two minutes without a key: a
/// screen left open doesn't use up the service's day.
/// </summary>
public sealed class GameList(LobbyAddress service, Func<LobbyAddress, Task<IReadOnlyList<OpenGame>>> ask)
{
    /// <summary>The games to a page.</summary>
    public const int PerPage = 6;

    /// <summary>How often the list is asked for, and how long without a key till it isn't any more, in seconds.</summary>
    public const double Every = 15, Idle = 120;

    /// <summary>The round trip from which battles are said to lag, in ms.</summary>
    public const int Laggy = 150;

    /// <summary>The screen's words.</summary>
    public const string Title = "Join a game", CodeLabel = "Enter a code or an address", NameLabel = "Your name", RefreshLabel = "Refresh", CancelLabel = "Cancel",
        PasswordMark = "* needs a password", Looking = "Looking for open games...", None = "No open games right now.", Elsewhere = "A code or an address may still work.";

    /// <summary>The columns' names.</summary>
    public static readonly IReadOnlyList<string> Columns = new[] { "Host", "Game", "Players", "Ping", "From" };

    private Task<IReadOnlyList<OpenGame>>? _asked;
    private double _askedAt = double.NegativeInfinity;
    private double? _keyAt;   // when the last key came; null: just now, not timed yet
    private int _lit;         // the game lit, or the last that was
    private bool _answered;

    /// <summary>The service whose list it is.</summary>
    public LobbyAddress Service { get; } = service;

    /// <summary>The games, those that can be joined first, each kind as the service has them: the nearest first.</summary>
    public IReadOnlyList<OpenGame> Games { get; private set; } = Array.Empty<OpenGame>();

    /// <summary>Why the list couldn't be had the last time, or null.</summary>
    public string? Problem { get; private set; }

    /// <summary>The line with the light: the first as it opens.</summary>
    public ListLine Focus { get; private set; } = ListLine.Code;

    /// <summary>The game with the light, or null.</summary>
    public OpenGame? Lit => Focus == ListLine.Game ? Games[_lit] : null;

    /// <summary>The page of games shown, from 0, and how many there are.</summary>
    public int Page => _lit / PerPage;
    public int Pages => Math.Max(1, (Games.Count + PerPage - 1) / PerPage);

    /// <summary>The games of the page shown.</summary>
    public IReadOnlyList<OpenGame> Shown => Games.Skip(Page * PerPage).Take(PerPage).ToList();

    /// <summary>What may be behind a failure (<see cref="NetworkUse.HintAt"/>), said in the games' place.</summary>
    public Func<LobbyException, string?>? Hint { get; init; }

    private string? _hint;   // the problem with it

    /// <summary>What stands in the games' place while there are none.</summary>
    public string? Instead => Games.Count > 0 ? null : _hint ?? Problem ?? (_answered ? None : Looking);

    /// <summary>The line under the games: about the one with the light, or that the list couldn't be had again.</summary>
    public string Under => Games.Count == 0 ? "" : Lit is { } game ? About(game) : Problem ?? "";

    /// <summary>What's said of a game: who hosts it and how far away, or why it can't be joined.</summary>
    public static string About(OpenGame game) => WhyNot(game) ?? game.Ping switch
    {
        null => $"{game.Game.Name}, no telling how far away.",
        >= Laggy and var ms => $"{game.Game.Name}, about {ms} ms away: battles will lag.",
        var ms => $"{game.Game.Name}, about {ms} ms away.",
    };

    /// <summary>Why a game can't be joined, or null.</summary>
    public static string? WhyNot(OpenGame game) =>
        game.Game.Protocol != Protocol.Version ? $"{game.Game.Name} plays another version of the game."
        : game.Full ? $"{game.Game.Name}'s game is full."
        : null;

    /// <summary>A game's columns, as <see cref="Columns"/> has them.</summary>
    public static IReadOnlyList<string> Cells(OpenGame game) => new[]
    {
        game.Game.Name, game.Game.Mode == GameMode.Melee ? "Super Melee" : $"Story, {game.Game.Year}", $"{game.Game.Players} of {game.Game.Seats}",
        game.Ping is { } ms ? $"~{ms}" : "?", Continent(game.Continent),
    };

    private static string Continent(string? letters) => letters switch
    {
        "EU" => "Europe",
        "NA" => "N. America",
        "SA" => "S. America",
        "AS" => "Asia",
        "AF" => "Africa",
        "OC" => "Oceania",
        "AN" => "Antarctica",
        _ => "?",
    };

    /// <summary>Asks for the list now (Refresh, or back from a join).</summary>
    public void Refresh() => _askedAt = double.NegativeInfinity;

    /// <summary>
    /// Each frame: the list taken as it comes, and asked for again when it's
    /// time to and <paramref name="shown"/>. Whether anything changed.
    /// </summary>
    /// <param name="now">The time in seconds.</param>
    public bool Tick(double now, bool shown = true)
    {
        bool changed = false;
        if (_asked is { IsCompleted: true } done)
        {
            _asked = null;
            if (done.IsCompletedSuccessfully)
                Take(done.Result);
            else
            {
                var why = done.Exception?.GetBaseException() as LobbyException;
                string said = why is null or { Trouble: LobbyTrouble.NoAnswer } ? "Couldn't get the list." : why.Message;
                (Problem, _hint) = ($"{said} {Elsewhere}", why is null || Hint?.Invoke(why) is not { } hint ? null : $"{said} {hint}");
            }
            _answered = changed = true;
        }
        _keyAt ??= now;
        if (shown && _asked is null && now - _askedAt >= Every && now - _keyAt < Idle)
        {
            _askedAt = now;
            _asked = ask(Service);
        }
        return changed;
    }

    private void Take(IReadOnlyList<OpenGame> games)
    {
        string? lit = Lit?.Id;
        Games = games.OrderBy(g => g.Joinable ? 0 : 1).ToList();
        (Problem, _hint) = (null, null);
        int at = lit is null ? -1 : Games.ToList().FindIndex(g => g.Id == lit);
        if (at >= 0)
            _lit = at;
        else
        {
            _lit = Math.Clamp(_lit, 0, Math.Max(0, Games.Count - 1));
            if (Focus == ListLine.Game)
                Focus = ListLine.Refresh;   // (its game has gone: not on to another, which an Enter just coming would then join)
        }
    }

    /// <summary>A key has come: the list goes on being asked for.</summary>
    public void Heard() => _keyAt = null;

    /// <summary>Moves the light for a key: whether it did.</summary>
    public bool Move(TextKey key)
    {
        switch (key)
        {
            case TextKey.Down:
                if (Focus == ListLine.Name && Games.Count > 0)
                    (Focus, _lit) = (ListLine.Game, Page * PerPage);
                else if (Focus == ListLine.Game && _lit < Games.Count - 1)
                    ++_lit;
                else
                    Focus = Focus switch { ListLine.Code => ListLine.Name, ListLine.Refresh => ListLine.Cancel, ListLine.Cancel => ListLine.Code, _ => ListLine.Refresh };
                return true;
            case TextKey.Up:
                if (Focus == ListLine.Refresh && Games.Count > 0)
                    (Focus, _lit) = (ListLine.Game, Math.Min(Games.Count, (Page + 1) * PerPage) - 1);
                else if (Focus == ListLine.Game && _lit > 0)
                    --_lit;
                else
                    Focus = Focus switch { ListLine.Code => ListLine.Cancel, ListLine.Cancel => ListLine.Refresh, ListLine.Name => ListLine.Code, _ => ListLine.Name };
                return true;
            case TextKey.Left or TextKey.Right when Focus is ListLine.Refresh or ListLine.Cancel:
                Focus = Focus == ListLine.Refresh ? ListLine.Cancel : ListLine.Refresh;
                return true;
            case TextKey.PageUp or TextKey.PageDown when Games.Count > 0:
                int page = Math.Clamp(Page + (key == TextKey.PageDown ? 1 : -1), 0, Pages - 1);
                (Focus, _lit) = (ListLine.Game, Focus == ListLine.Game && page == Page ? key == TextKey.PageDown ? Games.Count - 1 : 0 : page * PerPage);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The light on Cancel (Esc).</summary>
    internal void ToCancel() => Focus = ListLine.Cancel;

    /// <summary>The list as words, for the status lines and the log.</summary>
    public string Describe(string name)
    {
        string Mark(ListLine line, string text) => Focus == line ? $"> {text} <" : text;
        var said = new List<string> { Title, Mark(ListLine.Code, CodeLabel), Mark(ListLine.Name, $"{NameLabel}: {name}") };
        if (Instead is { } instead)
            said.Add(instead);
        said.AddRange(Shown.Select(g =>
        {
            string line = $"{string.Join(" ", Cells(g))}{(g.Game.Password ? " *" : "")}";
            return ReferenceEquals(g, Lit) ? $"> {line} <" : line;
        }));
        if (Under.Length > 0)
            said.Add(Under);
        return string.Join("  ", said.Append(Mark(ListLine.Refresh, RefreshLabel)).Append(Mark(ListLine.Cancel, CancelLabel)));
    }
}
