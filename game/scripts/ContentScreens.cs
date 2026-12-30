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
/// The first-run screen: what the game needs, its files (a row each: ticked
/// or not, needed or optional, its size, and whether it's found), Download
/// (no "I agree": the license needs no acceptance) and "Use files I already
/// have" (a folder of the player's own), then Play once the content is here
/// or found (what was found is copied then, and the game starts),
/// and the copyright notice. <see cref="FirstRunFiles"/> has the rules;
/// Play gives the content's path to <see cref="Installed"/>.
/// </summary>
public partial class FirstRunScreen : NoticeScreen
{
    private const int Wide = 720;

    private readonly string _destination;
    private readonly FirstRunFiles _files;
    private readonly List<(OfficialPackage Package, CheckBox Box, Label State)> _rows = new();
    private readonly Label _status = new()
    {
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        CustomMinimumSize = new Vector2(Wide - 40, 40),   // two lines kept free, so a message doesn't move the rest
    };
    private readonly Button _download = new();   // its size: what it would fetch
    private readonly Button _useFiles = new() { Text = "Use files I already have..." };
    private readonly Button _cancelButton = new() { Text = "Cancel", Visible = false };
    private readonly Button _play = new() { Text = "Play" };
    private readonly Button _quit = new() { Text = "Quit" };
    private readonly FileDialog _picker = new()
    {
        FileMode = FileDialog.FileModeEnum.OpenDir,
        Access = FileDialog.AccessEnum.Filesystem,
        Title = $"Choose the folder with {ContentPackage.FileName}",
        UseNativeDialog = true,
    };
    private CancellationTokenSource? _cancel;

    /// <summary>The player chose Play, the package in place and checked; its path.</summary>
    public event Action<string>? Installed;

    public FirstRunScreen(string destination, string? problem, string userFolder = "", Func<OfficialPackage, bool>? turnedOff = null)
    {
        NoticeLabels.Opaque(this);
        _destination = destination;
        _files = new FirstRunFiles(userFolder, destination, turnedOff: turnedOff);
        if (problem != null)
            _files.ContentRefused(problem);
        SetAnchorsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        AddChild(center);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(Wide, 0) };
        box.AddThemeConstantOverride("separation", 8);
        center.AddChild(box);
        var heading = NoticeLabels.Heading(ContentNotice.Title);
        heading.AddThemeFontSizeOverride("font_size", 26);
        box.AddChild(heading);
        box.AddChild(NoticeLabels.Paragraph(ContentNotice.Intro));

        var panel = new PanelContainer();
        var frame = new StyleBoxFlat { BgColor = new Color(0.11f, 0.11f, 0.13f), BorderColor = new Color(0.35f, 0.35f, 0.4f) };
        frame.SetBorderWidthAll(1);
        frame.SetCornerRadiusAll(4);
        frame.SetContentMarginAll(12);
        panel.AddThemeStyleboxOverride("panel", frame);
        box.AddChild(panel);
        var files = new VBoxContainer();
        files.AddThemeConstantOverride("separation", 10);
        panel.AddChild(files);
        foreach (var package in _files.All)
            files.AddChild(Row(package));
        files.AddChild(ButtonRow(_download, _useFiles, _cancelButton));
        _status.AddThemeFontSizeOverride("font_size", 13);   // a reason for each of the three still fits the window
        files.AddChild(_status);

        box.AddChild(NoticeLabels.Heading("You can add the optional files later from the about screen (F1)."));
        box.AddChild(ButtonRow(_play, _quit));
        var legal = NoticeLabels.Paragraph(ContentNotice.Legal);
        legal.AddThemeFontSizeOverride("font_size", 13);
        legal.AddThemeColorOverride("font_color", Dim);
        box.AddChild(legal);
        AddChild(_picker);

