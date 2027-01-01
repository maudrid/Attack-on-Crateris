// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Story;

namespace Crateris.Core.Comm;

/// <summary>
/// Which conversations are story (stage 3, decision 6): a story talk
/// pauses the game for everyone and is shown to all, the player who
/// started it replying; an ordinary one is its player's alone, under the
/// dialogue lock (item 7), but for the talks in space that take none
/// (<see cref="IsLockFreeInSpace"/>). Each script's rule is here, so 3b and
/// 3c add theirs the same way. (A table in the code, as data/ holds only what's
/// extracted from UQM.)
/// </summary>
public static class TalkRules
{
    private static readonly Dictionary<string, Func<StoryState, bool>> Rules = new()
    {
        // The commander before the alliance: the opening.
        ["comandr"] = _ => true,
        // The Ilwrath ship at Earth, which the opening brings, is story;
        // stage 3b, decision 6: every other Ilwrath talk (met in space, at
        // their homeworld) is ordinary, at their homeworld under their lock.
        ["ilwrath"] = story => story.Get("PROBE_ILWRATH_ENCOUNTER") != 0,
        // The allied commander: story when VisitStarBase starts him on
        // arrival (the starbase ready, the Chmmr's bomb installed); from
        // the starbase's menu, ordinary.
        ["starbas"] = story => story.Get("MOONBASE_ON_SHIP") != 0 || story.Get("CHMMR_BOMB_STATE") == 2,
        // Stage 3b, decision 6: no talk with a race's ships is story, the
        // drone's (which runs the Ur-Quan's script) included: each is its
        // answerer's, under the race's dialogue lock or, for some, without
        // it (LockFreeInSpace).
        ["urquan"] = _ => false,
        // The Kohr-Ah met, the same; but once they've destroyed every race
        // (KOHR_AH_KILLED_ALL, stage 3c item 4) their talk is the game's end,
        // the Black Ur-Quan's last, shown to everyone on a story pause.
        ["blackur"] = story => story.Get("KOHR_AH_KILLED_ALL") != 0,
        // Stage 3b-1 item 7: the Spathi met in space, ordinary (decision 6);
        // Fwiffo on Pluto (stage 3c item 7) too, as a talk with a race's ship, under the Spathi's lock.
        ["spathi"] = _ => false,
        // Stage 3b-1 item 8: the Slylandro probe met in space, ordinary
        // (decision 6), as any talk with a race's ships.
        ["slyland"] = _ => false,
        // Stage 3b-2 item 2: the Spathi at home (Spathiwa's moon) and the
        // Slylandro at home (their gas giant), ordinary, as every 3b-2
        // script's is (the plan's scope): each under its race's lock (the
        // Slylandro at home with the probes, RACE_SHIP_FOR_COMM).
        ["spahome"] = _ => false,
        ["slyhome"] = _ => false,
        // Stage 3b-2 item 4: the Melnorme, met in hyperspace and at the super
        // giants, ordinary, under their lock (but the rescue-only talk, which
        // takes none: the owner's question 7; and, once they hate the players
        // for good, their talk in space: LockFreeInSpace).
        ["melnorm"] = _ => false,
        // Stage 3b-2 item 5: Tanaka (or Katana) at the Shofixti's system, and
        // the Zoq-Fot-Pik (their scout, their homeworld), ordinary, each under
        // its race's lock.
        ["shofixt"] = _ => false,
        ["zoqfot"] = _ => false,
        // Stage 3b-2 item 6: the VUX (in space, at home, Admiral ZEX at the
        // Maidens' world) and the Yehat (in space, at home), ordinary, each
        // under its race's lock but the VUX's in space; the Yehat rebels' under the Yehat's
        // (RACE_SHIP_FOR_COMM).
        ["vux"] = _ => false,
        ["yehat"] = _ => false,
        // The rebels' cavalry before the last battle is story (LastBattleTalks).
        ["rebel"] = _ => false,
        // Stage 3b-2 item 7: the Orz (in space, at home, at the Taalo
        // protector's moon) and the Pkunk (in space, at home), ordinary, each
        // under its race's lock.
        ["orz"] = _ => false,
        ["pkunk"] = _ => false,
        // Stage 3b-2 item 8: the Druuge (in space, at their trade world, at
        // the bomb's moon) and the Mycon (in space, at home, at the Sun
        // Device's world), ordinary, each under its race's lock but the
        // Mycon's in space.
        ["druuge"] = _ => false,
        ["mycon"] = _ => false,
        // Stage 3b-2 item 9: the Utwig (in space, at home, at the bomb's
        // moon) and the Supox (in space, at home), ordinary, each under its
        // own race's lock.
        ["utwig"] = _ => false,
        ["supox"] = _ => false,
        // Stage 3b-2 item 10: the Thraddash (in space, at home, at the Aqua
        // Helix's world) and the Umgah (in space, at home), ordinary, each
        // under its race's lock; the Talking Pet's under the Umgah's
        // (RACE_SHIP_FOR_COMM), though nothing in play starts it before
        // stage 3c; its pep talk before the last battle is story
        // (LastBattleTalks).
        ["thradd"] = _ => false,
        ["umgah"] = _ => false,
        ["talkpet"] = _ => false,
        // Stage 3b-2 item 11: the Arilou (in hyperspace; at home in
        // QuasiSpace since stage 3c item 9), the Syreen (at their starbase) and the
        // Chmmr (at their world and by the devices there since stage 3c item 11,
        // or a group --start-encounter brings), ordinary, each under its race's
        // lock; their bomb branch too: it rebuilds the host's flagship alone
        // (their readiness reads the host answering), and the bomb's 14 days
        // that follow are a story pause of the world's (the stage 3c plan's
        // question 9).
        ["arilou"] = _ => false,
        ["syreen"] = _ => false,
        ["chmmr"] = _ => false,
    };

