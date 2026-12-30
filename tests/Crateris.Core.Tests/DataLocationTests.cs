// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Content;

namespace Crateris.Core.Tests;

/// <summary>Where the game looks for its own data files.</summary>
[Trait("Topic", "content")]
public class DataLocationTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "crateris-place");
    private static readonly string Project = Path.Combine(Root, "repo", "game") + Path.DirectorySeparatorChar;   // as res:// comes
    private static readonly string Executable = Path.Combine(Root, "Crateris", "Crateris.x86_64");

    [Fact]
    public void FromTheRepositoryItsBesideTheProject() =>
        Assert.Equal(Path.Combine(Root, "repo", "data"), DataLocation.Find(null, false, Project, Executable));

    [Fact]
    public void InAnExportedGameItsBesideTheExecutable() =>
        // Godot gives an exported game no folder for res://.
        Assert.Equal(Path.Combine(Root, "Crateris", "data"), DataLocation.Find("", true, "", Executable));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFolderGivenIsUsedAsItIs(bool exported) =>
        Assert.Equal("elsewhere", DataLocation.Find("elsewhere", exported, Project, Executable));
}
