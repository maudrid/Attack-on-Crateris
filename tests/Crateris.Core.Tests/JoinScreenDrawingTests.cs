// Attack on Crateris
// Copyright (C) 2026 Attack on Crateris contributors.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.

using Crateris.Core.Content;
using Crateris.Core.Net;
using Crateris.Core.Session;
using Crateris.Core.World;
using Crateris.Presentation;

namespace Crateris.Core.Tests;

/// <summary>
/// The join screen's drawing (stage 6a item 6), as UQM draws its netplay
/// connect dialog (cnctdlg.c): the box, the lines' places, fonts, words
/// (UQM's game strings) and colours, a text entry typed in with its lit
/// box and cursor; a text too long for its line; and the host screen.
/// </summary>
[Trait("Topic", "content")]
public class JoinScreenDrawingTests
{
    private static JoinScreenDrawing Drawing() => TestContent.With(p =>
    {
        var strings = GameStrings.Load(p);
        return new JoinScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon"), i => strings[i]);
    });

    private static string Words(DrawnText d) => string.Concat(d.Layout.Glyphs.Select(g => char.ConvertFromUtf32(g.Glyph.Char)));

    [ContentFact]
    public void UqmsWordsAreItsNetplayDialogsGameStringsButTheNameLine()
    {
        var d = Drawing();
        Assert.Equal(new[] { JoinScreen.HostLabel, JoinScreen.PortLabel, JoinScreen.NameLabel, JoinScreen.ConnectLabel, JoinScreen.CancelLabel },
            JoinScreen.Widgets.Select(d.Label));
        // Without the strings, the model's copies of them.
        var bare = new JoinScreenDrawing(d.Player, d.StarCon);
        Assert.Equal(JoinScreen.Widgets.Select(JoinScreen.Label), JoinScreen.Widgets.Select(bare.Label));
    }

    [ContentFact]
    public void TheDialogIsTheShadowedBoxInTheMiddleItsLinesSixteenApartTheFocusLit()
    {
        var d = Drawing();
        var s = new JoinScreen("10.0.0.2", "24642", "Ann");
        var dialog = d.Dialog(s);
        Assert.Equal(OrbitScreenText.ShadowedBox(30, 65, 260, 110, OrbitScreenText.ShadowBoxBackground, OrbitScreenText.ShadowBoxDark,
            OrbitScreenText.ShadowBoxMedium), dialog.Rects);
        // Three text entries (a category and a text each), then two buttons.
        Assert.Equal(8, dialog.Texts.Count);
        int Baseline(DrawnText t) => t.Layout.Glyphs.Max(g => g.Y);
        var host = dialog.Texts[0];
        Assert.Equal((d.Player, 40, 83), (host.Font, host.Layout.Glyphs.Min(g => g.X), Baseline(host)));
        Assert.Equal(OrbitScreenText.ConfirmHighlight, host.Color);   // the focus
        Assert.Equal("Code or address", Words(host));
        var value = dialog.Texts[1];
        Assert.Equal(("10.0.0.2", d.Player, OrbitScreenText.ConfirmHighlight), (Words(value), value.Font, value.Color));
        Assert.InRange(value.Layout.X + value.Layout.Width / 2, 159, 161);   // centred at 160
        var port = dialog.Texts[2];
        Assert.Equal((OrbitScreenText.ConfirmText, 99), (port.Color, Baseline(port)));
        Assert.Equal("24642", Words(dialog.Texts[3]));
        Assert.Equal(115, Baseline(dialog.Texts[4]));
        var connect = dialog.Texts[6];
        Assert.Equal((d.StarCon, 131, OrbitScreenText.ConfirmText), (connect.Font, Baseline(connect), connect.Color));
        Assert.Equal("CONNECT TO REMOTE HOST", Words(connect).ToUpperInvariant());
        Assert.InRange(connect.Layout.X + connect.Layout.Width / 2, 159, 161);
        Assert.Equal(147, Baseline(dialog.Texts[7]));
        // The focus moved: the button lit, the Host line not.
        s.Press(TextKey.Up);
        var moved = d.Dialog(s);
        Assert.Equal((OrbitScreenText.ConfirmText, OrbitScreenText.ConfirmHighlight), (moved.Texts[0].Color, moved.Texts[^1].Color));
        // An empty line draws only its category.
        Assert.Equal(7, d.Dialog(new JoinScreen("", "24642", "Ann")).Texts.Count);
    }