    // The endgame plan's item 5 (question 3): the talks of the last battle (IN_LAST_BATTLE, comm.c's
    // RaceCommunication after the Sa-Matra's six remnants die), the Yehat rebels' cavalry and the Talking Pet's pep
    // talk, are story: two story pauses that take no lock, shown to everyone. Met anywhere else they're ordinary, as
    // their rules above say.
    private static readonly HashSet<string> LastBattleTalks = ["rebel", "talkpet"];

    /// <summary>
    /// Whether a talk with this script, in the story as it stands as it
    /// starts, is story: where it is (<paramref name="activity"/>) counts
    /// only for the last battle's talks (the endgame plan's item 5).
    /// </summary>
    public static bool IsStory(string script, StoryState story, TalkActivity activity = TalkActivity.SuperMelee) =>
        Rules.TryGetValue(script, out var rule)
            ? rule(story) || (activity == TalkActivity.InLastBattle && LastBattleTalks.Contains(script))
            : throw new KeyNotFoundException($"no rule for the {script} conversation");

    // The races whose ships, met in space, take no dialogue lock (the owner's decision of 2027-01-01,
    // docs/differences.md row 17), by their script.
    private static readonly Dictionary<string, Func<StoryState, bool>> LockFreeInSpace = new()
    {
        // Nothing a player says to these in space changes what the race does next: only which line comes next and
        // what the players have learned. (How the talk ends concerns that player alone: a fight, a peace, the
        // probe's destruct code, a guest's surrender to the Ur-Quan. The host's surrender ends the game for
        // everyone, as it did under the lock.) Their talks that do change something (the Mycon
        // tricked, Admiral ZEX, the Ilwrath's gods, the Slylandro at home) aren't with ships met in space.
        ["slyland"] = _ => true,
        ["blackur"] = _ => true,
        ["mycon"] = _ => true,
        ["vux"] = _ => true,
        ["ilwrath"] = _ => true,
        ["urquan"] = _ => true,
        // These only once they've turned on the players for good: their greeting is then the whole talk, but for the
        // Melnorme's two replies, to fight or to leave. (The Supox and the Utwig aren't here: the Ultron makes them
        // forgive.)
        ["druuge"] = story => story.Get("DRUUGE_MANNER") != 0 || story.Get("ATTACKED_DRUUGE") != 0,
        ["melnorm"] = story => story.Get("MELNORME_ANGER") == 3,
        ["orz"] = story => story.Get("ORZ_MANNER") == 2,
        ["pkunk"] = story => story.Get("PKUNK_MANNER") == 2,
        ["thradd"] = story => story.Get("AQUA_HELIX") != 0,
        ["umgah"] = story => story.Get("UMGAH_HOSTILE") != 0,
        ["zoqfot"] = story => story.Get("ZOQFOT_HOSTILE") != 0,
        ["arilou"] = story => story.Get("ARILOU_MANNER") == 2,
        // Nor while Fwiffo may still be found: any Spathi talk is his while FOUND_PLUTO_SPATHI is 1.
        ["spathi"] = story => story.Get("SPATHI_MANNER") == 2 && story.Get("FOUND_PLUTO_SPATHI") > 1,
    };

    /// <summary>
    /// Whether a talk with this script, with a ship met in space and in the
    /// story as it stands, takes no dialogue lock and doesn't wait for one:
    /// several players can be in such talks with one race at once. A talk at
    /// a race's world or by a device always takes the lock.
    /// </summary>
    public static bool IsLockFreeInSpace(string script, StoryState story) =>
        LockFreeInSpace.TryGetValue(script, out var rule) && rule(story);

    /// <summary>The scripts with a rule.</summary>
    public static IReadOnlyCollection<string> Scripts => Rules.Keys;
}
