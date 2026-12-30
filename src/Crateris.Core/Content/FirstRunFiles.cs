// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

namespace Crateris.Core.Content;

/// <summary>What the first-run screen says of a file.</summary>
public enum PackageState
{
    /// <summary>Neither where the game keeps it nor in the folder the player chose.</summary>
    NotFound,

    /// <summary>Where the game keeps it, or in the folder the player chose.</summary>
    Found,

    /// <summary>Downloaded in this run.</summary>
    Downloaded,

    /// <summary>Being downloaded.</summary>
    Downloading,

    /// <summary>Being copied from the player's folder.</summary>
    Copying,

    /// <summary>Its download failed.</summary>
    DownloadFailed,

    /// <summary>The player's own can't be used: not the official file, or it can't be read.</summary>
    Unusable,
}

/// <summary>
/// The first-run screen's files (docs/design.md, "First-run content
/// download"): the content, which the game needs, and the optional add-ons
/// the player ticks. "Use files I already have" gives a folder to look in:
/// what's wanted and found there is copied, and Download gets the rest.
/// Play waits for the content. The screen only draws this.
/// </summary>
public sealed class FirstRunFiles
{
    private readonly string _userFolder;
    private readonly string _destination;
    private readonly HashSet<OfficialPackage> _ticked = new();
    private readonly HashSet<OfficialPackage> _downloaded = new();
    private readonly HashSet<OfficialPackage> _failed = new();
    private readonly HashSet<OfficialPackage> _unusable = new();
    private readonly Dictionary<OfficialPackage, string> _own = new();   // found in the player's folder
    private bool _contentHere;
    private DownloadStep? _now;

    /// <summary>The files of a game whose user folder is <paramref name="userFolder"/>, its content kept at <paramref name="destination"/>.</summary>
    public FirstRunFiles(string userFolder, string destination, OfficialPackage? content = null, IReadOnlyList<OfficialPackage>? addons = null)
    {
        _userFolder = userFolder;
        _destination = destination;
        Content = content ?? OfficialPackages.Content;
        Addons = addons ?? OfficialPackages.Addons;
    }

    public OfficialPackage Content { get; }

    public IReadOnlyList<OfficialPackage> Addons { get; }

    /// <summary>The content, then the add-ons.</summary>
    public IEnumerable<OfficialPackage> All => Addons.Prepend(Content);

    /// <summary>A download or copy is under way.</summary>
    public bool Busy { get; private set; }

    /// <summary>How far the file being fetched has got, 0 to 100.</summary>
    public int Percent { get; private set; }

    /// <summary>
    /// Whether a file is where the game keeps it. The content's counts only
    /// once put there from here: this screen is up because the one that was
    /// there, if any, couldn't be used.
    /// </summary>
    public bool IsHere(OfficialPackage package) =>
        package == Content ? _contentHere : _userFolder != "" && OfficialPackages.IsInstalled(_userFolder, package);

    /// <summary>Whether the game will have a file: the content always, an add-on that's ticked or here.</summary>
    public bool IsTicked(OfficialPackage package) => package == Content || _ticked.Contains(package) || IsHere(package);

    /// <summary>Whether the player can tick or untick a file now: an add-on not here yet.</summary>
    public bool CanTick(OfficialPackage package) => package != Content && !Busy && _userFolder != "" && !IsHere(package);

    public void Tick(OfficialPackage package, bool ticked)
    {
        if (!CanTick(package))
            return;
        if (ticked)
            _ticked.Add(package);
        else
            _ticked.Remove(package);
    }

    public PackageState StateOf(OfficialPackage package) =>
        Busy && _now?.Package == package ? _now.CopyFrom is null ? PackageState.Downloading : PackageState.Copying
        : IsHere(package) ? _downloaded.Contains(package) ? PackageState.Downloaded : PackageState.Found
        : _failed.Contains(package) ? PackageState.DownloadFailed
        : _own.ContainsKey(package) ? PackageState.Found
        : _unusable.Contains(package) ? PackageState.Unusable
        : PackageState.NotFound;

    private IEnumerable<OfficialPackage> Wanted => All.Where(p => IsTicked(p) && !IsHere(p));

    /// <summary>What Download would fetch, in bytes: the files wanted and not found.</summary>
    public long DownloadSize => Wanted.Where(p => !_own.ContainsKey(p)).Sum(p => p.Size);

    /// <summary>Whether a file that's wanted was found in the player's folder and isn't copied yet (one ticked since).</summary>
    public bool HasCopies => Wanted.Any(_own.ContainsKey);

    /// <summary>The content is here and nothing is under way: the game can start, with the add-ons or without.</summary>
    public bool CanPlay => _contentHere && !Busy;

    /// <summary>Looks for every file in a folder of the player's; whether the content is there, or here already.</summary>
    public bool LookIn(string folder)
    {
        _own.Clear();
        _unusable.Clear();
        _failed.Clear();
        foreach (var package in All)
        {
            if (OfficialPackages.FindIn(folder, package) is { } file)
                _own[package] = file;
        }
        return _contentHere || _own.ContainsKey(Content);
    }

    /// <summary>The content put in place couldn't be opened after all: it's to be got again.</summary>
    public void ContentRefused()
    {
        _contentHere = false;
        _downloaded.Remove(Content);
        _own.Remove(Content);   // a copy of the same file would be no better
    }

    /// <summary>
    /// Gets the files wanted: copies those found in the player's folder, and
    /// with <paramref name="download"/> downloads the others.
    /// <paramref name="changed"/> is told of each step and its progress, on
    /// the caller's synchronization context. Returns what the player should
    /// know: null if all went well.
    /// </summary>
    public async Task<string?> Get(HttpClient http, bool download, Action changed, CancellationToken cancel)
    {
        var steps = Wanted.Where(p => download || _own.ContainsKey(p))
            .Select(p => new DownloadStep(p, p == Content ? _destination : OfficialPackages.StoredPath(_userFolder, p),
                Required: p == Content, CopyFrom: _own.GetValueOrDefault(p))).ToList();
        _failed.Clear();
        var problems = new List<(OfficialPackage Package, string Why)>();
        Busy = true;
        bool ran = false;
        try
        {
            var result = await PackageDownloads.Run(http, steps, step =>
            {
                _now = step;
                Percent = 0;
                changed();
            }, new Progress<InstallProgress>(p =>
            {
                int percent = p.Total is long total && total > 0 ? (int)(100 * p.Done / total) : 0;
                if (_now is null || percent == Percent)
                    return;
                Percent = percent;
                changed();
            }), cancel, ended: (step, why) =>
            {
                _now = null;
                if (why is null)
                {
                    if (step.Package == Content)
                        _contentHere = true;
                    if (step.CopyFrom is null)
                        _downloaded.Add(step.Package);
                }
                else
                {
                    problems.Add((step.Package, why));
                    if (step.CopyFrom is null)
                        _failed.Add(step.Package);
                    else if (_own.Remove(step.Package))
                        _unusable.Add(step.Package);   // so it's to be downloaded
                }
                changed();
            });
            ran = result.Outcome != DownloadOutcome.Cancelled;
            if (!ran)
                return "Cancelled.";
            // One the about screen got meanwhile (both fetching it at once) isn't missing.
            problems.RemoveAll(p => IsHere(p.Package));
            return problems.Count > 0 ? string.Join("\n", problems.Select(p => p.Why)) : null;
        }
        finally
        {
            Busy = false;
            _now = null;
            if (!ran)
                _own.Clear();   // what wasn't copied is to be chosen again, or downloaded
        }
    }
}