    [ContentFact]
    public void ALineTypedInIsMcdDrawTextEntrysLitBoxWithTheTextAtNinetyInAndAWhiteCursor()
    {
        var d = Drawing();
        var s = new JoinScreen("10.0.0.2", "24642", "Ann");
        s.Press(TextKey.Select);
        var dialog = d.Dialog(s);
        int lead = d.Player.Leading;
        var box = dialog.Rects[^2];
        Assert.Equal(new DrawnRect(129, 83 - lead + 2, 260 - 129 - 10, lead + 2, OrbitScreenText.ConfirmHighlight), box);
        var text = dialog.Texts[1];
        Assert.Equal(("10.0.0.2", 130, OrbitScreenText.ConfirmText), (Words(text), text.Layout.Glyphs.Min(g => g.X), text.Color));
        // The cursor at the text's end: a line a pixel wide, the text's advances (its width, the last spacing off) on
        // from the box's left, and a pixel in.
        var cursor = dialog.Rects[^1];
        var (_, width, _, _, _, _) = d.Player.TextRectDeltas("10.0.0.2");
        Assert.Equal(new DrawnRect(129 + width + 1, box.Y + 1, 1, box.Height - 2, JoinScreenDrawing.Cursor), cursor);
        // Mid-line, a pixel back from the character's start.
        s.Press(TextKey.Home);
        Assert.Equal(new DrawnRect(129 - 1 + 1, box.Y + 1, 1, box.Height - 2, JoinScreenDrawing.Cursor), d.Dialog(s).Rects[^1]);
        s.Press(TextKey.Right);
        var (_, _, _, _, _, deltas) = d.Player.TextRectDeltas("10.0.0.2");
        Assert.Equal(129 + deltas[0] - 1 + 1, d.Dialog(s).Rects[^1].X);
    }

    [ContentFact]
    public void ATextTooLongForItsLineScrollsWithTheCursorAndOtherwiseShowsItsStart()
    {
        var d = Drawing();
        const string code = "K7M 2QX@a.long.name.of.a.lobby.service.example.org/and/a/path";
        var s = new JoinScreen(code, "24642", "Ann");
        var value = d.Dialog(s).Texts[1];
        Assert.StartsWith("K7M 2QX@a.long", Words(value));
        Assert.EndsWith("...", Words(value));
        Assert.True(value.Layout.Glyphs.Min(g => g.X) >= 130 && value.Layout.X + value.Layout.Width <= 280);
        s.Press(TextKey.Select);
        var typed = d.Dialog(s);
        Assert.EndsWith("/and/a/path", Words(typed.Texts[1]));
        var (box, cursor) = (typed.Rects[^2], typed.Rects[^1]);
        Assert.InRange(cursor.X, box.X + box.Width / 2, box.X + box.Width - 1);
        s.Press(TextKey.Home);
        typed = d.Dialog(s);
        Assert.StartsWith("K7M 2QX@a.long", Words(typed.Texts[1]));
        Assert.Equal(box.X, typed.Rects[^1].X);
        for (int i = 0; i <= code.Length; i++, s.Press(TextKey.Right))
        {
            typed = d.Dialog(s);
            var text = typed.Texts[1].Layout;
            Assert.True(text.X + text.Width <= box.X + box.Width && typed.Rects[^1].X >= box.X && typed.Rects[^1].X < box.X + box.Width, $"at {i}");
        }
    }

    [ContentFact]
    public void AQuestionIsAPopupWithItsAnswersUnderIt()
    {
        var d = TestContent.With(p => new MainMenuDrawing(UqmFont.Load(p, "font.starcon"), UqmFont.Load(p, "font.tiny")));
        var asked = d.Question("Go on?", yesLit: false);
        var box = asked.Rects[^1];
        var (yes, no) = (asked.Texts[^2], asked.Texts[^1]);
        Assert.Equal(("Yes", OrbitScreenText.ConfirmText, "No", OrbitScreenText.ConfirmHighlight), (Words(yes), yes.Color, Words(no), no.Color));
        foreach (var t in asked.Texts.Where(t => t.Layout.Glyphs.Count > 0))
            Assert.True(t.Layout.X >= box.X && t.Layout.X + t.Layout.Width <= box.X + box.Width && t.Layout.Glyphs.Max(g => g.Y) < box.Y + box.Height);
        Assert.Equal(OrbitScreenText.ConfirmHighlight, d.Question("Go on?", yesLit: true).Texts[^2].Color);
    }

