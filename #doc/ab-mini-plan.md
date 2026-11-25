# ZINDER A/B mini build: Round 1 only

> **Start here.** This brief is self-contained. Read it fully before writing code.
> Source prototype (read-only reference): `C:\YUAN\ProgramProj\CDM\project-zinder\project-zinder-v7`
> (called **v7** below). New workspace (suggested): `C:\YUAN\ProgramProj\CDM\project-zinder\zinder-ab-mini`.

## 1. Goal
A small Windows build for A/B testing game mechanics. It contains only Round 1 (counting eyes with pupils):

Home screen -> **Play** -> 3-2-1 countdown -> Round 1 starts immediately -> scoreboard -> back to Home.

Not included:
- no story, dialogue or intro
- no tutorial
- no staff lounge, upgrades or store
- no staff passives
- no save progression or wallet

Every play deals a freshly randomized deck: a new seed each time, recorded in the log.

## 2. Tech stack
- **Godot 4.7.2 .NET (mono)**: `C:\YUAN\TOOLS\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`
  - console variant: `..._console.exe`
  - export templates `4.7.2.stable.mono` are already installed
- **.NET 10 SDK** is installed. Target `net8.0` with `<RollForward>LatestMajor</RollForward>`, as in v7.
- C# only. No NuGet packages needed (v7's ClosedXML text tool is **not** carried over).
- 1920x1080 base resolution, `canvas_items` stretch, `keep` aspect, window 1600x900 (copy from v7 `project.godot`).

## 3. Rules (Round 1, as implemented in v7)
Numbers live in `src/Core/GameConfig.cs` and `src/Core/Levels.cs` (level 1).

| Rule | Value |
|---|---|
| Target | eyes **with pupils**; empty sockets don't count. 4 fixed sockets per face, 2 / 3 / 4 pupils per card |
| Answer | more than 3 -> LEFT (MORE), exactly 3 -> UP (EQUAL), fewer than 3 -> RIGHT (LESS) |
| Input | drag the card 90 px or more (short or downward drags snap back), arrow keys (no key-repeat), or on-screen buttons |
| Main time | 75 s. Frozen during the True Corpse phase and pause |
| Discovery | 10 correct -> True Corpse. **Each card must be sorted correctly within 3 s of becoming ready, or discovery resets to 0.** A wrong answer also resets it (once per card; the card stays playable) |
| True Corpse | rainbow card; 10 clicks / Space presses within 5 s (timer starts after the entrance animation). Success = filed. Timeout = not filed, no penalty |
| Goal | file 4 -> round won. Main time 0 with fewer than 4 filed -> round over (time up) |
| Chaos | each wrong answer +1. At 3: petal disturbance for 3 s, then 2 s recovery (no gain). Never ends the round. Petals: 22 petals, 28-48 px, alpha 0.9, clipped to the card area |
| Deck | hidden batches of 6 (2 less / 2 equal / 2 more), run limits, first 6 cards easier. See `Cards.cs` (`DeckGenerator`, `TrueCandidatePool`) |
| **Score = round Flesh** | +1 per correct sort, +5 per filed True Corpse, +20 if the round is won. Wrong answers earn 0 and cost 0. No first-clear bonus, no wallet |

## 4. What to reuse from v7 (copy, then trim)
Copy each file and keep its namespace (`Zinder.Core` / `Zinder.Game`), so diffs against v7 stay readable.

