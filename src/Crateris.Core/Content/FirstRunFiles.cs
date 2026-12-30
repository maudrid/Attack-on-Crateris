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

    /// <summary>The player's own can't be used: not the official file, or it couldn't be read or copied.</summary>
    Unusable,
}

/// <summary>
/// The first-run screen's files (docs/design.md, "First-run content
/// download"): the content, which the game needs, and the optional add-ons
/// the player ticks. "Use files I already have" gives a folder to look in:
/// what's found there and isn't here already is ticked, and Download is
/// left with the rest. The ticks are only choices: what was found is copied
/// as the player chooses Play, which waits for the content, and an add-on
/// that's here but not ticked is kept and not used (<see cref="Use"/>). The
/// screen only draws this.
/// </summary>
public sealed class FirstRunFiles
{
    private readonly string _userFolder;
    private readonly string _destination;
    private readonly HashSet<OfficialPackage> _ticked = new();
    private readonly HashSet<OfficialPackage> _tickedByFolder = new();   // of those, the ones the folder ticked, not the player
    private readonly HashSet<OfficialPackage> _downloaded = new();
    private readonly Dictionary<OfficialPackage, (PackageState State, string Why)> _trouble = new();   // why it couldn't be got
    private readonly Dictionary<OfficialPackage, string> _own = new();   // found in the player's folder
    private bool _contentHere;
    private string _note = "";   // how the last run ended, if not as it should
    private DownloadStep? _now;

