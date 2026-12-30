// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Crateris.Core.Content;
using Godot;

namespace Crateris.Game;

/// <summary>Labels for the content notice (its text is <see cref="Crateris.Core.Content.ContentNotice"/>).</summary>
public static class NoticeLabels
{
    /// <summary>
    /// Light tick boxes for the dark notice (the default theme's are dark
    /// on dark): an outlined box, filled when ticked, dimmer when disabled.
    /// </summary>
    public static void LightBoxes(CheckBox box)
    {
        box.AddThemeIconOverride("unchecked", Box(false, 0.9f));
        box.AddThemeIconOverride("checked", Box(true, 0.9f));
        box.AddThemeIconOverride("unchecked_disabled", Box(false, 0.45f));
        box.AddThemeIconOverride("checked_disabled", Box(true, 0.45f));
    }

    private static ImageTexture Box(bool ticked, float light)
    {
        const int size = 18;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var edge = new Color(light, light, light);
        for (int y = 0; y < size; ++y)
        {
            for (int x = 0; x < size; ++x)
            {
                bool border = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                bool fill = ticked && x >= 5 && y >= 5 && x < size - 5 && y < size - 5;
                image.SetPixel(x, y, border || fill ? edge : new Color(0, 0, 0, 0));
            }
        }
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>An opaque background for a full-screen notice, so the game's views don't show through.</summary>
    public static void Opaque(PanelContainer panel) =>
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = new Color(0.07f, 0.07f, 0.08f) });

    public static Label Heading(string text) => new()
    {
        Text = text,
        HorizontalAlignment = HorizontalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
    };

    public static Label Paragraph(string text) => new()
    {
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(640, 0),
    };
}

/// <summary>
/// A full-screen notice with buttons, worked by keyboard as by mouse: the
/// arrows (or Tab) move between what can be chosen, Enter or Space chooses
/// it, and one button has the focus from the start (<see cref="Focus"/>).
/// </summary>
public abstract partial class NoticeScreen : PanelContainer
{
    private Control? _focus;   // what has the keyboard's focus, or gets it back once nothing covers the screen
    private bool _covered;

    public override void _Ready()
    {
        if (_focus is not null)
            Focus(_focus);
    }

    /// <summary>
    /// Whether another screen (the about screen) is over this one: its
    /// buttons then take no keys, so an Enter there can't press one unseen,
    /// and the one that had the focus gets it back after.
    /// </summary>
    public bool Covered
    {
        set
        {
            if (_covered == value)
                return;
            if (value)
                _focus = Focused;
            _covered = value;
            FocusBehaviorRecursive = value ? FocusBehaviorRecursiveEnum.Disabled : FocusBehaviorRecursiveEnum.Inherited;
            if (!value && _focus is not null)
                Focus(_focus);
        }
    }

    /// <summary>What has the keyboard's focus, or gets it back once the screen is uncovered.</summary>
    protected Control? Focused =>
        !_covered && IsInsideTree() && GetViewport().GuiGetFocusOwner() is { } owner && IsAncestorOf(owner) ? owner : _focus;

    /// <summary>Gives a button the keyboard's focus; before the screen is up, or covered, it's kept for later.</summary>
    protected void Focus(Control button)
    {
        _focus = button;
        if (!_covered && IsInsideTree())
            button.GrabFocus();
    }

    /// <summary>
    /// Left and Right stay in a row of buttons: at its ends (of those that
    /// can be chosen now) Godot would go on to the nearest in another row.
    /// </summary>
    protected static void KeepInRow(IEnumerable<Control> row)
    {
        var usable = row.Where(b => b.Visible && b.FocusMode != FocusModeEnum.None).ToList();
        foreach (var button in usable)
        {
            button.FocusNeighborLeft = button == usable[0] ? "." : "";
            button.FocusNeighborRight = button == usable[^1] ? "." : "";
        }
    }
}

