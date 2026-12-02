using Godot;
using Zinder.Core;

namespace Zinder.Game;

/// <summary>
/// First-entry tutorials (CDD V5.2 II.L). Keyboard only; the key or arrow to press flashes; each ends with one
/// judgment made without help. They award no Flesh, Chaos or archives and leave no state behind (the view is reset
/// before the countdown). Line IDs follow the script (CDD II.N).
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
                case 2:
                    await Level2(v, level);
                    v.TutSay("", G.T("tut.done"));
                    await v.TutWaitContinue();
                    break;
                default:
                    await Level3(v, level);
                    break;
            }
        }
        finally
        {
            v.EndTutorial();
        }
    }

    /// <summary>An L1 card with pupils in the given sockets (the other painted sockets stay empty).</summary>
    static CardSpec Eyes(LevelDef l, int look, params int[] pupils) =>
        CardSpec.Custom(l, look, Enumerable.Range(0, l.Sockets).Select(s => new ItemPlacement(pupils.Contains(s) ? ItemKind.EyePupil : ItemKind.EyeEmpty, s, 0, false)));

    /// <summary>An L2 X-ray with <paramref name="ribs"/> bright ribs.</summary>
    static CardSpec Xray(LevelDef l, int ribs) =>
        CardSpec.Custom(l, 0, Enumerable.Range(0, ribs).Select(i => new ItemPlacement(ItemKind.Rib, i, 0, false)));

    static string DirName(SwipeDir d) => G.T(d switch { SwipeDir.Left => "dir.left", SwipeDir.Up => "dir.up", _ => "dir.right" });

    /// <summary>A guided card: the right arrow glows; a wrong key leaves the card in place and shows TUT102A.</summary>
    static async Task Guided(GameplayView v, CardSpec card)
    {
        await v.TutShowCard(card);
        v.TutGuide(card.CorrectDir);
        while (true)
        {
            var d = await v.TutWaitDir();
            if (d == card.CorrectDir) break;
            v.TutFeedback(Line("TUT102A"), true);
        }
        v.TutGuide(null);
        v.TutSendCard(card.CorrectDir, false);
        await UiKit.Wait(v, 0.35);
    }

    static string DirHint(SwipeDir d) => G.T(d switch { SwipeDir.Left => "tut.hint.left", SwipeDir.Up => "tut.hint.up", _ => "tut.hint.right" });

    static string Line(string id) => G.Story.Line(id)?.Text(G.Lang) ?? id;

    /// <summary>
    /// Doc F.2: one direction step. The screen dims except the one arrow and the dialog box; only the right key moves
    /// the card (echo / Enter / Space never do). A wrong direction shows TUT102A in the same box for about 1 s, then
    /// the step's line comes back. One press = one step.
    /// </summary>
    static async Task DirectionStep(GameplayView v, string lineId, CardSpec card, SwipeDir dir)
    {
        await v.TutShowCard(card);
        v.TutSayLine(lineId, DirHint(dir));
        v.TutGuide(dir);
        v.TutSpotlight("arrow:" + dir);
        while (true)
        {
            var d = await v.TutWaitDir();
            if (d == dir) break;
            G.Sfx.Play(SfxEvent.Wrong);
            v.TutSayLine("TUT102A", DirHint(dir));
            await UiKit.Wait(v, 1.0);
            v.TutSayLine(lineId, DirHint(dir));
        }
        v.TutGuide(null);
        v.TutSendCard(dir, false);
        await UiKit.Wait(v, 0.35);
    }

    /// <summary>Random cards with no help until one is right. A wrong answer shows the right direction and a new card.</summary>
    static async Task Solo(GameplayView v, LevelDef level, int seed, string wrongLine)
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
            v.TutFeedback(Line(wrongLine) + "  " + G.F("feedback.wrong", DirName(card.CorrectDir)), true);
            await UiKit.Wait(v, 0.8);
        }
    }

    // ------------------------------------------------------------------ Level 1: core rules (steps 0-9)

    static async Task Level1(GameplayView v, LevelDef l, bool assist)
    {
        // 0. spotlight: the goal
        v.TutSayLine("TUT100");
        await v.TutWaitContinue();

        // 1. pupils vs empty sockets: 2 pupils + 2 empty sockets (the 4 face sockets only)
        await v.TutShowCard(Eyes(l, 0, 0, 1));
        v.TutHighlight(true, true);
        v.TutSayLine("TUT101");
        await v.TutWaitContinue();
        v.TutHighlight(false, false);
        v.TutSendCard(SwipeDir.Down, false);

        // 2. direction steps (doc F.2): everything dims except the one arrow and the dialog box; only that key works
        await DirectionStep(v, "TUT102", Eyes(l, 1, 0, 3), SwipeDir.Left);
        await DirectionStep(v, "TUT102D", Eyes(l, 2, 0, 1, 2, 3), SwipeDir.Right);
        await DirectionStep(v, "TUT102E", Eyes(l, 0, 0, 1, 2), SwipeDir.Up);
        v.TutSpotlight(null);

        // 3. one card with no arrow
        v.TutSayLine("TUT102B", G.T("tut.hint.any_dir"));
        await Solo(v, l, 101, "TUT102C");

        // 4. streak demo from 9 / 10
        v.TutSayLine("TUT103");
        await v.TutWaitContinue();
        v.TutSayLine("TUT103A");
        await v.TutWaitContinue();
        v.TutSayLine("TUT103B");
        await v.TutWaitContinue();
        while (true)
        {
            v.Tut.Streak = l.StreakTarget - 1;
            v.TutSayLine("TUT103C");
            await v.TutWaitContinue();
            v.TutBox(false);   // the dots under the card show 9/10
            var card = Eyes(l, 1, 0, 2, 3);
            await v.TutShowCard(card);
            var d = await v.TutWaitDir();
            bool ok = d == card.CorrectDir;
            v.TutSendCard(d, !ok);
            if (ok) { v.Tut.Streak = l.StreakTarget; break; }
            v.Tut.Streak = 0;
            G.Sfx.Play(SfxEvent.StreakReset);
            v.TutFeedback(Line("TUT103D"), true);
            await UiKit.Wait(v, 1.0);
        }

        // 5. archive practice (random candidates, free retries), then TUT105C with only Morta, the box and the
        //    archive area bright (doc F.3)
        v.TutSayLine("TUT105");
        await v.TutWaitContinue();
        v.TutBox(false);
        double secs = assist ? GameConfig.ArchiveSecondsAssist : GameConfig.ArchiveSecondsStandard;
        var rng = new Random(55);
        while (!await v.TutArchive(ArchiveCandidates.Build(l, rng), "", secs))
        {
            v.TutFeedback(Line("TUT105A"), true);
            await UiKit.Wait(v, 0.6);
        }
        v.Tut.Streak = 0;
        v.TutFeedback(Line("TUT105B"), false);
        await UiKit.Wait(v, 1.4);
        v.TutSpotlight("archive");
        v.TutSayLine("TUT105C");
        await v.TutWaitContinue();
        v.TutSpotlight(null);

        // 6. the 3-second ring (doc F.4): after continue the box closes, the ring and the fire bar run 3 s (red in the
        //    last second), keys do nothing, the card drops, the streak resets, then TUT104B
        v.Tut.Streak = 4;
        await v.TutShowCard(Eyes(l, 2, 0, 1));
        v.TutSayLine("TUT104");
        await v.TutWaitContinue();
        v.TutBox(false);
        await v.TutWindow(l.AnswerWindowSeconds);
        v.TutDropCard();
        v.Tut.Streak = 0;
        G.Sfx.Play(SfxEvent.StreakReset);
        await UiKit.Wait(v, 0.6);
        v.TutSayLine("TUT104B");
        await v.TutWaitContinue();
        // 7. spotlight the Chaos brains, then the demo: 0 -> 3, petals for 3 s; Chaos never ends the level
        v.TutSayLine("TUT104C");
        await v.TutWaitContinue();
        v.TutSayLine("TUT106", G.T("tut.hint.wait"));
        await v.TutShowCard(Eyes(l, 0, 0, 1, 3));
        for (int i = 1; i <= l.ChaosThreshold; i++)
        {
            v.TutChaos(false, i);
            G.Sfx.Play(SfxEvent.Wrong);
            await UiKit.Wait(v, 0.45);
        }
        v.TutChaos(true, 0);
        G.Sfx.Play(SfxEvent.ChaosStart);
        v.TutSayLine("TUT106A", G.T("tut.hint.wait"));
        await UiKit.Wait(v, l.ChaosSeconds);
        v.TutChaos(false, 0);
        await v.TutWaitContinue();
        v.TutSendCard(SwipeDir.Down, false);

        // 8. final judgment without help, then 9. closing line
        v.TutSayLine("TUT107", G.T("tut.hint.any_dir"));
        await Solo(v, l, 202, "TUT102C");
        v.TutSayLine("TUT108");
        await v.TutWaitContinue();
    }

    // ------------------------------------------------------------------ Level 2: X-ray ribs (target 5)

    static async Task Level2(GameplayView v, LevelDef l)
    {
        // 1. Edgar points at the dots (target lowered by his level)
        v.FlashEdgar();
        v.SuppressEdgarLineOnce = true;
        v.TutSayLine("TUT200");
        await v.TutWaitContinue();

        // 2. the X-ray: bright ribs ringed in gold (left and right counted separately), spine and heart in red
        await v.TutShowCard(Xray(l, l.TargetCount));
        v.TutHighlight(true, false);
        v.TutSayLine("TUT201");
        await v.TutWaitContinue();
        v.TutHighlight(true, true);
        v.TutSayLine("TUT202");
        await v.TutWaitContinue();
        v.TutHighlight(false, false);
        v.TutSendCard(SwipeDir.Down, false);

        // 3. practice: exactly the target -> up
        v.TutSay("", G.F("tut.l2.practice", l.TargetCount), DirHint(SwipeDir.Up));
        await Guided(v, Xray(l, l.TargetCount));

        // 4. on your own: one more than the target -> right
        v.TutSayLine("TUT203", G.T("tut.hint.any_dir"));
        while (true)
        {
            var card = Xray(l, l.TargetCount + 1);
            await v.TutShowCard(card);
            var d = await v.TutWaitDir();
            bool ok = d == card.CorrectDir;
            v.TutSendCard(d, !ok);
            if (ok) { v.TutFeedback(G.T("tut.correct"), false); await UiKit.Wait(v, 0.5); return; }
            v.TutFeedback(G.F("feedback.wrong", DirName(card.CorrectDir)), true);
            await UiKit.Wait(v, 0.8);
        }
    }

    // ------------------------------------------------------------------ Level 3: sweep from the feet (v8.3)

    static async Task Level3(GameplayView v, LevelDef l)
    {
        double slow = GameConfig.TutorialSlowCmPerSec;
        // 1. NEW RULES full-screen card (W / Up to continue); left / right only say "Not this level"
        await v.TutNewRules();
        v.TutSayLine("TUT301");
        await v.TutWaitContinue();

        // 2. the zone: it sits at this candidate's skull, wherever that is
        await v.TutShowCard(CardSpec.Custom(l, 0, 175));
        v.TutSkullLine(true);
        v.TutSayLine("TUT302");
        await v.TutWaitContinue();
        v.TutSayLine("TUT303");
        await v.TutWaitContinue();
        v.TutSayLine("TUT304");
        await v.TutWaitContinue();

        // 3. slow practice: 175 cm, then 155 cm (the zone moves with the candidate)
        v.TutSayLine("TUT305");
        await v.TutWaitContinue();
        v.TutBox(false);
        await SlowPractice(v, l, slow);
        v.Tut.Streak = 1;
        v.TutSayLine("TUT306");
        await v.TutWaitContinue();
        await v.TutShowCard(CardSpec.Custom(l, 1, 155));
        v.TutSayLine("TUT306A");
        await v.TutWaitContinue();
        v.TutBox(false);
        await SlowPractice(v, l, slow);
        v.Tut.Streak = 2;

        // 4. a mismeasure, demonstrated: stamp, streak back to zero
        await v.TutShowCard(CardSpec.Custom(l, 2, 172));
        v.TutSayLine("TUT307", G.T("tut.hint.wait"));
        await v.TutAutoMeasure(195, slow * 2);
        await v.TutFileMeasured(195);
        v.Tut.Streak = 0;
        G.Sfx.Play(SfxEvent.StreakReset);
        await v.TutWaitContinue();

        // 5. Morta and the player, then one full-speed try with no help (185 cm)
        v.TutSayLine("TUT308");
        await v.TutWaitContinue();
        v.TutSayLine("TUT309");
        await v.TutWaitContinue();
        v.TutSay("", G.T("tut.l3.solo"));
        await v.TutWaitContinue();
        v.TutBox(false);
        var solo = CardSpec.Custom(l, 3, 185);
        while (true)
        {
            await v.TutShowCard(solo);
            var measure = v.TutMeasure(l.MarkerSpeedCmPerSec);
            var window = v.TutWindow(l.AnswerWindowSeconds);
            double? m = null;
            while (true)
            {
                var doneTask = await Task.WhenAny(measure, window);
                if (doneTask == window) break;
                m = measure.Result;
                if (m != null) break;
                v.TutFeedback(G.T("tut.l3.hold_longer"), true);
                measure = v.TutMeasure(l.MarkerSpeedCmPerSec);
            }
            v.TutStopWindow();
            if (m == null)
            {
                v.TutCancelMeasure();
                v.TutDropCard();
                v.TutFeedback(G.T("feedback.timeout"), true);
                await UiKit.Wait(v, 0.8);
                continue;
            }
            bool ok = HeightRules.Judge(l, solo.HeightCm, m.Value).Correct;
            v.TutFeedback(ok ? G.T("tut.correct") : G.T("tut.l3.solo_miss"), !ok);
            await v.TutFileMeasured(m.Value);
            if (ok) return;
        }
    }

    /// <summary>Slow sweep on the current card until the line stops inside the candidate's zone.</summary>
    static async Task SlowPractice(GameplayView v, LevelDef l, double speed)
    {
        int trueCm = v.CurrentCardView!.Spec.HeightCm;
        while (true)
        {
            var cm = await v.TutMeasure(speed);
            if (cm == null) { v.TutFeedback(G.T("tut.l3.hold_longer"), true); continue; }
            if (HeightRules.Judge(l, trueCm, cm.Value).Correct)
            {
                v.TutSkullLine(false);
                await v.TutFileMeasured(cm.Value);
                return;
            }
            v.TutFeedback(G.T("feedback.mismeasure"), true);
            await UiKit.Wait(v, 0.6);
            if (v.CurrentCardView != null) v.CurrentCardView.MarkerCm = null;
        }
    }
}