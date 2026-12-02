# ZINDER: Still Dying to Meet You (v8.6)

**v8.6 implements `v8.6-doc/ZINDER_for_programmer_2026-12-02/ZINDER_programmer_prompt_2026-12-02b.md`** (CSV and props unchanged from v8.5).
- **L3 speed:** 130 cm/s (Rush Order ×1.5 = 195, 4 s); tutorial slow 35 / full 80 (user changed normal play from the doc's 80 to 130). Overrides the 55 / 63 below.
- **Timers:** L1 80 s, L2 55 s, L3 90 s (archive goals 3 / 3 / 4 unchanged).
- **Player dialog box:** when the player speaks, the whole box swaps to `assets/v52/ui/dialog_box_player.png` (from Drive `dialog box2.png`, cropped / scaled to the same 1318×480 frame as `dialog_box.png`). The code tint on the name tab is gone.


**v8.5 implements `v8.5-doc/ZINDER_programmer_prompt_2026-12-02.md` + `ZINDER_dialogue_2026-12-02.csv`** (A–I).
- **L3 measuring (replaces the v8.4 sweep below):** the line moves on its own at 55 cm/s (Rush Order ×1.15 ≈ 63), starting 30–90 cm from the zone and heading for it, and bounces off 0 / 220. One W / ↑ press judges by position (edges inclusive); first press only; 3 s timeout. Zone height per card: 16 / 18 / 20 / 22 / 24 cm (tutorial 20). Tutorial 35 / 55 cm/s. All in the L3 `LevelDef`. Each card logs start, direction, zone, press height and result.
- **L2 stays at 5 ribs** (user decision 2026-12-02): the CSV's "four ribs" is shown as "five" (L2OPEN10); there is no 3-rib X-ray.
- **Tutorials:** no frames, rings or circles; spotlights (oval holes for eyes / ribs) and one-shot highlight text. L1: TUT104 → TUT104C → chaos demo with TUT106A → TUT108.
- **Text:** `data/story.json` is generated from the CSV (quotes stripped). Lines not in the CSV (INTRO00 caption, STAFF01, EDGAR_START, ARCH_TIMEOUT, TUT306A, …) are gone.
- **Assets added:** Creepster font + OFL (`assets/fonts/creepster/`), `assets/ui/flesh.png`, 5 prop PNGs in `assets/v52/prop/`.

**v8.4 implemented `ZINDER 程序修改提示词（2026-12-01）.md`.** Exception: L3 measuring stays on W / ↑ (user decision), not Space.

**Rules**
- **L1:** only the 4 face sockets count; the white oval under the mouth is painted over with skin colour.
- **Timers:** 80 / 100 / 120 s (v8.6: 80 / 55 / 90).
- **S1 / S2 / S3:** the first Undead Soulmate of every run is the level's S1 / S2 / S3, until it is archived. Clearing requires it.
- **L3:** sweep at 120 cm/s (Rush Order 156) from 0 to 220, zone ±10 cm. The 5 tombstones are back (background only). The goal reads "4.4 tombstones".

**Screens**
- **HUD:** no rule line, no FLESH word, no staff text on Today's Service.
- **Dialogue:**
  - the speaker shows in the half-body slot, S1–S3 included (named "Candidate")
  - recruit scenes show the speaker over the staff-room background
  - the prop frame is at 85 %
  - request folders open on the desk
  - Morta's postcard is shown large and flips to END15
- **L1 tutorial:**
  - Morta stands in the client slot until the round starts
  - three direction steps dim everything but the arrow
  - TUT105C spotlights Morta, the box and the archive area
- **Title:** the artist's logo.

**Text:** the lines in section E are updated; deleted lines are removed from playback.

**v8.3 playtest changes (on top of V5.2):**
- **L3 is a sweep:** hold **W / ↑**. The line rises from the candidate's feet at 100 cm/s (130 during Rush Order); release inside the glowing zone, which is **the candidate's own skull height ± 8 cm**.
  - No tombstone scale, no hats or tall hair. Space only taps for archiving.
- **Tutorials:** lines use the story dialog box at the bottom, which slides away while the strip under the card is demonstrated. No spotlight dimming.
- **Dialogue:** half-body characters behind the desk layer (office room + desk exported separately). The player's name tab is tinted and the listener dims. The small heart on the box is removed.
- **Other:**
  - "less" instead of "fewer"
  - interactables wiggle on hover (no glow)
  - the hanky flies to Zombella; a new veil
  - a fuller results board with the Flesh icon
  - a fuller staff folder (Maggie: "Prevents Chaos from happening once / twice / three times")
  - flat level-select buttons
  - the in-play client sits below the speech bubble
- **Script:** TUT301 / 302 / 304 / 305 / 306A are rewritten for the zone (en + zh), and need team review.

v8.2 implements `CDD V5.2 中文版.md` (CDD V5.2, 2026-12-01) with the art batch in `asset-1201/`. v8.0–8.1 followed `ZINDER_CDD_V5_1_EN (2).docx`, which this version replaces.

**Decisions for this build that differ from the CDD text**
- **L2 uses the delivered X-rays as they are:** `L2 candidate1` (4 bright ribs), `candidate3` (5) and `candidare2` (6).
  - The target is therefore **exactly 5 ribs**, and cards show 4 / 5 / 6. The CDD says 4 ribs and 3 / 4 / 5 cards.
  - The script and UI say 5 in en and zh (L2OPEN10, L2OPEN12, the rule line, the folder label).
  - The blood painted into the X-rays stays on every card. Until the artist splits the layers (CDD VI.E), "no blood on normal cards" does not hold.
- **L1 candidate 2 is not used:** it has three eyes painted in, so it can't serve as a 5-socket base. L1 uses candidates 1, 3 and 4.
- **"Choose level" stays on the title** as a dev shortcut (from V7C). It skips the story, tutorial and office.
- **English text needs review:** the CDD is Chinese only. The zh text is the CDD's; the en is drafted (V5.1 wording reused where a line is unchanged).

## Run and test
- **Unit tests:** `dotnet test tests/Zinder.Tests` runs 92 tests covering rules, bands, economy, save and data. The data tests check that all 179 CDD line IDs exist.
- **Screenshot checks:** `Godot_v4.7.2-stable_mono_win64_console.exe --path . -- --shots`
  - Drives real key and mouse events through: the title (CLOSED / OPEN), Choose level L1–L3, the results board, and the story start.
  - The story start covers: intro + props, door gap, L1 tutorial with spotlights, WIN scenes with S1, Edgar joining, the staff room (portraits / swipe) and the front desk.
  - Writes screenshots and `report.txt` to `user://shots`.
- **Full play:** `... -- --autoplay` plays NEW GAME → all three requests → ending → epilogue with real input, then checks the save and logs.
- **Optional flags:** `--seed=N` (fixed deck), `--variant=B` (hidden tuning in `data/variants.json`).
- **Dev save:** dev runs use `user://shots/dev_save.json` and never touch the player's save.

## Flow (CDD II.A)
- **Title:** the agency door with the CLOSED sign. Buttons: NEW GAME / LOAD GAME / SETTINGS / QUIT (+ dev Choose level).
  - NEW GAME and LOAD GAME flip the sign to OPEN with a flash and a slap sound.
  - NEW GAME asks before overwriting a save. LOAD GAME is disabled without one.
- **NEW GAME:**
  1. Intro (props: the 4th folder, the ring).
  2. L1 story: the door gap (click 3×), the brain bouquet, the opened request folder.
  3. L1 tutorial, then the objective ("Find your Undead Soulmates…"), the countdown and L1.
  4. WIN lines → handkerchief (click 3×) → S1 in the prop frame → stamped folder → Morta pockets a card (first clear only) → results.
  5. Edgar joins in the staff room, then the front desk.
  6. L2: WIN lines with S2 → mallet onto the xylophone (4 notes, Morta hums) → stamp → Maggie joins.
  7. L3: NEW RULES card → tombstone tutorial → L3 → nameplate onto the lid → nail (click 3×) → S3 → stamp.
  8. Ending: photo flip, tape (duet), Mortimer's postcard, the staff's closing lines, the sign, Morta's request.
  9. Epilogue: the postcard flip, then Return to agency / Credits.
- **Front desk** (`office.png`): click the folder stack (it glows on hover) for the next request, or to replay. Tape buttons for staff room / settings / title.
- **Objective + countdown** before every run, retries and replays included. L3 adds the measuring hint.
- **Failure:** the FAIL line, then results with Retry / Staff room / Front desk.

## Rules (values are tunable placeholders in `src/Core/Levels.cs` and `GameConfig.cs`)

| | L1 Zombella | L2 Calla Marrow | L3 Mortimer Plank |
|---|---|---|---|
| Module | count pupils in 5 painted sockets, exactly 3 (2/3/4) | count bright ribs on the X-ray, exactly 5 (4/5/6) | tombstone bands: hold / release Space in the candidate's 10 cm band |
| Main timer / quota | 120 s / 3 | 150 s / 3 | 180 s / 4 |
| Chaos (threshold 3, recovery 2 s) | Bouquet Toss petals, 3 s | Encore blood splatter, 4 s (`blood_1`, about 4 % of the card) | Rush Order: room shakes, marker 30 → 39 cm/s, 4 s |

- **Keys (CDD V5.2):** ← / A = FEWER, ↑ / W = EQUAL, → / D = MORE. Down / S does nothing. The mouse does nothing during play.
- **L3 bands:**
  - 150 / 160 / 170 / 180 / 190 / 200 cm; band 3 (170–180) is the target and glows.
  - The marker rises 140 → 210 cm at 30 cm/s. A band includes its lower edge and not its upper one.
  - Below 150, or at or above 200, is no band, so holding Space is never correct.
  - Heights are 152–158 / 162–168 / 172–178 / 182–188 / 192–198 cm (2 cm buffer). Every 6 cards: bands 1, 2, 4, 5 once and band 3 twice.
  - The first 6 cards sit within 1 cm of the band centre. Later cards have at most one tall hat or tall hair.
- **Streak:** consecutive correct calls with a 3 s window. A wrong call, a mismeasure or a timeout resets it. The target is 10 minus Edgar's 1 / 2 / 3 (minimum 5).
- **Undead Soulmate Time:** 10 Space taps in 5 s (8 s assisted).
  - Each archive candidate is random and always meets the request (L1 3 pupils, L2 the 5-rib X-ray, L3 172–178 cm).
  - The archive folder photos show the candidates actually archived. S1–S3 appear only in the story.
- **Maggie (V5.2):** each plate (1 / 2 / 3 per run) is used only when an error would trigger Chaos. It cancels that Chaos and resets the value to 0.
- **Flesh:** correct +2, error −1 (run Flesh never below 0), archive +10, clear +20, first clear +30. Upgrades cost 100, then 180.

## Code map
- **`src/Core`** (pure C#, unit-tested):
  - `Levels`: data record, bands
  - `Cards`: deck, band mix, `ArchiveCandidates`
  - `HeightRules`: `BandOf`, `Judge`, card geometry
  - `RoundSession`
  - also `Economy`, `SaveData`, `Localization` (StoryLine: speaker / mood / prop / cue), `VariantConfig`, `ResultRow`
- **`src/Game`:**
  - `MainScene`: title, front desk, flow, results board
  - `GameplayView`: HUD, tombstone column, spotlight, tutorial hooks
  - `Tutorials`: the CDD §L steps
  - `DialogueOverlay` (+ `PropView`): dialog box, hand arrow, prop frame
  - `StoryInteraction`: click N / drag / flip
  - `StaffRoom`: 5 frames, swipe
  - `Art52`: the V5.2 art: L1 sockets, X-ray, L3 skull tops, tombstones
  - also `CardView`, `Art`, `Views`, `Modals`, `Sfx`, `ResultLog`, `DevHarness`
- **`data/`:**
  - `story.json`: every CDD line ID, en + zh, with `mood` / `prop` / `cue`
  - `locale.json`
  - `variants.json`

## Logs (playtest)
- **`results.csv`:** one row per run. The columns are unchanged.
- **`events.jsonl`:** one line per event (CDD IV.B).
  - `measure_release` logs `measured`, `measured_band`, `true_band` and `true_cm`; `system_judgment` and `result` follow as their own events.
  - `insurance_used` logs each plate.
  - `archive_enter` logs the random candidate's look, value and signature.

## Placeholders (art still missing; see `ASSET_MAP.md`)
- **Props:** door gap / veil, invitation, rib tuning fork, cemetery notice, quote sheet, Mortimer's postcard, the trial → permanent sign, the folded reject card (drawn from an L1 face), and the blank back of Morta's postcard (text drawn by the UI).
- **Variants:** every character has one image; the mood variants (guilty / cry / smile / excited / plates) reuse it.
- **L3:** the hat / tall-hair distractor is drawn in code, and so is the Mismeasured stamp.
- **Audio:** every hook is a synthesized tone in `Sfx`; music is silent.
