// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Comm;
using Crateris.Core.Data;
using Crateris.Core.Hyperspace;
using Crateris.Core.Systems;
using Crateris.Core.World;

namespace Crateris.Core.Tests;

/// <summary>
/// The talks with ships met in space that take no dialogue lock (the
/// owner's decision of 2027-01-01, docs/differences.md row 17): the races
/// whose talk there changes nothing (<see cref="TalkRules.IsLockFreeInSpace"/>),
/// and those that have turned on the players for good; the lock kept
/// everywhere else, with the players told again at intervals who's talking.
/// </summary>
[Trait("Topic", "world")]
public class LockFreeTalkTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly ConversationScripts Scripts = ConversationScripts.Load(DataDir);

    private const int UrQuanStar = 311, SolStar = 82;

    private static GameWorld NewGame(params string[] guests)
    {
        var world = SystemGroupTests.NewWorld();
        foreach (var g in guests)
        {
            Assert.Equal(JoinResult.Joined, world.Join(g, g));
            world.UndockShown(g);
        }
        world.TalkLibrary = UrquanMeetingTests.Library.Value;
        world.DialogueLocks = DialogueLocks.Load(DataDir);
        world.BattleKit = WorldBattleTests.Kit();
        world.EncounterRaces = world.Story!.Rules.Races.ToHashSet();
        world.Story.Set("STARBASE_AVAILABLE", 1);
        world.Story.Set("SLYLANDRO_MULTIPLIER", 0);
        world.Clock.FramesIntoDay = -100000;   // no day meanwhile
        world.Clock.FramesIntoRoll = -100000;   // nor roll
        return world;
    }

    // Each player in hyperspace, 600 units apart, away from any star.
    private static void InHyperspace(GameWorld world)
    {
        short x = 5800;
        foreach (var p in world.Players)
        {
            world.PutInHyperspace(p.Id);
            p.Ship.Flight.PlaceAtUniverse(x, 6100);
            p.Ship.Flight.Stop();
            p.Ship.Flight.StarJustLeft = null;
            x += 600;
        }
    }

    private static void Frames(GameWorld world, int frames)
    {
        for (int i = 0; i < frames; ++i)
        {
            foreach (var p in world.Players.Where(p => p.Present))
                world.SubmitInput(p.Id, world.Frame + 1, ShipInput.None);
            world.Step();
        }
    }

    private static Meeting Meet(GameWorld world, string id)
    {
        for (int i = 0; i < 300 && world.MeetingOf(id) is not { Step: not MeetingStep.Spin }; ++i)
            Frames(world, 1);
        return world.MeetingOf(id) ?? throw new Xunit.Sdk.XunitException($"{id} met nothing");
    }

    private static void Hail(GameWorld world, Meeting m)
    {
        if (m.Step == MeetingStep.Encounter)
            Assert.True(world.EncounterChoice(m.Player.Id, EncounterAction.Hail));
    }

    private static void Choose(GameWorld world, Meeting m, string phrase)
    {
        int n = Scripts[m.Talk!.Script.Phrases.Name].PhraseNumber(phrase);
        int i = m.Talk.Replies.ToList().FindIndex(r => r.Phrase == n);
        Assert.True(i >= 0, $"{phrase} isn't offered");
        Assert.True(world.ChooseReply(m.Player.Id, i, m.Round));
    }

    private static int Said(Meeting m, string phrase) =>
        m.Talk!.Events.OfType<LineQueued>().Count(l => l.Phrase == Scripts[m.Talk.Script.Phrases.Name].PhraseNumber(phrase));

    private static List<string> Told(GameWorld world, string id) =>
        world.TakeNotices().Where(n => n.PlayerId == id && n.Event == NoticeEvent.Talking).Select(n => n.Text).ToList();

    private static void Set(GameWorld world, string fields)
    {
        foreach (var f in fields.Split(',', StringSplitOptions.RemoveEmptyEntries))
            world.Story!.Set(f.Split('=')[0], int.Parse(f.Split('=')[1]));
    }

    [ContentTheory]
    // Nothing said to them in space changes anything.
    [InlineData("SLYLANDRO_SHIP", "")]
    [InlineData("BLACK_URQUAN_SHIP", "")]
    [InlineData("MYCON_SHIP", "")]
    [InlineData("VUX_SHIP", "")]
    [InlineData("ILWRATH_SHIP", "")]
    [InlineData("URQUAN_SHIP", "")]
    // Hostile for good.
    [InlineData("DRUUGE_SHIP", "DRUUGE_MANNER=1")]
    [InlineData("DRUUGE_SHIP", "ATTACKED_DRUUGE=1")]
    [InlineData("ORZ_SHIP", "ORZ_MANNER=2")]
    [InlineData("PKUNK_SHIP", "PKUNK_MANNER=2")]
    [InlineData("THRADDASH_SHIP", "AQUA_HELIX=1")]
    [InlineData("UMGAH_SHIP", "UMGAH_HOSTILE=1")]
    [InlineData("ZOQFOTPIK_SHIP", "ZOQFOT_HOSTILE=1")]
    [InlineData("ARILOU_SHIP", "ARILOU_MANNER=2,MET_ARILOU=1")]
    [InlineData("SPATHI_SHIP", "SPATHI_MANNER=2,FOUND_PLUTO_SPATHI=2")]
    [InlineData("MELNORME_SHIP", "MET_MELNORME=1,MELNORME_ANGER=3")]
    public void TwoPlayersMeetTheRaceInSpaceAtOnceWithoutItsLock(string race, string fields)
    {
        var world = NewGame("g");
        Set(world, fields);
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", race);
        var h = Meet(world, "h");
        world.TakeNotices();
        MeetingTests.GroupBy(world, "g", race);
        var g = Meet(world, "g");
        Assert.Same(h, world.MeetingOf("h"));
        Assert.Equal((h.Race, h.Conversation), (g.Race, g.Conversation));
        Assert.NotSame(h.Encounter, g.Encounter);
        Assert.NotNull(g.Conversation);
        Assert.Null(world.DialogueLocks!.Holder(g.Conversation!));
        Assert.Empty(Told(world, "g"));
        // Both hail: two talks side by side, each its own; where the race is hostile for good the greeting is
        // all, but for the Melnorme's two replies (to fight or to leave).
        Hail(world, h);
        Hail(world, g);
        Assert.NotSame(h.Talk, g.Talk);
        foreach (var m in new[] { h, g })
        {
            Assert.NotEmpty(m.Talk!.Events.OfType<LineQueued>());
            Assert.Equal(fields != "" && race != "MELNORME_SHIP", m.Talk.Ended);
        }
    }

    [ContentTheory]
    [InlineData("DRUUGE_SHIP", "")]
    [InlineData("ORZ_SHIP", "ORZ_MANNER=1")]
    [InlineData("PKUNK_SHIP", "PKUNK_MANNER=1")]
    [InlineData("THRADDASH_SHIP", "")]
    [InlineData("UMGAH_SHIP", "")]
    [InlineData("ZOQFOTPIK_SHIP", "")]
    [InlineData("ARILOU_SHIP", "ARILOU_MANNER=1")]
    [InlineData("SPATHI_SHIP", "SPATHI_MANNER=1,FOUND_PLUTO_SPATHI=2")]
    [InlineData("SPATHI_SHIP", "SPATHI_MANNER=2")]   // Fwiffo is still to be found
    [InlineData("SPATHI_SHIP", "SPATHI_MANNER=2,FOUND_PLUTO_SPATHI=1")]   // his talk is still to come
    [InlineData("SUPOX_SHIP", "SUPOX_HOSTILE=1")]   // the Ultron makes them forgive
    [InlineData("UTWIG_SHIP", "UTWIG_HOSTILE=1")]
    [InlineData("MELNORME_SHIP", "MET_MELNORME=1,MELNORME_ANGER=2")]   // an apology may still be taken
    [InlineData("YEHAT_SHIP", "YEHAT_CIVIL_WAR=1")]
    public void AnyOtherRaceIsStillMetByOnePlayerAtATime(string race, string fields)
    {
        var world = NewGame("g");
        Set(world, fields);
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", race);
        var h = Meet(world, "h");
        Assert.Equal("h", world.DialogueLocks!.Holder(h.Conversation!));
        world.TakeNotices();
        var passing = MeetingTests.GroupBy(world, "g", race, dx: 0);
        Frames(world, 30);
        Assert.Null(world.MeetingOf("g"));
        Assert.Null(passing.MeetingPlayer);
        Assert.Single(Told(world, "g"));
    }

    [ContentFact]
    public void TheRaceCanBeMetInSpaceWhileAnotherPlayerTalksAtItsWorldAndTheWorldWhileAnotherMeetsItInSpace()
    {
        foreach (bool worldFirst in new[] { true, false })
        {
            var world = NewGame("g");
            InHyperspace(world);
            int home = world.Systems!.Map.Stars.Single(s => s.Special == "ILWRATH_DEFINED").Number;
            if (worldFirst)
                world.PutInOrbit("g", home, 0);
            MeetingTests.GroupBy(world, "h", "ILWRATH_SHIP");
            var h = Meet(world, "h");
            if (!worldFirst)
                world.PutInOrbit("g", home, 0);
            var g = world.MeetingOf("g")!;
            Assert.Equal(1 << 7, g.Talk!.Get("GLOBAL_FLAGS_AND_DATA"));
            Assert.Equal(0, h.Talk!.Get("GLOBAL_FLAGS_AND_DATA"));
            // The homeworld's talk has the lock, and keeps it as the talk in space ends.
            Assert.Equal("g", world.DialogueLocks!.Holder("ILWRATH_CONVERSATION"));
            Assert.True(world.EncounterChoice("h", EncounterAction.Attack));
            Assert.Equal(MeetingStep.Battle, h.Step);
            Assert.Equal("g", world.DialogueLocks.Holder("ILWRATH_CONVERSATION"));
        }
    }

    [ContentFact]
    public void TheIlwrathArentMetWhileTheirTalkIsStory()
    {
        var world = NewGame("g");
        int ilwrath = world.Story!.Rules.RaceIndex("ILWRATH_SHIP");
        Assert.True(world.MayMeetGroup(world.Find("g")!, ilwrath));
        world.Story.Set("PROBE_ILWRATH_ENCOUNTER", 1);   // the opening's Ilwrath at Earth
        Assert.True(world.LockFree(ilwrath));
        Assert.False(world.MayMeetGroup(world.Find("g")!, ilwrath));
    }

    [ContentFact]
    public void TheOpeningsVisitWaitsWhileAnotherPlayerTalksToTheIlwrathInSpace()
    {
        // The opening may bring the Ilwrath's own ship, whose talk every Ilwrath talk would become: it waits for
        // one without the lock as for one with it (DialogueLockTests).
        var world = NewGame("g");
        world.Story!.Set("STARBASE_AVAILABLE", 0);
        InHyperspace(world);
        MeetingTests.GroupBy(world, "g", "ILWRATH_SHIP");
        var m = Meet(world, "g");
        Assert.Null(world.DialogueLocks!.Holder("ILWRATH_CONVERSATION"));
        world.PutInOrbit("h", SolStar, 2, 1);
        world.Host.Ship.Ip!.ReturnFromOrbit();
        world.VisitStarbase(world.Host);
        Assert.Null(world.Visit);
        Assert.True(world.EncounterChoice("g", EncounterAction.Attack));
        Assert.Equal(MeetingStep.Battle, m.Step);
        world.VisitStarbase(world.Host);
        Assert.NotNull(world.Visit);
    }

    [ContentFact]
    public void TwoPlayersTouchingGroupsOfOneRaceInOneFrameOfASystemBothMeetThem()
    {
        var world = NewGame("g");
        world.PutInSystem("h", UrQuanStar);
        world.PutInSystem("g", UrQuanStar);
        Frames(world, 1);
        var d = world.SystemGroups!.Systems[UrQuanStar];
        var groups = d.Groups.Where(x => x.SysLoc == 0).Take(2).ToList();
        Assert.Equal(groups[0].Race, groups[1].Race);
        world.Host.Ship.Ip = SystemGroupTests.FlightAt(world.Systems![UrQuanStar], groups[0].LocX, groups[0].LocY);
        world.Find("g")!.Ship.Ip = SystemGroupTests.FlightAt(world.Systems[UrQuanStar], groups[1].LocX, groups[1].LocY);
        world.TakeNotices();
        Frames(world, 2);
        Assert.Equal(2, world.SystemMeetings.Count);
        Assert.Equal(world.SystemMeetings[0].Frame, world.SystemMeetings[1].Frame);
        var (h, g) = (world.MeetingOf("h")!, world.MeetingOf("g")!);
        Assert.NotSame(h.Group, g.Group);
        Assert.Equal((MeetingStep.Encounter, MeetingStep.Encounter), (h.Step, g.Step));
        Assert.Empty(Told(world, "g"));
        // One talk over, the other goes on.
        Assert.True(world.EncounterChoice("h", EncounterAction.Attack));
        Assert.Equal((MeetingStep.Battle, MeetingStep.Encounter), (h.Step, g.Step));
        Frames(world, 5);
        Assert.Same(g, world.MeetingOf("g"));
    }

    [ContentFact]
    public void AShipOverTheGroupAnotherPlayerIsMeetingIsToldWhosTalkingToItThoughNoLockIsTaken()
    {
        // Two players talk to the Ur-Quan: the one over whose group the third flies is named, in a system and in
        // hyperspace, and once their talk is over no one is.
        var world = NewGame("g", "k");
        world.PutInSystem("h", UrQuanStar);
        world.PutInSystem("k", UrQuanStar);
        world.PutInHyperspace("g");
        world.Find("g")!.Ship.Flight.PlaceAtUniverse(5800, 6100);
        world.Find("g")!.Ship.Flight.Stop();
        world.Find("g")!.Ship.Flight.StarJustLeft = null;
        MeetingTests.GroupBy(world, "g", "URQUAN_SHIP");
        Meet(world, "g");
        Frames(world, 1);
        var d = world.SystemGroups!.Systems[UrQuanStar];
        var target = d.Groups.First(x => x.SysLoc == 0);
        world.Host.Ship.Ip = SystemGroupTests.FlightAt(world.Systems![UrQuanStar], target.LocX, target.LocY);
        Meet(world, "h");
        var met = world.MeetingOf("h")!.Group!;
        foreach (var other in d.Groups.Where(x => x != met))
            (other.LocX, other.LocY) = (-4900, -4900);   // out of the way
        d.Elements = null;
        world.TakeNotices();
        world.Find("k")!.Ship.Ip = SystemGroupTests.FlightAt(world.Systems[UrQuanStar], met.LocX, met.LocY);
        Frames(world, 10);
        Assert.Equal(new[] { "Host is talking to the Ur-Quan." }, Told(world, "k"));
        // In hyperspace, over the guest's.
        var e = world.MeetingOf("g")!.Encounter!;
        world.PutInHyperspace("k");
        Frames(world, world.Find("k")!.Ship.AppearFrames + 1);
        var f = world.Find("k")!.Ship.Flight;
        f.PlaceAtUniverse(e.LocX, e.LocY);
        f.Stop();
        f.StarJustLeft = null;
        world.TakeNotices();
        Frames(world, 3);
        Assert.Equal(new[] { "g is talking to the Ur-Quan." }, Told(world, "k"));
    }

    [ContentFact]
    public void APlayerIsToldAgainWhosTalkingAsGroupsGoOnPassingThroughThem()
    {
        var world = NewGame("g");
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", "THRADDASH_SHIP");
        Meet(world, "h");
        world.TakeNotices();
        // A new group over them every second, flying on through them.
        HyperEncounter? passing = null;
        void Pass()
        {
            if (world.Frame % GameClock.FramesPerSecond == 0)
            {
                if (passing is not null)
                    world.Encounters!.List.Remove(passing);
                passing = MeetingTests.GroupBy(world, "g", "THRADDASH_SHIP", dx: 0);
            }
            Frames(world, 1);
        }
        long first = -1, second = -1;
        for (int i = 0; i < 3 * GameWorld.TalkingToldAgainFrames && second < 0; ++i)
        {
            Pass();
            foreach (string text in Told(world, "g"))
            {
                Assert.Equal("Host is talking to the Thraddash.", text);
                if (first < 0)
                    first = world.Frame;
                else
                    second = world.Frame;
            }
        }
        Assert.True(first >= 0 && second >= 0, $"told at {first} and {second}");
        Assert.InRange(second - first, GameWorld.TalkingToldAgainFrames, GameWorld.TalkingToldAgainFrames + 2 * GameClock.FramesPerSecond);
        Assert.Equal(240, GameWorld.TalkingToldAgainFrames);   // 10 s
        // None passing, they aren't told.
        world.Encounters!.List.Remove(passing!);
        Frames(world, 2 * GameWorld.TalkingToldAgainFrames);
        Assert.Empty(Told(world, "g"));
    }

    [ContentFact]
    public void TwoPlayersMakingTheVuxTheLastApologyAtOnceAreBothAnswered()
    {
        var world = NewGame("g");
        world.Story!.Set("VUX_STACK_1", 13);
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", "VUX_SHIP");
        MeetingTests.GroupBy(world, "g", "VUX_SHIP");
        var (h, g) = (Meet(world, "h"), Meet(world, "g"));
        Hail(world, h);
        Hail(world, g);
        Choose(world, h, "apology_10");
        Assert.Equal((1, 14), (Said(h, "TRUTH"), world.Story.Get("VUX_STACK_1")));
        Choose(world, g, "apology_10");
        Assert.Equal((1, 14), (Said(g, "TRUTH"), world.Story.Get("VUX_STACK_1")));
        Assert.Equal((Segue.Hostile, Segue.Hostile), (h.Talk!.Segue, g.Talk!.Segue));
    }

    [ContentTheory]
    // Each reply that counts how far the players have got, offered at the count before its own. (The Kohr-Ah's third
    // sets the highest count there is, so it can't lower it.)
    [InlineData("VUX_SHIP", "VUX_STACK_1", 0, 14, "why_so_mean")]
    [InlineData("VUX_SHIP", "VUX_STACK_1", 1, 14, "deeper_reason")]
    [InlineData("VUX_SHIP", "VUX_STACK_1", 2, 14, "if_we_apologize")]
    [InlineData("VUX_SHIP", "VUX_STACK_1", 3, 14, "try_any_way")]
    [InlineData("BLACK_URQUAN_SHIP", "KOHR_AH_INFO", 0, 3, "what_are_you_hovering_over")]
    [InlineData("BLACK_URQUAN_SHIP", "KOHR_AH_INFO", 1, 3, "you_sure_are_creepy")]
    public void AReplyOfferedBeforeAnotherPlayerWentFurtherTakesNoProgressBack(string race, string field, int offeredAt,
        int further, string reply)
    {
        // The guest chooses a reply that another player's talk has since moved on from (review rounds 1 and 2).
        var world = NewGame("g");
        world.Story!.Set(field, offeredAt);
        InHyperspace(world);
        MeetingTests.GroupBy(world, "g", race);
        var g = Meet(world, "g");
        Hail(world, g);
        world.Story.Set(field, further);
        int lines = g.Talk!.Events.OfType<LineQueued>().Count();
        Choose(world, g, reply);
        Assert.Equal(lines + 1, g.Talk.Events.OfType<LineQueued>().Count());
        Assert.Equal(further, world.Story.Get(field));
    }

    [ContentFact]
    public void TheMelnormeWhoHateThePlayersAreFoughtByOneAndLeftByAnotherAtOnce()
    {
        var world = NewGame("g");
        Set(world, "MET_MELNORME=1,MELNORME_ANGER=3");
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", "MELNORME_SHIP");
        MeetingTests.GroupBy(world, "g", "MELNORME_SHIP");
        var (h, g) = (Meet(world, "h"), Meet(world, "g"));
        Hail(world, h);
        Hail(world, g);
        Choose(world, h, "well_if_thats_the_way_you_feel");
        Choose(world, g, "you_hate_us_so_we_go_away");
        Assert.Equal((1, 1), (Said(h, "WE_FIGHT_AGAIN"), Said(g, "HATE_YOU_GOODBYE")));
        Assert.Equal((Segue.Hostile, Segue.Peace), (h.Talk!.Segue, g.Talk!.Segue));
        Assert.Equal(3, world.Story!.Get("MELNORME_ANGER"));
    }

    [ContentFact]
    public void APlayerLeavingATalkWithoutTheLockLeavesTheOthersAsItIs()
    {
        var world = NewGame("g");
        InHyperspace(world);
        MeetingTests.GroupBy(world, "h", "ILWRATH_SHIP");
        var e = MeetingTests.GroupBy(world, "g", "ILWRATH_SHIP");
        var (h, g) = (Meet(world, "h"), Meet(world, "g"));
        Hail(world, h);
        Hail(world, g);
        // A save meanwhile has both groups and neither meeting.
        var saved = HostSave.FromJson(HostSave.ToJson(world), world.Systems!, TestContent.Shapes);
        Assert.Equal(2, saved.Encounters!.List.Count);
        Assert.All(saved.Players, p => Assert.Null(p.Ship.Meeting));
        world.Leave("g");
        Assert.Null(world.MeetingOf("g"));
        Assert.Null(e.MeetingPlayer);
        Assert.Same(h, world.MeetingOf("h"));
        Choose(world, h, "bye_space");
        Assert.Equal(1, Said(h, "GOODBYE_AND_DIE_SPACE"));
    }
}