    /// <summary>
    /// The files of a game whose user folder is <paramref name="userFolder"/>,
    /// its content kept at <paramref name="destination"/>. The add-ons here
    /// already are ticked, but those <paramref name="turnedOff"/> (in Setup).
    /// </summary>
    public FirstRunFiles(string userFolder, string destination, OfficialPackage? content = null, IReadOnlyList<OfficialPackage>? addons = null,
        Func<OfficialPackage, bool>? turnedOff = null)
    {
        _userFolder = userFolder;
        _destination = destination;
        Content = content ?? OfficialPackages.Content;
        Addons = addons ?? OfficialPackages.Addons;
        _ticked.UnionWith(Addons.Where(p => IsHere(p) && turnedOff?.Invoke(p) != true));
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

    /// <summary>Whether the game is to have a file: the content always, an add-on that's ticked.</summary>
    public bool IsTicked(OfficialPackage package) => package == Content || _ticked.Contains(package);

    /// <summary>Whether the player can tick or untick a file now: an add-on, here or not.</summary>
    public bool CanTick(OfficialPackage package) => package != Content && !Busy && _userFolder != "";

    /// <summary>
    /// Whether the game is to use an add-on that's here, as it's ticked or
    /// not; null for one that isn't here, on which the ticks say nothing (it
    /// may be got later, from the about screen).
    /// </summary>
    public bool? Use(OfficialPackage addon) => IsHere(addon) ? IsTicked(addon) : null;

    /// <summary>The about screen has got an add-on, for the player to have: ticked, a run under way or not.</summary>
    public void GotElsewhere(OfficialPackage addon)
    {
        _ticked.Add(addon);
        _tickedByFolder.Remove(addon);
    }

    public void Tick(OfficialPackage package, bool ticked)
    {
        if (!CanTick(package))
            return;
        _note = "";
        _tickedByFolder.Remove(package);
        if (ticked)
            _ticked.Add(package);
        else
            _ticked.Remove(package);
    }

    public PackageState StateOf(OfficialPackage package) =>
        Busy && _now?.Package == package ? _now.CopyFrom is null ? PackageState.Downloading : PackageState.Copying
        : IsHere(package) ? _downloaded.Contains(package) ? PackageState.Downloaded : PackageState.Found
        : _own.ContainsKey(package) ? PackageState.Found
        : _trouble.TryGetValue(package, out var trouble) ? trouble.State
        : PackageState.NotFound;

    private IEnumerable<OfficialPackage> Wanted => All.Where(p => IsTicked(p) && !IsHere(p));

    /// <summary>What Download would fetch, in bytes: the files wanted and not found.</summary>
    public long DownloadSize => Wanted.Where(p => !_own.ContainsKey(p)).Sum(p => p.Size);

    /// <summary>Whether any file that's wanted was found in the player's folder and isn't copied yet.</summary>
    public bool HasCopies => Wanted.Any(_own.ContainsKey);

    /// <summary>
    /// The content is here, or found and to be copied first
    /// (<see cref="HasCopies"/>), and nothing is under way: the game can
    /// start, with the add-ons or without.
    /// </summary>
    public bool CanPlay => (_contentHere || _own.ContainsKey(Content)) && !Busy;

    /// <summary>
    /// What the player should know: how the last run ended if it was cut
    /// short, and why each file still wanted and not here couldn't be got.
    /// A reason goes with its file: once that's here, or unticked, it's no
    /// longer said.
    /// </summary>
    public string Message => string.Join("\n",
        Wanted.Where(_trouble.ContainsKey).Select(p => _trouble[p].Why).Prepend(_note).Where(m => m != ""));

    /// <summary>
    /// Looks for every file in a folder of the player's and ticks what's
    /// there and not here already (what only the folder before had is unticked again); whether the
    /// content is there, or here already. Not while a run is under way.
    /// </summary>
    public bool LookIn(string folder)
    {
        if (Busy)
            throw new InvalidOperationException("a run is under way");
        _own.Clear();
        _trouble.Clear();
        _note = "";
        foreach (var package in All)
        {
            if (OfficialPackages.FindIn(folder, package) is { } file)
                _own[package] = file;
        }
        _ticked.ExceptWith(_tickedByFolder.Where(p => !IsHere(p)));
        _tickedByFolder.Clear();
        // One that's here already keeps its tick, or its lack of one (turned off in Setup): the folder gives nothing new.
        foreach (var addon in Addons.Where(p => _own.ContainsKey(p) && !IsHere(p)))
        {
            if (_ticked.Add(addon))
                _tickedByFolder.Add(addon);
        }
        if (_contentHere || _own.ContainsKey(Content))
            return true;
        _trouble[Content] = (PackageState.NotFound, $"{Content.FileName} isn't in {folder}.");
        return false;
    }

    /// <summary>The content, there before or put in place here, couldn't be opened, and why: it's to be got again.</summary>
    public void ContentRefused(string why)
    {
        _contentHere = false;
        _note = "";
        _downloaded.Remove(Content);
        _own.Remove(Content);   // a copy of the same file would be no better
        _trouble[Content] = (PackageState.NotFound, why);
    }

    /// <summary>
    /// Gets the files wanted: with <paramref name="download"/> downloads those
    /// not found, without it copies those found in the player's folder.
    /// <paramref name="changed"/> is told of each step and its progress, on
    /// the caller's synchronization context. Whether everything went well;
    /// if not, <see cref="Message"/> says what didn't. One run at a time.
    /// </summary>
    public async Task<bool> Get(HttpClient http, bool download, Action changed, CancellationToken cancel)
    {
        if (Busy)
            throw new InvalidOperationException("a run is under way");
        // No add-on is downloaded once the content's download has failed; a content that can't be copied doesn't stop
        // the other copies.
        var steps = Wanted.Where(p => download != _own.ContainsKey(p))
            .Select(p => new DownloadStep(p, p == Content ? _destination : OfficialPackages.StoredPath(_userFolder, p),
                Required: p == Content && download, CopyFrom: _own.GetValueOrDefault(p))).ToList();
        var failed = new List<OfficialPackage>();   // in this run: a reason from before stays till its file comes, or fails anew
        _note = "";
        Busy = true;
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
                Ended(step, why);
                if (why is not null)
                    failed.Add(step.Package);
                changed();
            }, skip: step => IsHere(step.Package));   // the about screen got it meanwhile
            if (result.Outcome == DownloadOutcome.Cancelled)
                _note = "Cancelled.";
        }
        catch (Exception e)
        {
            // Run reports what it expects; anything else is unexpected, but still told.
            if (_now is { } step)
            {
                Ended(step, e.Message);
                failed.Add(step.Package);
            }
            else
                _note = e.Message;
        }
        finally
        {
            Busy = false;
            _now = null;
        }
        return _note == "" && failed.All(IsHere);
    }

    private void Ended(DownloadStep step, string? why)
    {
        if (why is null)
        {
            _trouble.Remove(step.Package);
            if (step.Package == Content)
                _contentHere = true;
            if (step.CopyFrom is null)
                _downloaded.Add(step.Package);
            return;
        }
        _trouble[step.Package] = step.CopyFrom is not { } own ? (PackageState.DownloadFailed, why)
            : (File.Exists(own) ? PackageState.Unusable : PackageState.NotFound,
                why.Replace(own, Path.GetFileName(own)));   // the player chose its folder
        _own.Remove(step.Package);   // so it's to be downloaded, or another folder chosen
    }
}