**Core** (`src/Core`, pure C#, no Godot types; keep as a separate project, as in v7):
- `GameConfig.cs` - all numbers. Remove the staff arrays. **Turn the tunables into a variant-overridable config** (see section 7).
- `Levels.cs` - keep `LevelDef`; only level 1 is used. Other levels can stay or be deleted.
- `Cards.cs` - unchanged: `CardSpec`, `DeckGenerator`, `TrueCandidatePool`, items/answers.
- `RoundSession.cs` - the whole round state machine (`Submit`, `MarkCardReady`, `Tick`, `ArchiveTap`, chaos, `BuildResult`).
  - Construct with `new StaffLevels(0, 0)`, so the coroner and chef are inert.
  - Optionally delete the staff code.
- `Localization.cs` - keep `Loc` only (drop `StoryBook`), with a trimmed `data/locale.json`.
- **Not needed:** `Economy.cs` (score is computed in a tiny `MiniScore` helper), `SaveData.cs` (no progression).

**Game** (`src/Game`, Godot layer):
- `Art.cs` - procedural drawing.
  - Keep `DrawCandidateBody` / `DrawItem` (eyes), the card frame, the rainbow True Corpse card, `DrawFleshIcon` and `DrawFolder`.
  - The NPC, prop and level 2/3 item drawing can go.
- `CardView.cs` - unchanged (discovery fill, stamps, rainbow, dimming).
- `Views.cs` - keep `Painter` and `ChaosOverlay` (petals). `NpcView` is optional, for a client portrait.
- `UiKit.cs`, `Sfx.cs` (synthesized tones), `Modals.cs` (keep `Open` / `Choice` / `Menu` / `AnyOpen`). Drop `Settings` or keep a minimal one.
- `GameplayView.cs` - **strip down** into `MiniGameView`. Keep:
  - the phone layout, the three direction buttons, drag / keys / buttons -> `TrySubmit`
  - the 3 s card-timer bar, round Flesh counter + `FleshGain` fly tokens, feedback flashes
  - the True Corpse present / tap / file / leave flow, the archive folder thumbnails, the chaos panel
  - the right-hand target + recognition hint
  - the pause menu (Resume / Quit to home)

  Remove: the tutorial hooks and `Mode.Tutorial`, the speech bubble and `Say(...)` story lines, the staff panel and coroner/chef display, the Settings entry in pause, and the retry-forfeit confirm (replace it with "Quit to home?").
- `GameRoot.cs` -> `MiniRoot` autoload: theme / font (SystemFont + CJK fallbacks), Loc, Sfx, `NewSeed()`, variant + logger. No save, no story.
- `ReceptionScene.cs` -> **not copied**. Write a new `MiniMain` scene: home, countdown, round, scoreboard.
- Use `ShotRunner.cs` / `AutoPlayer.cs` as patterns for a small dev harness (`-- --shots`, `-- --autoplay`) that drives real input events. Keep the round-related checks from v7 `ShotRunner.VerifyLevel`.

**Tests:** copy `tests/Zinder.Tests` and keep the deck, round, archive, chaos, deadline and card-window tests for level 1. Drop the economy, save, story and text tests.

## 5. Screens and flow
One main scene `scenes/Main.tscn` (script `MiniMain`) with layers:

1. **Home:**
   - game title and subtitle, a big **Play** button, a small language toggle (EN / 中文), **Quit**
   - background from the provided assets (section 6)
   - optionally a "Last score: N" line for the current session
2. **Countdown:** 3-2-1 (`GameConfig.CountdownSeconds`), over the play layout.
3. **Round:** `MiniGameView.RunRound(Levels.Get(1), MiniRoot.NewSeed())`.
   - No tutorial; it starts immediately.
   - Esc pauses: Resume / Quit to home. A quit is logged with `reason=quit` and shows no scoreboard.
4. **Scoreboard** (modal on the round result):
   - title: Commission complete / Time's up
   - **big score: "Flesh earned: N"**
   - breakdown: correct sorts +N, True Corpses filed +5xK, clear +20 (if won)
   - stats: filed K / 4, accuracy, correct / wrong, time left, discovery resets, archive timeouts
   - buttons **Home** and **Play again**
   - auto-return to Home after 20 s without input
5. Back on Home, the next Play deals a new random deck.

## 6. Art assets and style
- The Codex-generated assets from the older web prototype will be in **`docs/assets/`** of the new workspace.
  - There is also a **UI style screenshot** of the old version there.
  - The screenshot is **for look and layout only**. It does not show every v7 feature (3 s bar, round Flesh, chaos panel, etc.), so keep v7's feature set.
- The same family of PNGs exists in the older web prototype at
  `C:\YUAN\ProgramProj\CDM\project-zinder\project-zinder-v6\ZINDER-Complete-Source-Code\dist\assets`:
  - `office.png`, `aunt.png`, `portraits.png`, `cast-*.png`
  - the prompts are in `...\ZINDER-Complete-Source-Code\ART-PROMPTS.md`
  - use these if `docs/assets` is missing anything
- If `docs/assets` is empty or missing when you start, ask the user for it before step 6 (steps 1-5 don't need it).
- **First task in the new workspace:** list `docs/assets`, view every image and the screenshot, then write a short asset map in `docs/ASSET_MAP.md` (file -> where it is used). Likely uses:
  - office / backdrop -> home and play backgrounds
  - client portrait -> left column in play
  - phone frame / panels -> styled to the screenshot's palette
- **Counting must stay authoritative.** Whatever is drawn on a card must come from `CardSpec.Items`, as in v7.
  - Don't use art with baked-in eyes as the card face.
  - Use an eyeless head/body sprite (or v7's procedural candidate) and draw the 4 sockets / pupils from the spec on top, in v7's fixed socket positions.
  - Keep empty sockets visually distinct from pupil eyes.
- Load textures with `GD.Load<Texture2D>("res://assets/...")`, and keep v7's procedural drawing as the fallback when a texture is missing.
- Keep the v7 palette constants in `UiKit` and adjust them to the screenshot.

## 7. A/B variants and logging
- **Variant id** comes from the first match of:
  - command line `-- --variant=B`
  - the file `variant.txt` next to the exe
  - default `A`
- It is shown faintly in a corner of the home screen.
- **`variants.json`** (shipped in `data/`) overrides tunables per variant, for example:
  ```json
  {
    "A": {},
    "B": { "DiscoveryCardSeconds": 4.0, "ChaosMax": 4, "MainSeconds": 75 }
  }
  ```
  - Implement `GameConfig` tunables as static properties with defaults, filled from `variants.json` at startup.
  - `RoundSession` / `Levels` already read everything through `GameConfig` / `LevelDef`.
  - Keep `MainSeconds` overridable via the level.
- **CSV log**, one row per finished or quit play, appended to `results.csv`:
  - in an exported build, next to the exe (`OS.GetExecutablePath()` dir); otherwise `user://results.csv`
  - fall back to `user://` if the exe dir isn't writable
  - columns: `timestamp_utc, session_id, variant, seed, reason(won|timeup|quit), score_flesh, correct, wrong, accuracy, filed, archive_attempts, archive_timeouts, discovery_resets, chaos_triggers, time_left_s, play_seconds`
  - write a header if the file is new
  - all values come from `RoundSession` / `RoundResult`; add `DiscoveryResets` and `ChaosTriggers` to `RoundResult` if they aren't there

## 8. Project layout (new workspace)
- project.godot / ZinderAB.csproj / ZinderAB.sln
- `data/locale.json`: only the keys used by home, round HUD, scoreboard and pause (en + zh)
- `data/variants.json`
- `docs/assets/`: provided art and screenshot. Copy the used ones into `assets/` (Godot imports them)
- `docs/ASSET_MAP.md`
- `scenes/Main.tscn`
- `src/Core/`: GameConfig, Levels, Cards, RoundSession, Localization, MiniScore, Zinder.Core.csproj
- `src/Game/`: MiniRoot, MiniMain, MiniGameView, CardView, Art, Views, UiKit, Modals, Sfx, ResultLog, DevHarness
- `tests/Zinder.Tests/`
- `export_presets.cfg`: Windows Desktop, `export/windows/ZinderAB.exe`, `exclude_filter="*/bin/*, */obj/*, export/*, tests/*, docs/*"`

`.gitignore`: same as v7 (.godot/, bin/, obj/, export/).

Lessons from v7 to keep:
- Never use `ZIndex` on gameplay widgets. Order with tree position, so modals always cover them.
- Hide the direction buttons while `Modals.AnyOpen`.
- Grabbing a dragged prop must kill its running tween.
- The game runs at hundreds of fps, so dev harnesses must wait on time or state, not frame counts.
- Clear the fly-token layer (`_fx`) on level setup.

## 9. Build steps
1. Scaffold the project (copy `project.godot` settings, csproj and sln pattern from v7), add `.gitignore`, `git init`.
2. Copy and trim Core, then add `MiniScore` and variant-overridable `GameConfig`. Port the level 1 tests; `dotnet test` passes.
3. Copy the Game files, write `MiniRoot` (autoload) and `MiniGameView`; get the round playable from a temporary scene.
4. Build `MiniMain`: home -> countdown -> round -> scoreboard -> home, plus pause and quit.
5. `ResultLog` (CSV) + variant loading.
6. Do the asset map, then reskin to the screenshot style with the provided assets (procedural fallback stays).
7. Dev harness `-- --shots`, which does all of these, then `-- --autoplay` (5 plays in a row):
   - screenshots of home / play / chaos / True Corpse / scoreboard
   - input checks
   - seed differs between two plays
   - a CSV row written
8. Export Windows release to `export/windows/` and smoke-test the exe with `-- --shots`.

## 10. Acceptance checklist
- Home shows only Play (+ language, Quit). Play starts Round 1 after 3-2-1, with no dialogue or tutorial.
- No narrative, tutorial, lounge, store, staff or wallet anywhere.
- Rules match section 3 exactly, including the 3 s window, chaos petals and True Corpse filing.
- The round ends at 4 filed or 75 s. The scoreboard shows round Flesh (+1 / +5 / +20) and stats, then returns Home (button or 20 s).
- Two consecutive plays have different decks (different seed). The seed is logged.
- One CSV row per play with the variant id. Changing the variant changes behaviour per `variants.json`.
- Card art always matches the counted items. The right-hand reference is never covered.
- No UI element draws over modal text. Readable at 1280x720 and 1600x900.
