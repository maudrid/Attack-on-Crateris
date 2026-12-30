// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using System.Security.Cryptography;
using System.Text;

namespace Crateris.Core.Net;

/// <summary>
/// Who a player is, to the hosts they join (docs/plans/online-lobby.md, "What
/// an open list changes"): a key pair made once for their id on this
/// computer, whose private half never leaves it. A host's game keeps the
/// public one with the ship, and lets only who can sign with the other have it.
/// </summary>
public sealed class PlayerKey
{
    /// <summary>The folder of the keys, beside the settings.</summary>
    public const string Folder = "keys";

    /// <summary>The longest public key and signature taken, in characters.</summary>
    public const int MostChars = 200;

    private readonly ECDsa _key;

    private PlayerKey(ECDsa key)
    {
        _key = key;
        Public = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    /// <summary>The public half, as it's sent and kept.</summary>
    public string Public { get; }

    /// <summary>A new one, kept nowhere.</summary>
    public static PlayerKey Make() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

    /// <summary>What proves this text is from the key's owner.</summary>
    public string Sign(string text) => Convert.ToBase64String(_key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256));

    /// <summary>A public key's sign, short enough to be read out: how a host tells one who asks for a ship from another.</summary>
    public static string SignOf(string publicKey) =>
        string.Concat(SHA256.HashData(Encoding.UTF8.GetBytes($"Attack on Crateris: a key's sign\n{publicKey}")).Take(JoinCode.Length).Select(b => JoinCode.Letters[b % JoinCode.Letters.Length]));

    /// <summary>Whether a public key's owner signed this text; false for anything that isn't a key or a signature.</summary>
    public static bool Signed(string publicKey, string text, string signature)
    {
        if (publicKey.Length > MostChars || signature.Length > MostChars)
            return false;
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.KeySize == 256 && key.VerifyData(Encoding.UTF8.GetBytes(text), Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The file of a player's key: named by a hash of their id, so two ids of a computer's each have their own.</summary>
    public static string PathOf(string folder, string playerId) =>
        Path.Combine(folder, Folder, $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(playerId)))[..16].ToLowerInvariant()}.pem");

    /// <summary>
    /// The player's key on this computer, made the first time. One that can't
    /// be read is kept beside (<c>.STAMP.bad</c>) and another made; one that
    /// can't be written holds for the run.
    /// </summary>
    /// <param name="folder">The settings' folder.</param>
    /// <param name="problem">What went wrong, for the log, or null.</param>
    public static PlayerKey Of(string folder, string playerId, out string? problem)
    {
        string path = PathOf(folder, playerId);
        problem = null;
        try
        {
            if (Read(path, out problem) is { } kept)
                return kept;
            if (problem is not null && File.Exists(path))
                File.Move(path, $"{path}.{DateTime.Now:yyyyMMdd-HHmmss}.bad");
            var made = Make();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string part = $"{path}.{Guid.NewGuid():N}.part";
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;   // (nobody else's to read)
            using (var file = new StreamWriter(part, options))
                file.Write(made._key.ExportPkcs8PrivateKeyPem());
            try
            {
                File.Move(part, path);
                return made;
            }
            catch (IOException) when (File.Exists(path))
            {
                File.Delete(part);   // (another game of this computer's made it just now: that one's then)
                return Read(path, out problem) ?? made;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = $"The player's key couldn't be kept in {path} ({e.Message}): it holds for this run, and hosts will take the next one for someone else's.";
            return Make();
        }
    }

    // The key in a file: null if there's none, or with why it can't be read.
    private static PlayerKey? Read(string path, out string? problem)
    {
        problem = null;
        if (!File.Exists(path))
            return null;
        string text = File.ReadAllText(path);
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(text);
            if (key.KeySize == 256)
                return new PlayerKey(key);
            problem = $"{path} isn't a player's key: another was made.";
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            problem = $"The player's key in {path} can't be read ({e.Message}): another was made.";
        }
        key.Dispose();
        return null;
    }
}
