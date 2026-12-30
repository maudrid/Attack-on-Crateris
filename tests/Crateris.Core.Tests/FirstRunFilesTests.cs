// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Net;
using System.Security.Cryptography;
using Crateris.Core.Content;

namespace Crateris.Core.Tests;

/// <summary>
/// The first-run screen's rules (<see cref="FirstRunFiles"/>): what's found,
/// what Download would fetch, what's copied from the player's folder, and
/// when the game can start. The packages are small stand-ins, downloaded
/// from a handler that answers in place of the network.
/// </summary>
[Trait("Topic", "content")]
public sealed class FirstRunFilesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"crateris-first-run-{Guid.NewGuid():N}");
    private readonly Dictionary<string, byte[]> _bytes = new();
    private readonly HashSet<string> _broken = new();   // downloads that fail
    private readonly List<string> _asked = new();       // the files asked of the network
    private readonly OfficialPackage _content, _voice, _music;
    private readonly FirstRunFiles _files;
    private readonly HttpClient _http;
    private Action<string>? _downloading;

    public FirstRunFilesTests()
    {
        _content = Package("content", 1000);
        _voice = Package("voice", 5000);
        _music = Package("music", 300);
        _files = New();
        _http = new HttpClient(new Network(this));
    }

    private FirstRunFiles New(params OfficialPackage[] off) =>
        new(User, OfficialPackages.StoredPath(User, _content), _content, new[] { _voice, _music }, off.Contains);

    private string User => Path.Combine(_dir, "user");

    private OfficialPackage Package(string name, int size)
    {
        byte[] bytes = _bytes[name + ".uqm"] = RandomNumberGenerator.GetBytes(size);
        return new OfficialPackage(name, name + ".uqm", size, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), $"http://test/{name}.uqm");
    }

    private sealed class Network : HttpMessageHandler
    {
        private readonly FirstRunFilesTests _test;
        public Network(FirstRunFilesTests test) => _test = test;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            string name = request.RequestUri!.AbsolutePath.TrimStart('/');
            _test._asked.Add(name);
            _test._downloading?.Invoke(name);
            cancel.ThrowIfCancellationRequested();
            return Task.FromResult(_test._broken.Contains(name) ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_test._bytes[name]) });
        }
    }

    // A folder of the player's with these files; one named with a ! is a wrong file.
    private string Folder(params string[] names)
    {
        string folder = Path.Combine(_dir, "own" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        foreach (string name in names)
            File.WriteAllBytes(Path.Combine(folder, name.TrimStart('!') + ".uqm"), name[0] == '!' ? new byte[] { 1 } : _bytes[name + ".uqm"]);
        return folder;
    }

    private void PutInPlace(OfficialPackage package)
    {
        string at = OfficialPackages.StoredPath(User, package);
        Directory.CreateDirectory(Path.GetDirectoryName(at)!);
        File.WriteAllBytes(at, _bytes[package.FileName]);
    }

    private Task<bool> Get(bool download, CancellationToken cancel = default) => _files.Get(_http, download, () => { }, cancel);

    private (PackageState Content, PackageState Voice, PackageState Music) States =>
        (_files.StateOf(_content), _files.StateOf(_voice), _files.StateOf(_music));

    [Fact]
    public async Task TheDownloadIsWhatsTickedAndTheGameWaitsForTheContent()
    {
        Assert.Equal((PackageState.NotFound, PackageState.NotFound, PackageState.NotFound), States);
        Assert.Equal(1000, _files.DownloadSize);
        Assert.True(_files.IsTicked(_content) && !_files.CanTick(_content));   // needed: always ticked
        _files.Tick(_voice, true);
        Assert.Equal(6000, _files.DownloadSize);
        _files.Tick(_music, true);
        Assert.Equal(6300, _files.DownloadSize);
        _files.Tick(_voice, false);
        Assert.Equal(1300, _files.DownloadSize);
        Assert.False(_files.CanPlay);

        Assert.True(await Get(download: true));
        Assert.Equal(new[] { "content.uqm", "music.uqm" }, _asked);
        Assert.Equal((PackageState.Downloaded, PackageState.NotFound, PackageState.Downloaded), States);
        Assert.True(_files.CanPlay);
        Assert.Equal(0, _files.DownloadSize);
        Assert.True(_files.CanTick(_music));    // here, and still the player's to choose
        _files.Tick(_voice, true);              // one more, after
        Assert.Equal(5000, _files.DownloadSize);
        Assert.True(_files.CanPlay);
    }

    [Fact]
    public async Task AFoldersFilesAreTickedAndCopiedByPlayAndTheDownloadIsTheRest()
    {
        _files.Tick(_voice, true);
        Assert.True(_files.LookIn(Folder("content", "music")));
        Assert.Equal((PackageState.Found, PackageState.NotFound, PackageState.Found), States);
        Assert.Equal(5000, _files.DownloadSize);   // the voice alone
        Assert.True(_files.IsTicked(_music) && _files.CanTick(_music));   // ticked as it was found
        Assert.True(_files.HasCopies && _files.CanPlay);
        Assert.False(_files.IsHere(_content) || _files.IsHere(_music));   // nothing copied yet

        Assert.True(await Get(download: false));   // Play
        Assert.Empty(_asked);   // nothing from the network
        Assert.Equal((PackageState.Found, PackageState.NotFound, PackageState.Found), States);
        Assert.True(_files.CanPlay);
        Assert.False(_files.HasCopies);
        Assert.Equal(_bytes["music.uqm"], File.ReadAllBytes(OfficialPackages.StoredPath(User, _music)));

        Assert.True(await Get(download: true));
        Assert.Equal(new[] { "voice.uqm" }, _asked);
        Assert.Equal(PackageState.Downloaded, _files.StateOf(_voice));
    }

    [Fact]
    public async Task AFolderWithoutTheContentGivesWhatItHas()
    {
        Assert.False(_files.LookIn(Folder("music")));
        Assert.False(_files.CanPlay);
        Assert.Equal((PackageState.NotFound, PackageState.NotFound, PackageState.Found), States);
        Assert.Equal(1000, _files.DownloadSize);
        Assert.True(await Get(download: true));
        Assert.Equal(new[] { "content.uqm" }, _asked);
        Assert.False(_files.IsHere(_music));   // Download only downloads: Play copies
        Assert.True(_files.CanPlay && _files.HasCopies);
        Assert.True(await Get(download: false));
        Assert.True(_files.IsHere(_music));
        Assert.True(_files.LookIn(Folder()));   // the content is here already: none is missed
    }

    [Fact]
    public async Task OneFoundCanBeUntickedAndTickedAgain()
    {
        _files.LookIn(Folder("content", "voice"));
        _files.Tick(_voice, false);
        Assert.Equal((PackageState.Found, 0L), (_files.StateOf(_voice), _files.DownloadSize));   // found, if not wanted
        Assert.True(await Get(download: false));
        Assert.False(_files.IsHere(_voice));   // left where it is
        Assert.Null(_files.Use(_voice));       // and its setting as it is
        Assert.False(_files.HasCopies);
        _files.Tick(_voice, true);
        Assert.Equal(0, _files.DownloadSize);
        Assert.True(_files.HasCopies);
        Assert.True(await Get(download: false));
        Assert.True(_files.IsHere(_voice));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task OneHereAndUntickedIsKeptAndNotUsed()
    {
        _files.Tick(_music, true);
        Assert.True(await Get(download: true));
        Assert.True(_files.Use(_music));
        _files.Tick(_music, false);
        Assert.False(_files.IsTicked(_music));
        Assert.False(_files.Use(_music));
        Assert.Equal((PackageState.Downloaded, 0L), (_files.StateOf(_music), _files.DownloadSize));
        Assert.True(_files.IsHere(_music));
        _files.Tick(_music, true);
        Assert.Equal(0, _files.DownloadSize);   // nothing to get again
        Assert.True(_files.Use(_music));
    }

    [Fact]
    public void OnesHereAlreadyAreTickedUnlessTurnedOffInSetup()
    {
        PutInPlace(_voice);
        PutInPlace(_music);
        var files = New(off: _music);
        Assert.True(files.IsTicked(_voice) && files.CanTick(_voice));
        Assert.True(files.CanTick(_music));
        Assert.False(files.IsTicked(_music));
        Assert.Equal((PackageState.Found, 1000L), (files.StateOf(_music), files.DownloadSize));
        Assert.Equal((true, false), (files.Use(_voice), files.Use(_music)));
    }

    [Fact]
    public async Task AFolderDoesntTurnOnOneThatsHereAndUnticked()
    {
        PutInPlace(_voice);
        PutInPlace(_music);
        var files = New(off: _voice);   // the voice turned off in Setup
        files.Tick(_music, false);      // the music by the player, now
        files.LookIn(Folder("content", "voice", "music"));   // for the content's sake
        Assert.False(files.IsTicked(_voice) || files.IsTicked(_music));
        Assert.True(await files.Get(_http, download: false, () => { }, default));
        Assert.Equal((false, false), (files.Use(_voice), files.Use(_music)));
        files.Tick(_voice, true);
        files.LookIn(Folder("content"));   // nor does another untick one that's here
        Assert.True(files.IsTicked(_voice));
    }

    [Fact]
    public async Task AnotherFolderIsLookedInAfresh()
    {
        _files.LookIn(Folder("voice", "music"));
        Assert.Equal(PackageState.Found, _files.StateOf(_voice));
        _files.Tick(_music, false);
        _files.Tick(_music, true);   // the player's own tick now
        _files.LookIn(Folder("content"));
        Assert.Equal((PackageState.Found, PackageState.NotFound, PackageState.NotFound), States);
        Assert.False(_files.IsTicked(_voice));   // only the folder had ticked it: not to be downloaded unasked
        Assert.True(_files.IsTicked(_music));
        Assert.Equal(300, _files.DownloadSize);
        await Get(download: false);
        Assert.True(_files.CanPlay);
    }

    [Fact]
    public async Task AWrongFileIsToBeDownloadedInstead()
    {
        _files.Tick(_voice, true);
        _files.Tick(_music, true);
        _files.LookIn(Folder("content", "!voice", "music"));
        Assert.False(await Get(download: false));
        Assert.StartsWith("voice.uqm isn't the official UQM 0.8.0 voice", _files.Message);   // by its name, not its whole path
        Assert.Equal((PackageState.Found, PackageState.Unusable, PackageState.Found), States);
        Assert.Equal(5000, _files.DownloadSize);
        Assert.False(_files.HasCopies);   // not tried again
        Assert.True(_files.CanPlay);      // it isn't needed
        Assert.True(await Get(download: true));
        Assert.Equal(PackageState.Downloaded, _files.StateOf(_voice));
    }

    [Fact]
    public async Task AWrongContentIsDownloadedAndTheRestStillCopied()
    {
        _files.Tick(_music, true);
        _files.LookIn(Folder("!content", "music"));
        Assert.False(await Get(download: false));
        Assert.Equal((PackageState.Unusable, PackageState.NotFound, PackageState.Found), States);
        Assert.True(_files.IsHere(_music));   // copied all the same
        Assert.False(_files.CanPlay);
        Assert.Equal(1000, _files.DownloadSize);
        Assert.True(await Get(download: true));
        Assert.Equal(new[] { "content.uqm" }, _asked);
        Assert.True(_files.CanPlay);
    }

    [Fact]
    public async Task AFailedDownloadIsSaidAndCanBeTriedAgain()
    {
        _files.Tick(_music, true);
        _broken.Add("music.uqm");
        Assert.False(await Get(download: true));
        Assert.Contains("404", _files.Message);
        Assert.Equal((PackageState.Downloaded, PackageState.NotFound, PackageState.DownloadFailed), States);
        Assert.True(_files.CanPlay);
        Assert.Equal(300, _files.DownloadSize);
        _broken.Clear();
        Assert.True(await Get(download: true));
        Assert.Equal(PackageState.Downloaded, _files.StateOf(_music));
        Assert.Equal(new[] { "content.uqm", "music.uqm", "music.uqm" }, _asked);   // the content once
    }

    [Fact]
    public async Task ACancelledRunKeepsWhatCameAndLocksNothing()
    {
        using var cancel = new CancellationTokenSource();
        _files.Tick(_voice, true);
        _downloading = name =>
        {
            Assert.True(_files.Busy);
            Assert.False(_files.CanPlay || _files.CanTick(_voice));
            if (name != "voice.uqm")
                return;
            Assert.Equal((PackageState.Downloaded, PackageState.Downloading, PackageState.NotFound), States);   // each said as it comes
            cancel.Cancel();
        };
        Assert.False(await Get(download: true, cancel.Token));
        Assert.Equal("Cancelled.", _files.Message);
        Assert.False(_files.Busy);
        Assert.Equal((PackageState.Downloaded, PackageState.NotFound), (_files.StateOf(_content), _files.StateOf(_voice)));
        Assert.True(_files.CanPlay && _files.CanTick(_voice));
        Assert.Equal(5000, _files.DownloadSize);
    }

    [Fact]
    public async Task ACancelledCopyCanBePlayedAgain()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        string folder = Folder("content");
        _files.LookIn(folder);
        Assert.Equal(0, _files.DownloadSize);
        Assert.False(await Get(download: false, cancel.Token));
        Assert.Equal("Cancelled.", _files.Message);
        Assert.Equal((PackageState.Found, 0L), (_files.StateOf(_content), _files.DownloadSize));
        Assert.True(_files.CanPlay && _files.HasCopies);
        Assert.True(await Get(download: false));
        Assert.True(_files.IsHere(_content));
    }

    [Fact]
    public async Task AnAddonTheAboutScreenGotIsHere()
    {
        _files.Tick(_music, true);
        PutInPlace(_music);
        Assert.Equal((PackageState.Found, 1000L), (_files.StateOf(_music), _files.DownloadSize));
        PutInPlace(_voice);
        _files.GotElsewhere(_voice);   // got to be used
        Assert.True(_files.IsTicked(_voice) && _files.Use(_voice) == true);

        // Both screens fetching one at once: refused here, there meanwhile: not a problem.
        File.Delete(OfficialPackages.StoredPath(User, _music));
        _broken.Add("music.uqm");
        _downloading = name =>
        {
            if (name == "music.uqm")
                PutInPlace(_music);
        };
        Assert.True(await Get(download: true));
        Assert.Equal(PackageState.Found, _files.StateOf(_music));
    }

    [Fact]
    public async Task ContentThatCantBeOpenedIsGotAgain()
    {
        PutInPlace(_content);
        Assert.False(New().CanPlay);   // the screen is up because the one that's there couldn't be used
        _files.LookIn(Folder("content"));
        await Get(download: false);
        Assert.True(_files.CanPlay);
        _files.Tick(_voice, true);
        using (var cancel = new CancellationTokenSource())
        {
            _downloading = _ => cancel.Cancel();
            await Get(download: true, cancel.Token);
            _downloading = null;
        }
        _files.ContentRefused("no names");   // Play, after that
        Assert.Equal("no names", _files.Message);   // and not "Cancelled."
        _files.Tick(_voice, false);
        Assert.False(_files.CanPlay || _files.HasCopies);
        Assert.Equal((PackageState.NotFound, 1000L), (_files.StateOf(_content), _files.DownloadSize));
        Assert.True(await Get(download: true));
        Assert.True(_files.CanPlay);
    }

    [Fact]
    public async Task ACancelledDownloadKeepsWhatWasFoundInTheFolder()
    {
        using var cancel = new CancellationTokenSource();
        _files.LookIn(Folder("content", "voice"));
        _files.Tick(_voice, false);
        await Get(download: false);
        _files.Tick(_music, true);
        _downloading = _ => cancel.Cancel();
        Assert.False(await Get(download: true, cancel.Token));
        Assert.Equal(PackageState.Found, _files.StateOf(_voice));
        _files.Tick(_voice, true);
        Assert.Equal("", _files.Message);   // "Cancelled." till the next choice
        Assert.True(_files.HasCopies);
        Assert.Equal(300, _files.DownloadSize);
    }

    [Fact]
    public async Task WhatWentWrongIsSaidWhileItsFileIsWanted()
    {
        _files.ContentRefused("the one here is broken");
        Assert.Equal("the one here is broken", _files.Message);
        string folder = Folder("music");
        _files.LookIn(folder);
        Assert.Equal($"content.uqm isn't in {folder}.", _files.Message);
        _files.Tick(_music, false);   // another tick doesn't take it away
        Assert.Equal($"content.uqm isn't in {folder}.", _files.Message);
        _files.Tick(_voice, true);
        _broken.Add("voice.uqm");
        Assert.False(await Get(download: true));
        Assert.Contains("404", _files.Message);
        Assert.DoesNotContain("content.uqm", _files.Message);   // it's here now
        _files.Tick(_voice, false);
        Assert.Equal("", _files.Message);
        _files.Tick(_voice, true);
        Assert.Contains("404", _files.Message);
        PutInPlace(_voice);   // the about screen got it
        Assert.Equal("", _files.Message);
    }

    [Fact]
    public async Task ARunThatDoesntReachAFileKeepsWhyItCouldntBeGot()
    {
        _files.Tick(_voice, true);
        _files.LookIn(Folder("!voice"));
        Assert.False(await Get(download: false));
        _broken.Add("content.uqm");
        Assert.False(await Get(download: true));
        Assert.Equal(new[] { "content.uqm" }, _asked);   // no add-on is downloaded without the content
        Assert.Equal((PackageState.DownloadFailed, PackageState.Unusable), (_files.StateOf(_content), _files.StateOf(_voice)));
        Assert.Contains("404", _files.Message);
        Assert.Contains("voice.uqm isn't the official", _files.Message);

        using var cancel = new CancellationTokenSource();
        _downloading = _ => cancel.Cancel();
        Assert.False(await Get(download: true, cancel.Token));
        Assert.StartsWith("Cancelled.\n", _files.Message);
        _files.Tick(_music, true);
        Assert.StartsWith("The download failed: 404", _files.Message);   // the reason still, not "Cancelled."

        _downloading = null;
        _broken.Clear();
        Assert.True(await Get(download: true));
        Assert.Equal("", _files.Message);
    }

    [Fact]
    public async Task AFileGoneSinceTheFolderWasChosenIsNotFound()
    {
        string folder = Folder("content", "voice");
        _files.LookIn(folder);
        Directory.Delete(folder, true);
        Assert.False(await Get(download: false));
        Assert.Contains("voice.uqm doesn't exist", _files.Message);
        Assert.False(_files.CanPlay || _files.HasCopies);   // the content gone with it
        Assert.Equal((PackageState.NotFound, 6000L), (_files.StateOf(_voice), _files.DownloadSize));
    }

    [Fact]
    public async Task OneTheAboutScreenGotBeforeItsTurnIsntFetchedAgain()
    {
        _files.Tick(_music, true);
        _downloading = _ => PutInPlace(_music);   // while the content downloads
        Assert.True(await Get(download: true));
        Assert.Equal(new[] { "content.uqm" }, _asked);
        Assert.Equal(PackageState.Found, _files.StateOf(_music));
    }

    [Fact]
    public async Task ARunIsTheOnlyOne()
    {
        string folder = Folder("content");
        int refused = 0;
        _downloading = _ =>
        {
            Assert.Throws<InvalidOperationException>(() => { _files.LookIn(folder); });
            Assert.True(Get(download: true).IsFaulted);
            refused++;
        };
        Assert.True(await Get(download: true));
        Assert.Equal(1, refused);
        Assert.True(_files.CanPlay);
    }

    [Fact]
    public async Task AFolderThatCantBeMadeIsToldAndLeavesAWayOn()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(User, "a file where the user folder should be");
        Assert.False(await Get(download: true));
        Assert.Contains("couldn't be made", _files.Message);
        Assert.Equal((PackageState.DownloadFailed, 1000L), (_files.StateOf(_content), _files.DownloadSize));
        Assert.False(_files.Busy);
    }

    public void Dispose()
    {
        _http.Dispose();
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, true);
    }
}
