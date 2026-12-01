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
            v.TutSpotlight(null);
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

    static string Line(string id) => G.Story.Line(id)?.Text(G.Lang) ?? id;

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
        v.TutSpotlight("goal");
        v.TutSayLine("TUT100");
        await v.TutWaitContinue();
        v.TutSpotlight(null);

        // 1. pupils vs empty sockets: 2 pupils, 3 empty
        await v.TutShowCard(Eyes(l, 0, 0, 1));
        v.TutHighlight(true, true);
        v.TutSayLine("TUT101");
        await v.TutWaitContinue();
        v.TutSayLine("TUT101A");
        await v.TutWaitContinue();
        v.TutHighlight(false, false);
        v.TutSendCard(SwipeDir.Down, false);

        // 2. guided: 2 -> left, 3 -> up, 4 -> right
        v.TutSayLine("TUT102");
        await Guided(v, Eyes(l, 1, 0, 3));
        await Guided(v, Eyes(l, 2, 0, 1, 4));
        await Guided(v, Eyes(l, 0, 0, 1, 2, 3));

        // 3. one card with no arrow
        v.TutSayLine("TUT102B");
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
            var card = Eyes(l, 1, 1, 2, 4);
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

        // 5. archive practice (free retries), then spotlight the archive progress (still 0/3)
        v.TutSayLine("TUT105");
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

        // 6. the 3-second ring: let it run out once (keys do nothing)
        v.Tut.Streak = 4;
        await v.TutShowCard(Eyes(l, 2, 0, 1));
        v.TutSayLine("TUT104");
        await v.TutWaitContinue();
        v.TutSayLine("TUT104A");
        await v.TutWindow(l.AnswerWindowSeconds);
        v.TutDropCard();
        v.Tut.Streak = 0;
        G.Sfx.Play(SfxEvent.StreakReset);
        await UiKit.Wait(v, 0.6);
        v.TutSayLine("TUT104B");
        await v.TutWaitContinue();

        // 7. spotlight the Chaos brains, then the demo: 0 -> 3, petals for 3 s; Chaos never ends the level
        v.TutSpotlight("chaos");
        v.TutSayLine("TUT104C");
        await v.TutWaitContinue();
        v.TutSpotlight(null);
        v.TutSayLine("TUT106");
        await v.TutShowCard(Eyes(l, 0, 0, 1, 3));
        for (int i = 1; i <= l.ChaosThreshold; i++)
        {
            v.TutChaos(false, i);
            G.Sfx.Play(SfxEvent.Wrong);
            await UiKit.Wait(v, 0.45);
        }
        v.TutChaos(true, 0);
        G.Sfx.Play(SfxEvent.ChaosStart);
        v.TutSayLine("TUT106A");
        await UiKit.Wait(v, l.ChaosSeconds);
        v.TutChaos(false, 0);
        await v.TutWaitContinue();
        v.TutSendCard(SwipeDir.Down, false);

        // 8. final judgment without help, then 9. closing line
        v.TutSayLine("TUT107");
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
        v.TutSpotlight("dots");
        v.TutSayLine("TUT200");
        await v.TutWaitContinue();
        v.TutSpotlight(null);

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
        v.TutSay("", G.F("tut.l2.practice", l.TargetCount));
        await Guided(v, Xray(l, l.TargetCount));

        // 4. on your own: one more than the target -> right
        v.TutSayLine("TUT203");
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

    // ------------------------------------------------------------------ Level 3: tombstone measuring

    const double SlowCmPerSec = 15;

    static async Task Level3(GameplayView v, LevelDef l)
    {
        // 1. NEW RULES full-screen card (Space to continue); arrows only say "Not this level"
        await v.TutNewRules();
        v.TutSayLine("TUT301");
        await v.TutWaitContinue();

        // 2. the stones stack up to 200 cm, then the five bands light from the bottom; band 3 keeps glowing
        var first = CardSpec.Custom(l, 0, 175);
        await v.TutShowCard(first);
        v.TutSpotlight("column");
        v.TutSayLine("TUT302");
        await v.TutStackStones();
        await v.TutWaitContinue();
        v.TutSpotlight(null);

        // 3. measure their height, not the wish list: a line from the skull top to its band
        v.TutSayLine("TUT303");
        await v.TutWaitContinue();
        v.TutSkullLine(true);
        v.TutSayLine("TUT304");
        await v.TutWaitContinue();

        // 4. slow practice: 175 cm (band 3); the game files it and the streak goes up
        v.TutSayLine("TUT305");
        await SlowPractice(v, l);
        v.Tut.Streak = 1;
        v.TutSayLine("TUT306");
        await v.TutWaitContinue();

        // 5. slow practice: 155 cm, band 1, not the glowing band
        await v.TutShowCard(CardSpec.Custom(l, 1, 155));
        v.TutSkullLine(true);
        v.TutSayLine("TUT306A");
        await SlowPractice(v, l);
        v.Tut.Streak = 2;

        // 6. a mismeasure, demonstrated: stamp, streak back to zero (not the player's mistake)
        await v.TutShowCard(CardSpec.Custom(l, 2, 172));
        v.TutSayLine("TUT307");
        await v.TutAutoMeasure(192, SlowCmPerSec * 2);
        await v.TutFileMeasured(192);
        v.Tut.Streak = 0;
        G.Sfx.Play(SfxEvent.StreakReset);
        await v.TutWaitContinue();

        // 7. Morta and the player, then one full-speed try with no help: 185 cm in a tall hat (band 4)
        v.TutSayLine("TUT308");
        await v.TutWaitContinue();
        v.TutSayLine("TUT309");
        await v.TutWaitContinue();
        v.TutSay("", G.T("tut.l3.solo"));
        var solo = CardSpec.Custom(l, 3, 185, hat: 0);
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

    /// <summary>Slow measuring at 15 cm/s on the current card until the marker stops in the right band.</summary>
    static async Task SlowPractice(GameplayView v, LevelDef l)
    {
        int trueCm = v.CurrentCardView!.Spec.HeightCm;
        while (true)
        {
            var cm = await v.TutMeasure(SlowCmPerSec);
            if (cm == null) { v.TutFeedback(G.T("tut.l3.hold_longer"), true); continue; }
            if (HeightRules.Judge(l, trueCm, cm.Value).Correct)
            {
                v.TutSkullLine(false);
                await v.TutFileMeasured(cm.Value);
                return;
            }
            v.TutFeedback(G.F("feedback.mismeasure", GameplayView.BandName(HeightRules.BandOf(l, cm.Value)), GameplayView.BandName(HeightRules.BandOf(l, trueCm))), true);
            await UiKit.Wait(v, 0.6);
            if (v.CurrentCardView != null) v.CurrentCardView.MarkerCm = null;
        }
    }
}
