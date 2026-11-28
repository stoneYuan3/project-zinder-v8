using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// First-entry tutorials (GDD II.L). Keyboard only; arrows flash to show the key; each ends with one judgment made
/// without help. They award no Flesh, Chaos or archives and leave no state behind (the view is reset afterwards).
/// </summary>
public static class Tutorials
{
    static GameRoot G => GameRoot.I;

    public static async Task Run(GameplayView v, LevelDef level, StaffLevels staff, bool assist)
    {
        v.BeginTutorial(level, staff);
        try
        {
            await v.TutIntro();
            switch (level.Number)
            {
                case 1: await Level1(v, level, assist); break;
                case 2: await Level2(v, level); break;
                default: await Level3(v, level); break;
            }
            v.TutSay("", G.T("tut.done"));
            await v.TutWaitContinue();
        }
        finally
        {
            v.EndTutorial();
        }
    }

    /// <summary>Keyboard hint shown right after the instruction (every step has one, GDD II.L: teach with the keyboard).</summary>
    static string H(string key) => G.T("tut.hint." + key);
    static string DirHint(SwipeDir d) => H(d switch { SwipeDir.Left => "left", SwipeDir.Up => "up", _ => "right" });

    static CardSpec Eyes(LevelDef l, int look, params int[] pupils) =>
        CardSpec.Custom(l, look, Enumerable.Range(0, 4).Select(s => new ItemPlacement(pupils.Contains(s) ? ItemKind.EyePupil : ItemKind.EyeEmpty, s, 0, false)));

    static CardSpec Ribs(LevelDef l, int look, int[] rows, params ItemPlacement[] extras) =>
        CardSpec.Custom(l, look, rows.Select(r => new ItemPlacement(ItemKind.Rib, r, 0, false)).Concat(extras));

    /// <summary>A guided card: the right arrow pulses; a wrong key only shakes and explains (no penalty).</summary>
    static async Task Guided(GameplayView v, CardSpec card)
    {
        await v.TutShowCard(card);
        v.TutGuide(card.CorrectDir);
        v.TutHint(DirHint(card.CorrectDir));
        while (true)
        {
            var d = await v.TutWaitDir();
            if (d == card.CorrectDir) break;
            v.TutFeedback(G.T("tut.follow_arrow"), true);
        }
        v.TutGuide(null);
        v.TutSendCard(card.CorrectDir, false);
        await UiKit.Wait(v, 0.35);
    }

    /// <summary>One judgment without help. A wrong answer explains and deals another card until one is right.</summary>
    static async Task Solo(GameplayView v, LevelDef level, int seed)
    {
        var deck = new DeckGenerator(level, seed);
        while (true)
        {
            var card = deck.Next();
            await v.TutShowCard(card);
            var d = await v.TutWaitDir();
            bool ok = d == card.CorrectDir;
            v.TutSendCard(d, !ok);
            if (ok) { v.TutFeedback(G.T("tut.correct"), false); await UiKit.Wait(v, 0.5); return; }
            v.TutFeedback(G.F("feedback.wrong", G.T(card.CorrectDir switch { SwipeDir.Left => "dir.left", SwipeDir.Up => "dir.up", _ => "dir.right" })), true);
            await UiKit.Wait(v, 0.6);
        }
    }

    // ------------------------------------------------------------------ Level 1: core rules

    static async Task Level1(GameplayView v, LevelDef l, bool assist)
    {
        // 1. pupils vs empty sockets
        await v.TutShowCard(Eyes(l, 0, 0, 1));
        v.TutHighlight(true, true);
        v.TutSayLine("TUT101");
        await v.TutWaitContinue();
        v.TutSay("", G.T("tut.l1.sockets"));
        await v.TutWaitContinue();
        v.TutHighlight(false, false);

        // 2. guided: 2 -> right, 3 -> up, 4 -> left
        v.TutSayLine("TUT102");
        v.TutSendCard(SwipeDir.Down, false);
        await Guided(v, Eyes(l, 1, 0, 1));
        await Guided(v, Eyes(l, 2, 0, 1, 3));
        await Guided(v, Eyes(l, 0, 0, 1, 2, 3));

        // 3. one card with no arrow
        v.TutSay("", G.T("tut.solo"), H("sort"));
        await Solo(v, l, 101);

        // 4. streak demo from 9 / 10
        v.TutSayLine("TUT103");
        await v.TutWaitContinue();
        while (true)
        {
            v.Tut.Streak = l.StreakTarget - 1;
            v.TutSay("", G.T("tut.l1.streak"), H("sort"));
            var card = Eyes(l, 1, 0, 2, 3);
            await v.TutShowCard(card);
            var d = await v.TutWaitDir();
            bool ok = d == card.CorrectDir;
            v.TutSendCard(d, !ok);
            if (ok) { v.Tut.Streak = l.StreakTarget; break; }
            v.Tut.Streak = 0;
            G.Sfx.Play(SfxEvent.StreakReset);
            v.TutFeedback(G.T("tut.l1.streak_lost"), true);
            await UiKit.Wait(v, 0.8);
        }

        // 5. Killer Love Tapping Time practice (free retries)
        v.TutSayLine("TUT105", H("tap"));
        double secs = assist ? GameConfig.ArchiveSecondsAssist : GameConfig.ArchiveSecondsStandard;
        var verified = TrueCandidatePool.CardFor(l, l.TruePool[0]);
        while (!await v.TutArchive(verified, G.T(l.TruePool[0].Id), secs))
        {
            v.TutFeedback(G.T("tut.archive_retry"), true);
            await UiKit.Wait(v, 0.6);
        }
        v.Tut.Streak = 0;
        v.TutFeedback(G.T("tut.archive_ok"), false);

        // 6. the 3-second ring: let it run out once
        v.TutSayLine("TUT104", H("watch"));
        v.Tut.Streak = 4;
        await v.TutShowCard(Eyes(l, 2, 0, 1));
        v.TutSay("", G.T("tut.l1.window"), H("watch"));
        await v.TutWindow(l.AnswerWindowSeconds);
        v.TutDropCard();
        v.Tut.Streak = 0;
        G.Sfx.Play(SfxEvent.StreakReset);
        v.TutFeedback(G.T("feedback.timeout"), true);
        await UiKit.Wait(v, 0.8);
        v.TutSay("", G.T("tut.l1.window_after"));
        await v.TutWaitContinue();

        // 7. Chaos: interference, not failure
        v.TutSayLine("TUT106", H("watch"));
        await v.TutShowCard(Eyes(l, 0, 0, 1, 3));
        for (int i = 1; i <= l.ChaosThreshold; i++)
        {
            v.TutChaos(false, i);
            G.Sfx.Play(SfxEvent.Wrong);
            await UiKit.Wait(v, 0.45);
        }
        v.TutChaos(true, 0);
        G.Sfx.Play(SfxEvent.ChaosStart);
        v.TutSay("", G.T("tut.l1.chaos"), H("watch"));
        await UiKit.Wait(v, l.ChaosSeconds);
        v.TutChaos(false, 0);
        await v.TutWaitContinue();
        v.TutSendCard(SwipeDir.Down, false);

        // final judgment without help
        v.TutSay("", G.T("tut.final"), H("sort"));
        await Solo(v, l, 202);
    }