        ShowFiles();
        Focus(_download);
        _download.Pressed += () => Get(download: true);
        _useFiles.Pressed += () => _picker.PopupCentered(new Vector2I(800, 500));
        _picker.DirSelected += UseFolder;
        _cancelButton.Pressed += () => _cancel?.Cancel();
        _play.Pressed += Play;
        _quit.Pressed += () =>
        {
            _cancel?.Cancel();
            GetTree().Quit();
        };
    }

    public FirstRunScreen() : this("", null)
    {
    }

    public override void _Ready()
    {
        base._Ready();
        ShowFiles();   // the way Down needs the buttons' places in the tree
    }

    private static readonly Color Dim = new(0.68f, 0.68f, 0.72f);

    private static HBoxContainer ButtonRow(params Button[] buttons)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 16);
        foreach (var button in buttons)
        {
            Raise(button, "normal", 0.22f);
            Raise(button, "hover", 0.3f);
            Raise(button, "pressed", 0.17f);
            Raise(button, "disabled", 0.14f);
            row.AddChild(button);
        }
        return row;

        // The default theme's buttons hardly show on the dark notice.
        static void Raise(Button button, string state, float light)
        {
            var box = new StyleBoxFlat { BgColor = new Color(light, light, light + 0.03f) };
            box.SetCornerRadiusAll(3);
            box.SetContentMarginAll(4);
            box.ContentMarginLeft = box.ContentMarginRight = 12;
            button.AddThemeStyleboxOverride(state, box);
        }
    }

    // A file: its box, whether it's needed, its size and its state, and under them what it is.
    private VBoxContainer Row(OfficialPackage package)
    {
        bool needed = package == _files.Content;
        var tick = new CheckBox { Text = needed ? "Game content" : package.Title, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        NoticeLabels.LightBoxes(tick);
        // One that can't be changed (the content's, all while busy) still reads as the others do.
        tick.AddThemeColorOverride("font_disabled_color", new Color(0.88f, 0.88f, 0.88f));
        tick.Toggled += on => Ticked(package, on);
        var state = Column("", 180);
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 16);
        line.AddChild(tick);
        line.AddChild(Column(needed ? "needed" : "optional", 80));
        line.AddChild(Column(package.SizeText, 90, HorizontalAlignment.Right));
        line.AddChild(state);
        var row = new VBoxContainer();
        row.AddThemeConstantOverride("separation", 0);
        row.AddChild(line);
        var what = new Label
        {
            Text = needed ? "Graphics, sounds, music and dialogue"
                : package == OfficialPackages.Voice ? "The aliens speak their lines"
                : "Plays in place of the original music where it has a track",
        };
        what.AddThemeColorOverride("font_color", Dim);
        what.AddThemeFontSizeOverride("font_size", 14);
        var indent = new MarginContainer();
        indent.AddThemeConstantOverride("margin_left", 30);
        indent.AddChild(what);
        row.AddChild(indent);
        _rows.Add((package, tick, state));
        return row;

        static Label Column(string text, int width, HorizontalAlignment side = HorizontalAlignment.Left) =>
            new() { Text = text, CustomMinimumSize = new Vector2(width, 0), HorizontalAlignment = side };
    }

    private string Words(PackageState state) => state switch
    {
        PackageState.Found => "Found locally",
        PackageState.Downloaded => "Downloaded",
        PackageState.Downloading => $"Downloading {_files.Percent}%",
        PackageState.Copying => $"Copying {_files.Percent}%",
        PackageState.DownloadFailed => "Download failed",
        PackageState.Unusable => "Can't be used",
        _ => "Not found locally",
    };

    // Whether a button can be chosen: the arrows pass one that can't.
    private static void Allow(BaseButton button, bool allowed)
    {
        button.Disabled = !allowed;
        button.FocusMode = allowed ? FocusModeEnum.All : FocusModeEnum.None;
    }

    // Everything as the files are now, and what the player should know (while busy, the rows say it).
    private void ShowFiles()
    {
        ShowRows();
        long size = _files.DownloadSize;
        _download.Text = size > 0 ? $"Download ({size / 1e6:0.0} MB)" : "Download";
        Allow(_download, size > 0 && !_files.Busy);
        Allow(_useFiles, !_files.Busy && !_files.All.All(_files.IsHere));
        _download.Visible = _useFiles.Visible = !_files.Busy;
        _cancelButton.Visible = _files.Busy;
        Allow(_play, _files.CanPlay);
        _status.Text = _files.Busy ? "" : _files.Message;
        foreach (var (_, tick, _) in _rows)
            KeepInRow(new[] { tick });
        KeepInRow(new[] { _download, _useFiles, _cancelButton });
        KeepInRow(new[] { _play, _quit });
        if (!IsInsideTree())
            return;
        // Down from the files' buttons is to Play, not to the nearest below, which may be Quit.
        foreach (var button in new[] { _download, _useFiles, _cancelButton })
            button.FocusNeighborBottom = (_play.Disabled ? _quit : _play).GetPath();
    }

    private void ShowRows()
    {
        foreach (var (package, tick, state) in _rows)
        {
            tick.SetPressedNoSignal(_files.IsTicked(package));
            Allow(tick, _files.CanTick(package));
            state.Text = Words(_files.StateOf(package));
        }
    }

    private void Ticked(OfficialPackage package, bool on)
    {
        _files.Tick(package, on);
        ShowFiles();
    }

    /// <summary>Whether the game is to use an add-on that's here (<see cref="FirstRunFiles.Use"/>).</summary>
    public bool? Use(OfficialPackage addon) => _files.Use(addon);

    // What was found is copied first; after a problem with that the player sees it, and chooses again.
    private void Play()
    {
        if (_files.HasCopies)
            Get(download: false);
        else
            Installed?.Invoke(_destination);
    }

    // What to do next: get the rest, or play.
    private Button Next => !_download.Disabled ? _download : !_play.Disabled ? _play : _quit;

    /// <summary>The about screen has got an add-on: it's here now, and ticked.</summary>
    public void AddonFetched(OfficialPackage addon)
    {
        _files.GotElsewhere(addon);
        if (_files.Busy)
            return;   // looked at as that ends
        var focused = Focused;   // before a button can't be chosen any more (Download), which drops the focus
        ShowFiles();
        if (focused?.FocusMode == FocusModeEnum.None)
            Focus(Next);
    }

    // Downloads what wasn't found, or copies what was, for Play: then the game starts, if all went well.
    private async void Get(bool download)
    {
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        using var http = new System.Net.Http.HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AttackOnCrateris/0.1");
        var getting = _files.Get(http, download, ShowRows, _cancel.Token);
        if (_files.Busy)
        {
            ShowFiles();
            Focus(_cancelButton);
        }
        bool well = await getting;
        if (!well)
            GD.PrintErr(_files.Message);
        ShowFiles();
        // After a problem the game can still start without what failed, if the content is here.
        Focus(!well && !_play.Disabled ? _play : Next);
        if (well && !download)
            Installed?.Invoke(_destination);
    }

    /// <summary>Ticks an add-on, by its file name (testing).</summary>
    public void Tick(string fileName)
    {
        foreach (var (package, tick, _) in _rows)
        {
            if (package.FileName == fileName && !tick.Disabled)
                tick.ButtonPressed = true;
        }
    }

    /// <summary>Acts as if the player chose <paramref name="folder"/> with "Use files I already have" (testing).</summary>
    public void Choose(string folder) => UseFolder(folder);

    // The player's own files, from the folder they're in (the owner, 2026-12-30): each row says whether it's found,
    // those found and not here already are ticked, and Download is left with the rest. Play copies them.
    private void UseFolder(string folder)
    {
        if (_files.Busy)
        {
            // The desktop's own chooser leaves this window open to the player: Download was chosen meanwhile.
            _status.Text = "Choose the folder again once this has finished, or cancel it first.";
            return;
        }
        bool content = _files.LookIn(folder);
        ShowFiles();
        Focus(content ? Next : _useFiles);   // without the content: another folder?
    }

    /// <summary>The package put in place couldn't be opened after all: it's to be got again.</summary>
    public void Refused(string message)
    {
        _files.ContentRefused(message);
        ShowFiles();
        Focus(Next);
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

    private bool _saysPlay;   // the status says the add-on is used once Play is chosen

    public OfficialPackage Package => _package;

    /// <summary>Whether the first-run screen is still up under this one, so the add-ons aren't loaded yet.</summary>
    public Func<bool>? BeforePlay { get; set; }

    /// <summary>The add-on was put in place.</summary>
    public event Action? Fetched;

    /// <summary>
    /// Shows whether the add-on is here now (the first-run screen may have
    /// fetched it since); "used once you choose Play" goes once Play has
    /// been chosen.
    /// </summary>
    public void Refresh()
    {
        if (_cancelButton.Visible)
            return;   // a download or copy is under way
        if (_saysPlay && BeforePlay?.Invoke() != true)
            _status.Visible = _saysPlay = false;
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
        _saysPlay = problem == null && BeforePlay?.Invoke() == true;
        _status.Text = problem ?? (_saysPlay ? "Done: used once you choose Play, if it's still ticked."
            : "Done: used from the game's next start (the add-ons are loaded as it starts), if Setup's Sound page has it on.");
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
    public event Action<OfficialPackage>? AddonFetched;

    /// <summary>Whether the first-run screen is still up under this one (<see cref="AddonRow.BeforePlay"/>).</summary>
    public Func<bool>? BeforePlay { get; set; }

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
                "a track, and with the voiceovers the aliens speak their lines. One got here once the game is running is used " +
                "from its next start. Setup's Sound page turns each on or off."));
            var rows = OfficialPackages.Addons.Select(package => new AddonRow(package, userFolder)).ToList();
            foreach (var row in rows)
            {
                row.MouseOnly();
                row.Fetched += () => AddonFetched?.Invoke(row.Package);
                row.BeforePlay = () => BeforePlay?.Invoke() == true;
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