    [ContentFact]
    public void TheHostScreensLinesAreInItsBoxHoweverLongTheCode()
    {
        var d = TestContent.With(p => new HostScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")));
        foreach (string service in new[] { "lobby.example.org", "http://" + new string('w', 60) + ".example/" + new string('w', LobbyAddress.MostChars - 69) })
        {
            var s = new HostScreen(24642, null, new[] { "192.168.1.5", "10.0.0.7", "2001:db8:1234:5678:9abc:def0:1234:5678" }, upnp: true, new LobbyUse(LobbyAddress.TryParse(service)));
            s.CodeIs(LobbyState.Open, "K7M2QX", null, true);
            s.UpnpAnswered(UpnpState.Opened, "100.64.0.1");
            int said = d.Dialog(s).Texts.Count;
            s.Seats = () => "It's for up to 3 players: /set players changes it.";
            Assert.InRange(d.Dialog(s).Texts.Count, said, said + 1);   // nothing else left out for it
            var drawn = d.Dialog(s);
            var box = drawn.Rects[^1];
            Assert.True(box.Y >= 0 && box.Y + box.Height <= 240, $"{box}");
            Assert.All(drawn.Texts, t => Assert.True(t.Layout.X >= box.X && t.Layout.X + t.Layout.Width <= box.X + box.Width - 5
                                                     && t.Layout.Y >= box.Y && t.Layout.Y + t.Layout.Height <= box.Y + box.Height, $"{Words(t)}: {t.Layout}"));
            Assert.Contains("HOSTING YOUR GAME", drawn.Texts.Select(Words));
            Assert.Equal(OrbitScreenText.ConfirmHighlight, Assert.Single(drawn.Texts, t => Words(t) == "PLAY").Color);
            Assert.Equal($"K7M 2QX@{service}".Replace(" ", ""), string.Concat(drawn.Texts.Where(t => t.Color == MainMenuDrawing.White).Select(Words)).Replace(" ", ""));
        }
    }

    [ContentFact]
    public void ThePasswordIsDrawnInFullOnlyWhileItsLineIsLit()
    {
        var d = TestContent.With(p => new HostScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")));
        var door = new HostDoor();
        door.Lock(new string('w', GamePassword.MostBytes));
        var s = new HostScreen(24642, null, new[] { "192.168.1.5" }, upnp: false, door: door, again: true);
        s.Reopen();
        string[] Said() => d.Dialog(s).Texts.Select(Words).ToArray();
        Assert.Contains(HostScreen.Stars, Said());
        Assert.Contains("BACK TO THE GAME", Said());
        void Inside()
        {
            var drawn = d.Dialog(s);
            Assert.All(drawn.Texts, t => Assert.True(t.Layout.X + t.Layout.Width <= (UqmCanvas.ScreenWidth + HostScreenDrawing.Width) / 2 - 5, $"{Words(t)}: {t.Layout}"));
            Assert.All(drawn.Rects.TakeLast(s.Entry is null ? 0 : 2), r => Assert.True(r.X + r.Width <= (UqmCanvas.ScreenWidth + HostScreenDrawing.Width) / 2 + 1, $"{r}"));
        }
        s.Press(TextKey.Up);
        Assert.Contains(Said(), t => t.StartsWith("www", StringComparison.Ordinal));
        Inside();
        int rects = d.Dialog(s).Rects.Count;
        s.Press(TextKey.Select);
        Assert.Equal(rects + 2, d.Dialog(s).Rects.Count);   // the lit box and the cursor
        Inside();
    }

    [ContentFact]
    public void AdvertiseAndTheNameAskedForAreLinesOfTheHostScreen()
    {
        var d = TestContent.With(p => new HostScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")));
        var s = new HostScreen(24642, null, new[] { "192.168.1.5", "10.0.0.7", "2001:db8:1234:5678:9abc:def0:1234:5678" }, upnp: true,
            new LobbyUse(LobbyAddress.TryParse("lobby.example.org")), nameless: true);
        s.CodeIs(LobbyState.Open, "K7M2QX", null, true);
        s.UpnpAnswered(UpnpState.Opened, "100.64.0.1");
        string[] Said() => d.Dialog(s).Texts.Select(Words).ToArray();
        void Inside()
        {
            var drawn = d.Dialog(s);
            int top = drawn.Rects.Max(r => r.Height == drawn.Rects.Max(o => o.Height) ? r.Y : 0), bottom = drawn.Rects.Max(r => r.Y + r.Height);
            Assert.True(top >= 0 && bottom <= 240, $"{top} to {bottom}");
            Assert.All(drawn.Texts, t => Assert.True(t.Layout.X + t.Layout.Width <= (UqmCanvas.ScreenWidth + HostScreenDrawing.Width) / 2 - 5
                                                     && t.Layout.Y + t.Layout.Height <= bottom, $"{Words(t)}: {t.Layout}"));
        }
        Assert.Contains("[No]  Yes", Said());
        Assert.DoesNotContain(HostScreen.NameLabel, Said());
        s.Press(TextKey.Down);
        s.Press(TextKey.Right);
        Assert.Contains("No  [Yes]", Said());
        Assert.Contains(HostScreen.NameLabel, Said());
        Inside();
        s.Press(null, new string('w', 32));
        Inside();
        s.Press(TextKey.Select);
        Assert.Contains(Said(), t => t.StartsWith("www", StringComparison.Ordinal));
        Inside();
    }

    [ContentFact]
    public void TheGamesPasswordHasItsOwnBox()
    {
        var d = TestContent.With(p => new JoinScreenDrawing(UqmFont.Load(p, "font.player"), UqmFont.Load(p, "font.starcon")));
        var s = new JoinScreen("127.0.0.1", "7", "Ann");
        for (int i = 0; i < 3; ++i)
            s.Press(TextKey.Down);
        s.Press(TextKey.Select);
        s.AskPassword("Wrong password.");
        s.Press(null, new string('w', GamePassword.MostBytes));
        var drawn = d.PasswordBox(s);
        Assert.Equal(new[] { "Wrong password.", "Password", JoinScreen.PasswordHint }, drawn.Texts.Take(3).Select(Words));
        Assert.All(drawn.Texts, t => Assert.True(t.Layout.X >= JoinScreenDrawing.BoxX && t.Layout.X + t.Layout.Width <= JoinScreenDrawing.BoxX + JoinScreenDrawing.Width - 5, $"{Words(t)}: {t.Layout}"));
    }
}