/// <summary>
/// The first-run screen: the content notice, a Download button (no "I
/// agree": the license needs no acceptance), "Use files I already have" (a
/// folder of the player's own), both for the content and the ticked
/// add-ons, progress, and what went wrong if it did. When the package is in place
/// and checked, <see cref="Installed"/> gets its path.
/// </summary>
public partial class FirstRunScreen : NoticeScreen
{
    private readonly string _destination;
    private readonly string _userFolder;
    private readonly List<(OfficialPackage Package, CheckBox Box)> _addons = new();
    private readonly Button _continue = new() { Text = "Continue", Visible = false };
    private bool _contentDone;   // the content is in place: a try again fetches only the add-ons
    private (IReadOnlyList<OfficialPackage> Missing, string Folder)? _asked;   // what the status asks to download (AskFor)
    private readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(640, 0) };
    private readonly ProgressBar _bar = new() { CustomMinimumSize = new Vector2(640, 20), Visible = false };
    private readonly Button _download = new();   // its size: what it would fetch (Offer)
    private readonly Button _useFiles = new() { Text = "Use files I already have..." };
    private readonly Button _cancelButton = new() { Text = "Cancel", Visible = false };
    private readonly Button _quit = new() { Text = "Quit" };
    private readonly FileDialog _picker = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenDir,
        Access = FileDialog.AccessEnum.Filesystem,
        Title = $"Choose the folder with {ContentPackage.FileName}",
        UseNativeDialog = true,
    };
    private CancellationTokenSource? _cancel;

    /// <summary>The package is in place and checked; its path.</summary>
    public event Action<string>? Installed;

    public FirstRunScreen(string destination, string? problem, string userFolder = "")
    {
        NoticeLabels.Opaque(this);
        _destination = destination;
        _userFolder = userFolder;
        SetAnchorsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(680, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);
        var heading = NoticeLabels.Heading(ContentNotice.Title);
        heading.AddThemeFontSizeOverride("font_size", 26);
        box.AddChild(heading);
        box.AddChild(NoticeLabels.Paragraph(ContentNotice.Body));
        // The 3DO add-ons, unticked (docs/design.md): loaded as the game starts (stage 6c item 6).
        var addons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        addons.AddThemeConstantOverride("separation", 24);
        foreach (var package in OfficialPackages.Addons)
        {
            var tick = new CheckBox();
            NoticeLabels.LightBoxes(tick);
            tick.Toggled += _ =>
            {
                Offer(false);
                AskAgain();
            };
            _addons.Add((package, tick));
            addons.AddChild(tick);
        }
        box.AddChild(addons);
        box.AddChild(NoticeLabels.Paragraph(
            "The 3DO music plays in place of the original music where it has a track, and with the voiceovers the aliens speak their lines. " +
            "You can also get them later from the about screen (F1): one got there is used from the game's next start. " +
            "Setup's Sound page turns each on or off."));
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 16);
        buttons.AddChild(_download);
        buttons.AddChild(_useFiles);
        buttons.AddChild(_cancelButton);
        buttons.AddChild(_continue);
        buttons.AddChild(_quit);
        box.AddChild(buttons);
        box.AddChild(_bar);
        box.AddChild(_status);
        AddChild(_picker);

        _status.Text = problem ?? "";
        Offer(true);
        Focus(_download);
        _download.Pressed += Download;
        _useFiles.Pressed += () => _picker.PopupCentered(new Vector2I(800, 500));
        _picker.DirSelected += UseFolder;
        _cancelButton.Pressed += () => _cancel?.Cancel();
        _continue.Pressed += () => Installed?.Invoke(_destination);
        _quit.Pressed += () =>
        {
            _cancel?.Cancel();
            GetTree().Quit();
        };
    }

    public FirstRunScreen() : this("", null)
    {
    }

    // Whether a button can be chosen: the arrows pass one that can't.
    private static void Allow(BaseButton button, bool allowed)
    {
        button.Disabled = !allowed;
        button.FocusMode = allowed ? FocusModeEnum.All : FocusModeEnum.None;
    }

    private void Download()
    {
        // The content once (a try again after an add-on failed doesn't fetch it again), then the ticked add-ons.
        var steps = new List<DownloadStep>();
        if (!_contentDone)
            steps.Add(new DownloadStep(OfficialPackages.Content, _destination, Required: true));
        steps.AddRange(TickedAddons());
        Fetch(steps, "Downloading from the Ur-Quan Masters project...");
    }

    // The two ways to get what's still wanted, the content and the ticked add-ons, with the download's size: neither
    // once there's nothing left to get. ticks: the add-ons' boxes too, those not here yet to be ticked.
    private void Offer(bool ticks)
    {
        foreach (var (package, tick) in ticks ? _addons : new())
        {
            bool have = _userFolder != "" && OfficialPackages.IsInstalled(_userFolder, package);
            tick.Text = have ? $"{package.Title}: already here" : $"{package.Title} ({package.SizeText})";
            Allow(tick, !have && _userFolder != "");
        }
        long size = (_contentDone ? 0 : OfficialPackages.Content.Size) + TickedAddons().Sum(s => s.Package.Size);
        _download.Text = size > 0 ? $"Download ({size / 1e6:0.0} MB)" : "Download";
        Allow(_download, size > 0);
        Allow(_useFiles, size > 0);
        KeepInRows();
    }

    /// <summary>The about screen has got an add-on: it's here now, and nothing asks for it any more.</summary>
    public void AddonFetched()
    {
        if (_cancelButton.Visible)
            return;   // a download or copy is under way: what's here is looked at as it ends
        var focused = Focused;   // before its box can't be chosen any more, which drops the focus
        Offer(true);
        AskAgain();
        if (focused?.FocusMode == FocusModeEnum.None)
            Focus(_continue.Visible ? _continue : _download.Disabled ? _quit : _download);
    }

    private void KeepInRows()
    {
        KeepInRow(_addons.Select(a => a.Box));
        KeepInRow(new[] { _download, _useFiles, _cancelButton, _continue, _quit });
    }

    // The ticked add-ons not yet here (the boxes are locked while busy, so not their Disabled).
    private IEnumerable<DownloadStep> TickedAddons() =>
        _addons.Where(a => a.Box.ButtonPressed && _userFolder != "" && !OfficialPackages.IsInstalled(_userFolder, a.Package))
            .Select(a => new DownloadStep(a.Package, OfficialPackages.StoredPath(_userFolder, a.Package)));

    // missing: ticked add-ons that weren't in the player's folder, to offer as downloads after.
    private async void Fetch(List<DownloadStep> steps, string busy, IReadOnlyList<OfficialPackage>? missing = null, string folder = "")
    {
        Busy(busy);
        using var http = new System.Net.Http.HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AttackOnCrateris/0.1");
        DownloadResult result;
        try
        {
            result = await PackageDownloads.Run(http, steps,
                step =>
                {
                    _status.Text = step.CopyFrom is not null ? $"Copying the {step.Package.Title}..."
                        : step.Required ? busy : $"Downloading the {step.Package.Title} ({step.Package.SizeText})...";
                    _bar.Value = 0;
                },
                new Progress<InstallProgress>(ShowProgress), _cancel!.Token);
        }
        catch (Exception e)
        {
            // Run reports what it expects; anything else is unexpected, but still told.
            ShowFailure(e.Message);
            OfferContinue(_contentDone);
            return;
        }
        if (result.Installed.Contains(OfficialPackages.Content))
            _contentDone = true;
        missing = StillMissing(missing ?? Array.Empty<OfficialPackage>());
        switch (result.Outcome)
        {
            case DownloadOutcome.Done when missing.Count > 0:
                AskFor(missing, folder);
                break;
            case DownloadOutcome.Done:
                Done();
                break;
            case DownloadOutcome.RequiredFailed:
                ShowFailure(string.Join(" ", result.Problems) + " You can try again, or use files you already have.");
                break;
            case DownloadOutcome.Cancelled:
                ShowFailure("Cancelled.");
                OfferContinue(_contentDone);
                break;
            case DownloadOutcome.OptionalFailed when !TickedAddons().Any():
                Done();   // the about screen got what failed here (both fetched it at once): nothing is missing
                break;
            case DownloadOutcome.OptionalFailed:
                // The game can start; the add-ons can be fetched again here or later from the about screen.
                ShowFailure(string.Join(" ", result.Problems) + (missing.Count > 0 ? " " + NotThere(missing, folder) : "")
                    + " The game doesn't need them: Continue to play, or Download to try again.");
                OfferContinue(true);
                break;
        }
    }

    // Those still ticked that the about screen hasn't got meanwhile.
    private List<OfficialPackage> StillMissing(IReadOnlyList<OfficialPackage> packages) =>
        packages.Intersect(TickedAddons().Select(s => s.Package)).ToList();

    // The content is in place, and ticked add-ons weren't in the player's folder: download them, or go on without?
    private void AskFor(IReadOnlyList<OfficialPackage> missing, string folder)
    {
        Ask("");
        _asked = (missing, folder);
        AskAgain();
        OfferContinue(true);
        Focus(_download);   // they were ticked
    }

    // The status once what's wanted has changed (a tick, an add-on got): that question, if it's up, for what's still
    // wanted of it; nothing once there's nothing to download, a failure's "try again" neither.
    private void AskAgain()
    {
        if (_download.Disabled)
        {
            _status.Text = "";
            return;
        }
        if (_asked is not var (packages, folder))
            return;
        var missing = StillMissing(packages);
        _status.Text = missing.Count > 0 ? NotThere(missing, folder) + " Download to get what's missing, or Continue without." : "";
    }

    // "The 3DO voiceovers and the 3DO music aren't in FOLDER."
    private static string NotThere(IReadOnlyList<OfficialPackage> missing, string folder)
    {
        string names = string.Join(" and the ", missing.Select(p => p.Title));
        bool one = missing.Count == 1 && missing[0] == OfficialPackages.Music;   // the music is; the voiceovers are
        return $"The {names} {(one ? "isn't" : "aren't")} in {folder}.";
    }

    private void OfferContinue(bool offered)
    {
        _continue.Visible = offered;
        KeepInRows();
        if (offered)
            Focus(_continue);
    }

    /// <summary>Ticks an add-on, by its file name (testing).</summary>
    public void Tick(string fileName)
    {
        foreach (var (package, tick) in _addons)
        {
            if (package.FileName == fileName && !tick.Disabled)
                tick.ButtonPressed = true;
        }
    }

    /// <summary>Acts as if the player chose <paramref name="folder"/> with "Use files I already have" (testing).</summary>
    public void Choose(string folder) => UseFolder(folder);

    // The player's own files, from the folder they're in: the content must be there (unless it's in place already);
    // a ticked add-on that isn't is offered as a download once the rest are copied (the owner, 2026-12-30).
    private void UseFolder(string folder)
    {
        var steps = new List<DownloadStep>();
        if (!_contentDone)
        {
            if (OfficialPackages.FindIn(folder, OfficialPackages.Content) is not { } content)
            {
                ShowFailure($"{OfficialPackages.Content.FileName} isn't in {folder}. Choose the folder it's in, or download it.");
                Focus(_useFiles);
                return;
            }
            steps.Add(new DownloadStep(OfficialPackages.Content, _destination, Required: true, CopyFrom: content));
        }
        var missing = new List<OfficialPackage>();
        foreach (var step in TickedAddons())
        {
            if (OfficialPackages.FindIn(folder, step.Package) is { } own)
                steps.Add(step with { CopyFrom = own });
            else
                missing.Add(step.Package);
        }
        Fetch(steps, $"Looking in {folder}...", missing, folder);
    }

    private void Busy(string text)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        _asked = null;
        Allow(_download, false);
        Allow(_useFiles, false);
        _continue.Visible = false;
        foreach (var (package, tick) in _addons)
            Allow(tick, false);
        _cancelButton.Visible = true;
        KeepInRows();
        Focus(_cancelButton);
        _bar.Visible = true;
        _bar.Value = 0;
        _status.Text = text;
    }

    private void ShowProgress(InstallProgress p)
    {
        if (p.Total is long total && total > 0)
            _bar.Value = 100.0 * p.Done / total;
    }

    /// <summary>The package put in place couldn't be opened after all: it's to be got again.</summary>
    public void Refused(string message)
    {
        _contentDone = false;
        _asked = null;
        OfferContinue(false);
        ShowFailure(message);
    }

    // Shows what went wrong and lets the player try again.
    private void ShowFailure(string message)
    {
        Ask(message);
        GD.PrintErr(message);
    }

    // Nothing under way: the choices again, with what the player should know.
    private void Ask(string message)
    {
        _cancelButton.Visible = false;
        Offer(true);
        Focus(_download.Disabled ? _quit : _download);
        _bar.Visible = false;
        _status.Text = message;
    }

    private void Done()
    {
        _cancelButton.Visible = false;
        _status.Text = "Done.";
        Installed?.Invoke(_destination);
    }
}