    // ------------------------------------------------------------------ Level 2: ribs

    static async Task Level2(GameplayView v, LevelDef l)
    {
        // 1. rib vs scar vs necklace vs strap
        var show = Ribs(l, 0, new[] { 0, 1, 3, 4 },
            new ItemPlacement(ItemKind.Scar, 0, 20, false), new ItemPlacement(ItemKind.RibNecklace, 0, 0, false),
            new ItemPlacement(ItemKind.SuspenderStrap, 0, 0, false));
        await v.TutShowCard(show);
        v.TutHighlight(true, true);
        v.TutSayLine("TUT201");
        await v.TutWaitContinue();
        v.TutSayLine("TUT202");
        await v.TutWaitContinue();
        v.TutSay("", G.T("tut.l2.compare"));
        await v.TutWaitContinue();
        v.TutHighlight(false, false);
        v.TutSendCard(SwipeDir.Up, false);

        // 2. 4 ribs + 1 scar -> up
        v.TutSay("", G.T("tut.l2.practice1"));
        await Guided(v, Ribs(l, 1, new[] { 1, 2, 3, 4 }, new ItemPlacement(ItemKind.Scar, 2, -15, false)));
        // 3. 5 ribs -> left
        v.TutSay("", G.T("tut.l2.practice2"));
        await Guided(v, Ribs(l, 2, new[] { 0, 1, 2, 3, 4 }));

        v.TutSay("", G.T("tut.final"), H("sort"));
        await Solo(v, l, 303);
    }

    // ------------------------------------------------------------------ Level 3: measurement

    static async Task Level3(GameplayView v, LevelDef l)
    {
        // 1. the scale; height is to the top of the skull
        var card = CardSpec.Custom(l, 0, 175);
        await v.TutShowCard(card);
        v.TutSay("", G.T("tut.l3.scale"));
        await v.TutWaitContinue();

        // 2. slow practice with the glowing band
        v.TutSayLine("TUT301");
        await v.TutWaitContinue();
        v.TutSay("", G.T("tut.l3.slow"), H("hold"));
        v.TutShowBand(true);
        while (true)
        {
            var cm = await v.TutMeasure(0.4);
            if (cm == null) { v.TutFeedback(G.T("tut.l3.hold_longer"), true); continue; }
            if (HeightRules.Judge(l, card.HeightCm, cm.Value).Correct)
            {
                v.TutShowBand(false);
                // 3. the game files the card itself
                v.TutSay("", G.T("tut.l3.autofile"), H("watch"));
                await v.TutFileMeasured(cm.Value);
                break;
            }
            v.TutFeedback(G.T("tut.l3.missed"), true);
            await UiKit.Wait(v, 0.6);
            if (v.CurrentCardView != null) v.CurrentCardView.MarkerCm = null;
        }
        await v.TutWaitContinue();

        // 4. a mismeasure, demonstrated
        var demo = CardSpec.Custom(l, 1, 172);
        await v.TutShowCard(demo);
        v.TutSay("", G.T("tut.l3.mismeasure"), H("watch"));
        await v.TutAutoMeasure(190, 0.6);
        await v.TutFileMeasured(190);
        await v.TutWaitContinue();

        // 5. one full-speed practice with no help
        v.TutSay("", G.T("tut.l3.solo"), H("hold"));
        var deck = new DeckGenerator(l, 404);
        var solo = deck.Next();
        await v.TutShowCard(solo);
        double? m;
        while ((m = await v.TutMeasure(1.0)) == null) v.TutFeedback(G.T("tut.l3.hold_longer"), true);
        bool ok = HeightRules.Judge(l, solo.HeightCm, m.Value).Correct;
        v.TutFeedback(ok ? G.T("tut.correct") : G.T("tut.l3.solo_miss"), !ok);
        await v.TutFileMeasured(m.Value);
    }
}
