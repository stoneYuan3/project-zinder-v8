# ZINDER: Still Dying to Meet You (v8, first formal version)

v8 implements the design in `ZINDER_CDD_V5_1_EN (2).docx` (CDD v5.1).

**Sources**
- V7C (`project-zinder-v7-ab-test/v7C`): the art, the UI layout and the round state machine.
- The older full v7 (`project-zinder-v7`): the meta systems ported back in. These are dialogue, tutorials, reception, staff room, economy, save and settings.

`ab-mini-plan.md` and `ui-overhaul/` are the V7C history and designer references, kept for reference only.

## Run and test
- **Unit tests:** `dotnet test tests/Zinder.Tests` runs 80 rule, economy, save and data tests.
- **Screenshot checks:** `Godot_v4.7.2-stable_mono_win64_console.exe --path . -- --shots`
  - Drives real key and mouse events through the title, Choose level (L1, L2, L3) and the start of the story.
  - Writes screenshots and `report.txt` to `user://shots`.
- **Full play:** `... -- --autoplay` runs New Game to the ending with real input.
  - Covers the tutorials, all three requests, the interactions, recruitment, upgrades and the ending.
  - Checks the save and the logs.
- **Optional flags:** `--seed=N` fixes the deck seed (hidden test seed). `--variant=B` applies a hidden tuning variant (`data/variants.json`).
- **Dev save:** dev runs use a fresh save (`user://shots/dev_save.json`) and never touch the player's `user://save.json`.

## Flow (GDD II.A)
- **Title:** New Game / Continue / **Choose level** / Settings / Quit.
- **New Game:**
  1. Intro, then Level 1 story, tutorial, objective, countdown and Level 1.
  2. Win lines, tissue interaction, win lines, results.
  3. Edgar joins, then the staff room tutorial, then reception.
  4. Level 2 follows the same pattern, then Maggie joins.
  5. Level 3, then the ending (the sign is swapped), then reception.
- **Failure:** the level's FAIL line, then results with Retry / Staff room / Reception.
- **Retry:** reshuffles the deck and goes straight back to the countdown.
- **Continue:** opens reception (next request, replay a cleared request, staff room).
- **Choose level** (kept from V7C for quick testing):
  - Goes straight to the countdown and the level. No story, tutorial, office, interaction, recruitment scene or ending.
  - Results offer Play again / Next level / Title.
  - Runs still pay Flesh and first-clear unlocks into the save.
  - Recruitment scenes earned this way play the next time the player is in reception.

## Rules (all values are placeholders, in `src/Core/Levels.cs` and `GameConfig.cs`)

| | L1 Zombella | L2 Calla Marrow | L3 Mortimer Plank |
|---|---|---|---|
| Module | count eyes with pupils, exactly 3 (2/3/4) | count exposed ribs, exactly 4 (3/4/5) | hold / release Space; 170–180 cm, ±4 cm |
| Main timer / quota | 120 s / 3 | 150 s / 3 | 180 s / 4 |
| Chaos (threshold 3, recovery 2 s) | Bouquet Toss petals, 3 s | Encore music notes, 4 s | Rush Order: room shakes, marker +30%, 4 s |

- **Keys:** ← / A = MORE, ↑ / W = EQUAL, → / D = LESS. Down / S does nothing. The mouse does nothing during play.
- **Streak:** consecutive correct calls with a 3 s answer window. A wrong call, a mismeasure or a timeout resets it.
  - The target is 10, minus Edgar's bonus 1 / 2 / 3, with a minimum of 5.
- **Killer Love Tapping Time:** 10 Space taps in 5 s (8 s with the assisted setting).
- **Flesh:**

  | Event | Flesh |
  |---|---|
  | Correct | +2 |
  | Error | −1 (run Flesh never below 0) |
  | Archive | +10 |
  | Clear | +20 |
  | First clear | +30 |

- **Maggie:** 1 / 2 / 3 insurance plates per run block Chaos gain in the NORMAL state.
- **Upgrades:** 100, then 180 Flesh.

## Code map
- `src/Core` (pure C#, unit-tested):
  - `Levels`: the data-driven level record
  - `Cards`: deck, rib layouts, heights, verified pool
  - `RoundSession`: streak, window, measuring, Chaos, Maggie, archive, event log
  - `HeightRules`, `Economy`, `SaveData`, `Localization` (Loc + StoryBook), `VariantConfig`, `ResultRow`
- `src/Game`:
  - `MainScene`: the flow
  - `GameplayView`: the play screen and tutorial hooks
  - `Tutorials`, `DialogueOverlay`, `StoryInteraction`, `StaffRoom`
  - `CardView`, `Art`, `Views`, `Modals` (+ Settings), `Sfx`
  - `ResultLog` (+ EventLog), `DevHarness`
- `data/`:
  - `story.json`: every scripted line by GDD line ID, en + zh
  - `locale.json`: all UI text, en + zh
  - `variants.json`: hidden tuning
- The Chinese text in `story.json` and `locale.json` is a first draft and needs team review.

## Logs (playtest)
- **Where:** next to the exe in an exported build; `user://` in editor runs.
- **`results.csv`:** one row per run. Columns include mode (story / quick), level, seed, reason, run Flesh, Flesh paid, correct, wrong, mismeasures, timeouts, accuracy, archives, best streak, streak target, Chaos triggers, Maggie saves, staff levels, assist and time.
- **`events.jsonl`:** one JSON object per event (GDD IV.B):
  - card_shown, input / measure_release, system_judgment, result
  - streak_change, chaos_change
  - archive_enter / tap / result, flesh_change

## Placeholders (no art yet)

| Area | Placeholder |
|---|---|
| Portraits | Calla, Mortimer, Edgar and Maggie are procedural figures on a framed card marked "placeholder art". Morta uses `aunt.png`; Zombella uses `ui/client_1.png`. |
| L2 cards | Procedural torso with a torn-chest window: ribs, stitched scars, a bone-bead necklace and suspender straps. Four base looks. |
| L3 cards | The V7C sprites (`zombie-1..3.png`) are scaled so the **skull top** sits at the true height. The skull-top line is estimated per sprite in `Art.ZombieSkull` and marked with a faint dotted crown line until art with a flat skull line exists. Hats and tall hair are procedural. |
| Goal panels | Procedural for L2 and L3. |
| Staff room | Uses the reception background with placeholder tables. |
| Props | Tissue box, mallet, xylophone, nameplate, coffin, folders and sign. |
| Audio | Every GDD III.E hook exists as a synthesized tone in `Sfx` (replace streams there). Music is silent. |