/// <summary>
/// Shown when the official package is in place but the game couldn't read
/// what it needs from it, or the game's own data couldn't be read (a broken
/// install: audit finding F74): what went wrong, and Quit, with
/// <paramref name="exitCode"/>. Offering the download again wouldn't help,
/// since it would fetch the same file.
/// </summary>
public partial class ContentErrorScreen : NoticeScreen
{
    public ContentErrorScreen(string message, int exitCode = 4)
    {
        NoticeLabels.Opaque(this);
        SetAnchorsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(680, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);
        var heading = NoticeLabels.Heading("The game can't start");
        heading.AddThemeFontSizeOverride("font_size", 26);
        box.AddChild(heading);
        box.AddChild(NoticeLabels.Paragraph(message + " Please report this, with the message above."));
        var quit = new Button { Text = "Quit", SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        quit.Pressed += () => GetTree().Quit(exitCode);
        box.AddChild(quit);
        Focus(quit);
    }

    public ContentErrorScreen() : this("")
    {
    }
}

/// <summary>
/// Shown when the host's saved game can't be loaded (a save of another
/// version, a damaged file, or one the save's own checks refuse): why, and
/// Quit; for the newest autosave, which a start with no options loads (stage
/// 6a item 1), also "Start a new game", which keeps the file
/// under another name (<see cref="NewGame"/>) so the new game's saves don't
/// write over it. A file named by --load gets Quit only: the command line
/// asked for that game.
/// </summary>
public partial class SaveErrorScreen : NoticeScreen
{
    /// <summary>The player chose a new game.</summary>
    public event Action? NewGame;

