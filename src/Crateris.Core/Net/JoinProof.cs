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
/// A hosted game's password (docs/plans/online-lobby.md, "The host's two
/// choices"): checked by the host's game alone and never sent. Whoever joins
/// stretches theirs (PBKDF2, with the salt this one was given as it was set)
/// and answers a number of the host's with what comes of the two, the join's
/// token, the lobby service's address and who they are; so an answer is good
/// for that one join, and the host's game stretches its own only once.
/// </summary>
public sealed class GamePassword
{
    /// <summary>The fewest characters it has, and the most bytes it takes.</summary>
    public const int Least = 8, MostBytes = 64;

    /// <summary>PBKDF2's rounds (SHA-256): what each guess costs someone who has the number and an answer.</summary>
    public const int Rounds = 600_000;

    private readonly Task<byte[]> _stretched;

    /// <summary>Sets one (<see cref="Problem"/> has said it may be).</summary>
    public GamePassword(string word)
    {
        Word = word.Trim();
        Salt = JoinProof.Number();
        _stretched = Task.Run(() => Stretch(Word, Salt));
    }

    /// <summary>The word itself, for the host's own screen.</summary>
    public string Word { get; }

    /// <summary>What it's stretched with.</summary>
    public string Salt { get; }

    /// <summary>What's wrong with a word as a password, or null (none is no password).</summary>
    public static string? Problem(string word) => word.Trim() switch
    {
        { } w when w.EnumerateRunes().Count() < Least => $"A password has at least {Least} characters.",
        { } w when Encoding.UTF8.GetByteCount(w) > MostBytes => "That password is too long.",
        { } w when w.Any(char.IsControl) => "A password can't have such characters.",
        _ => null,
    };

    /// <summary>A word stretched, which takes a good part of a second.</summary>
    public static byte[] Stretch(string word, string salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(word.Trim()), Encoding.UTF8.GetBytes(salt), Rounds, HashAlgorithmName.SHA256, 32);

    /// <summary>Whether an answer to this number comes from someone who knows the password.</summary>
    public bool Takes(string answer, string number, string token, string service, string who)
    {
        // (Stretched as it was set: waited for only in the moment after.)
        byte[] mine = Encoding.UTF8.GetBytes(JoinProof.Password(_stretched.GetAwaiter().GetResult(), number, token, service, who));
        return CryptographicOperations.FixedTimeEquals(mine, Encoding.UTF8.GetBytes(answer));
    }
}

/// <summary>What the host's game asks one who says hello to answer: a number to sign with their key, and with a password's salt, to answer with that too.</summary>
/// <param name="Service">The lobby service the join came by, as the host's game has it; empty by address.</param>
/// <param name="Salt">The password's, or null if none is asked for.</param>
public sealed record JoinAsk(string Number, string Service, string? Salt = null);

/// <summary>
/// What proves who's joining, and that they know the password: each made for
/// one number of the host's, one join's token (none by address), one lobby
/// service and one player, so none of it is any use elsewhere.
/// </summary>
public static class JoinProof
{
    /// <summary>A number nobody has had before (128 bits, as text).</summary>
    public static string Number() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    /// <summary>Whether a text could be one: what a guest's game answers.</summary>
    public static bool IsNumber(string? text) => text is { Length: 32 } && text.All(char.IsAsciiHexDigitLower);

    /// <summary>What's signed to say who's joining. (No line of it can hold a line's end: they'd not be the same text.)</summary>
    public static string Who(string number, string token, string service, string playerId) =>
        $"Attack on Crateris: who's joining\n{number}\n{token}\n{service}\n{playerId}";

    /// <summary>The answer of one who knows the password; <paramref name="who"/>: their id hashed with the token (<see cref="LobbyKnock.Hash"/>).</summary>
    public static string Password(byte[] stretched, string number, string token, string service, string who) =>
        Convert.ToHexString(HMACSHA256.HashData(stretched,
            Encoding.UTF8.GetBytes($"Attack on Crateris: the password\n{number}\n{token}\n{service}\n{who}"))).ToLowerInvariant();

    /// <summary>
    /// The hello said again with what the host asked for: signed, and the
    /// password answered (which takes a good part of a second). Null, with a
    /// problem in the player's words, if it can't be.
    /// </summary>
    /// <param name="service">The service this join came by, as this game has it; empty by address.</param>
    public static Protocol.Hello? Answer(Protocol.Hello hello, JoinAsk ask, PlayerKey key, string? password, string service, out string? problem)
    {
        problem = !IsNumber(ask.Number) || ask.Salt is not null && !IsNumber(ask.Salt) ? "The host's game asked for something this one doesn't know."
            : ask.Service != service ? OtherName(ask.Service) : null;
        if (problem is not null)
            return null;
        return hello with
        {
            Key = key.Public,
            Signature = key.Sign(Who(ask.Number, hello.Token, service, hello.PlayerId)),
            Password = ask.Salt is { } salt && password is not null
                ? Password(GamePassword.Stretch(password, salt), ask.Number, hello.Token, service, LobbyKnock.Hash(hello.Token, hello.PlayerId)) : "",
        };
    }

    /// <summary>Said as the host's game has the lobby service under another address than this one: nothing proved for one holds for the other.</summary>
    public static string OtherName(string service)
    {
        string named = service.Length is > 0 and <= LobbyAddress.MostChars + 10 && !service.Any(char.IsControl) ? $" ({service})" : "";
        return $"The host reaches the lobby service by another address than you do{named}. Ask for the code with its @ and that address.";
    }
}
