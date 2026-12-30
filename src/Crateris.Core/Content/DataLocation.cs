// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

namespace Crateris.Core.Content;

/// <summary>
/// Where the game's own data files (<c>data/*.json</c>) are: the folder
/// <see cref="EnvironmentVariable"/> names, else, in an exported game,
/// <see cref="FolderName"/> beside the executable (where
/// <c>tools/build_release.py</c> puts it), else <see cref="FolderName"/>
/// beside the Godot project's folder, as in the repository. An exported
/// game has no project folder: Godot's <c>res://</c> is inside its package.
/// </summary>
public static class DataLocation
{
    /// <summary>Points at another data folder (testing).</summary>
    public const string EnvironmentVariable = "CRATERIS_DATA";

    /// <summary>The data folder's name, in the repository and in a build.</summary>
    public const string FolderName = "data";

    /// <summary>
    /// The data folder. <paramref name="given"/> is
    /// <see cref="EnvironmentVariable"/>'s value; <paramref name="projectFolder"/>
    /// is where <c>res://</c> is, used only if the game isn't
    /// <paramref name="exported"/>.
    /// </summary>
    public static string Find(string? given, bool exported, string projectFolder, string executable)
    {
        if (!string.IsNullOrEmpty(given))
            return given;
        string folder = exported
            ? System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(executable))!
            : System.IO.Path.Combine(projectFolder, "..");
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, FolderName));
    }
}