    private readonly Label _failure;

    public SaveErrorScreen(string message, bool offerNewGame)
    {
        NoticeLabels.Opaque(this);
        SetAnchorsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(680, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);
        var heading = NoticeLabels.Heading("The saved game can't be loaded");
        heading.AddThemeFontSizeOverride("font_size", 26);
        box.AddChild(heading);
        box.AddChild(NoticeLabels.Paragraph(message));
        if (offerNewGame)
            box.AddChild(NoticeLabels.Paragraph("Start a new game keeps the file under another name, beside it, and starts a new game."));
        _failure = NoticeLabels.Paragraph("");
        _failure.Visible = false;
        box.AddChild(_failure);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);
        var quit = new Button { Text = "Quit" };
        quit.Pressed += () => GetTree().Quit(5);
        Focus(quit);
        if (offerNewGame)
        {
            var start = new Button { Text = "Start a new game" };
            start.Pressed += () => NewGame?.Invoke();
            buttons.AddChild(start);
            Focus(start);
        }
        buttons.AddChild(quit);
    }

    public SaveErrorScreen() : this("", false)
    {
    }

    /// <summary>The new game couldn't be started (the file couldn't be kept aside): why, under the rest.</summary>
    public void ShowFailure(string message)
    {
        _failure.Text = message;
        _failure.Visible = true;
    }
}

/// <summary>
/// One optional add-on on the about screen: whether it's here, and if not,
/// Download and "Use a file I already have", each checked against its
/// pinned SHA-256 and kept unchanged.
/// </summary>
public partial class AddonRow : VBoxContainer
{
    private readonly OfficialPackage _package;
    private readonly string _userFolder;
    private readonly string _destination;
    private readonly Label _title = new() { CustomMinimumSize = new Vector2(250, 0) };
    private readonly Label _status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly ProgressBar _bar = new() { CustomMinimumSize = new Vector2(640, 16), Visible = false };
    private readonly Button _download = new();
    private readonly Button _useFile = new() { Text = "Use a file I already have..." };
    private readonly Button _cancelButton = new() { Text = "Cancel", Visible = false };
    private readonly FileDialog _picker = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenFile,
        Access = FileDialog.AccessEnum.Filesystem,
        Filters = new[] { "*.uqm ; UQM add-on package" },
        UseNativeDialog = true,
    };
    private CancellationTokenSource? _cancel;

    public AddonRow(OfficialPackage package, string userFolder)
    {
        _package = package;
        _userFolder = userFolder;
        _destination = OfficialPackages.StoredPath(userFolder, package);
        _download.Text = $"Download ({package.SizeText})";
        _picker.Title = $"Choose {package.FileName}";
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 12);
        line.AddChild(_title);
        line.AddChild(_download);
        line.AddChild(_useFile);
        line.AddChild(_cancelButton);
        AddChild(line);
        AddChild(_bar);
        AddChild(_status);
        AddChild(_picker);
        _download.Pressed += Download;
        _useFile.Pressed += () => _picker.PopupCentered(new Vector2I(800, 500));
        _picker.FileSelected += UseFile;
        _cancelButton.Pressed += () => _cancel?.Cancel();
        _status.Visible = false;
        Refresh();
    }

    /// <summary>
    /// The buttons for the mouse alone: over the game (the about screen),
    /// one clicked would otherwise hold the keyboard's focus and take the
    /// game's Enter or Space (their key-ups: the lander report's, audit
    /// finding F33).
    /// </summary>
    public void MouseOnly()
    {
        foreach (var b in new[] { _download, _useFile, _cancelButton })
            b.FocusMode = FocusModeEnum.None;
    }

    public AddonRow() : this(OfficialPackages.Music, "")
    {
    }

    /// <summary>The add-on was put in place.</summary>
    public event Action? Fetched;

    /// <summary>Shows whether the add-on is here now (the first-run screen may have fetched it since).</summary>
    public void Refresh()
    {
        if (_cancelButton.Visible)
            return;   // a download or copy is under way
        bool have = _userFolder != "" && OfficialPackages.IsInstalled(_userFolder, _package);
        _title.Text = have ? $"{_package.Title}: here" : $"{_package.Title}: not here";
        _download.Visible = _useFile.Visible = !have;
    }

    private async void Download()
    {
        Busy($"Downloading the {_package.Title}...");
        try
        {
            using var http = new System.Net.Http.HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AttackOnCrateris/0.1");
            await ContentInstaller.Download(http, _package, _destination, new Progress<InstallProgress>(ShowProgress), _cancel!.Token);
            Finished(null);
        }
        catch (OperationCanceledException)
        {
            Finished("Cancelled.");
        }
        catch (Exception e)
        {
            Finished(e.Message);
        }
    }

    private async void UseFile(string path)
    {
        Busy($"Checking {path}...");
        try
        {
            await ContentInstaller.CopyFrom(path, _package, _destination, new Progress<InstallProgress>(ShowProgress), _cancel!.Token);
            Finished(null);
        }
        catch (OperationCanceledException)
        {
            Finished("Cancelled.");
        }
        catch (Exception e)
        {
            Finished(e.Message);
        }
    }

    private void Busy(string text)
    {
        _cancel = new CancellationTokenSource();
        _download.Disabled = _useFile.Disabled = true;
        _cancelButton.Visible = _bar.Visible = true;
        _bar.Value = 0;
        _status.Text = text;
        _status.Visible = true;
    }

    private void ShowProgress(InstallProgress p)
    {
        if (p.Total is long total && total > 0)
            _bar.Value = 100.0 * p.Done / total;
    }

    private void Finished(string? problem)
    {
        _download.Disabled = _useFile.Disabled = false;
        _cancelButton.Visible = _bar.Visible = false;
        _status.Text = problem ?? "Done: used from the game's next start (the add-ons are loaded as it starts), if Setup's Sound page has it on.";
        if (problem != null)
            GD.PrintErr(problem);
        Refresh();
        if (problem == null)
            Fetched?.Invoke();
    }
}

/// <summary>
/// The about screen (F1): the engine, the content notice, so it stays
/// available after the first run, and the optional 3DO add-ons.
/// </summary>
public partial class AboutScreen : PanelContainer
{
    /// <summary>The keys, by where they work (Setup's Keys page can change the flight and battle ones).</summary>
    public const string KeysHelp =
        "Flight: left and right turn, up thrusts, Esc opens the menu.\n" +
        "Menus: arrows choose, Enter selects, Esc goes back (from the flight menu, choose Navigate).\n" +
        "Lander: left and right turn, up drives, Space fires, Esc takes off.\n" +
        "Battle: left and right turn, up thrusts, Space fires, Shift is the special weapon, Esc retreats where that's allowed.\n" +
        "Talks: up and down choose a reply, Enter says it, left and right page back and on, Esc skips the lines, then shows the summary.\n" +
        "T: write to the other players. G: give another player something. P or Pause: pause the game (the host).\n" +
        "F1: this screen. F3: debug text. F10: quit. F11: fullscreen.";

    /// <summary>An add-on was put in place from here, perhaps after the screen was closed.</summary>
    public event Action? AddonFetched;

    public AboutScreen() : this("")
    {
    }

    public AboutScreen(string userFolder)
    {
        NoticeLabels.Opaque(this);
        SetAnchorsPreset(LayoutPreset.FullRect);
        // Taller than the window with the add-ons: it scrolls.
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        AddChild(scroll);
        var center = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(680, 0) };
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);
        var heading = NoticeLabels.Heading("Attack on Crateris");
        heading.AddThemeFontSizeOverride("font_size", 26);
        box.AddChild(heading);
        box.AddChild(NoticeLabels.Paragraph(
            "A free engine for drop-in co-op play of The Ur-Quan Masters content, for up to 4 players. " +
            "Free software under the GNU General Public License, version 2 or (at your option) any later version; " +
            "parts are ported from The Ur-Quan Masters source code. The code is written by an AI coding assistant " +
            "(Claude); the project owner designs, reviews and playtests."));
        var keys = NoticeLabels.Heading("Keys");
        keys.AddThemeFontSizeOverride("font_size", 20);
        box.AddChild(keys);
        box.AddChild(NoticeLabels.Paragraph(KeysHelp));
        var content = NoticeLabels.Heading(ContentNotice.Title);
        content.AddThemeFontSizeOverride("font_size", 20);
        box.AddChild(content);
        box.AddChild(NoticeLabels.Paragraph(ContentNotice.Body));
        if (userFolder != "")
        {
            var addons = NoticeLabels.Heading("The 3DO voiceovers and music (optional)");
            addons.AddThemeFontSizeOverride("font_size", 20);
            box.AddChild(addons);
            box.AddChild(NoticeLabels.Paragraph("From the 3DO version of the game, by Toys for Bob, under the same license as the content. " +
                "The game loads them as it starts (as UQM does): the 3DO music plays in place of the original music where it has " +
                "a track, and with the voiceovers the aliens speak their lines. One got here is used from the game's next " +
                "start. Setup's Sound page turns each on or off."));
            var rows = OfficialPackages.Addons.Select(package => new AddonRow(package, userFolder)).ToList();
            foreach (var row in rows)
            {
                row.MouseOnly();
                row.Fetched += () => AddonFetched?.Invoke();
                box.AddChild(row);
            }
            // The first-run screen may have fetched one since this screen was made.
            VisibilityChanged += () =>
            {
                if (Visible)
                    rows.ForEach(r => r.Refresh());
            };
        }
        box.AddChild(NoticeLabels.Heading("F1 or Esc: close"));
    }
}
