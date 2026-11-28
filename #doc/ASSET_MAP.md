# Asset map (v8)

> v8 keeps every V7C asset below. Changes in v8:
> - Level 1 = eye-count portraits (unchanged).
> - **Level 2 is now ribs** (procedural placeholder torso, `Art.DrawTorso` / `Art.DrawRibItems`). The V7C height sprites moved to **Level 3**.
> - Level 3 sprites are scaled to the **skull top** (`Art.ZombieSkull`, estimated per sprite), not the hair top, and the on-card height guide was removed (it gave the answer away). The scale + marker are drawn by `Art.DrawScale` / `Art.DrawMarker`.
> - `client_1.png` is Zombella (dialogue + L1 play); `aunt.png` is Aunt Morta (title, reception, dialogue).
> - `service_card.png` now shows Edgar (portrait box) and Maggie's plates instead of "TBD".
> - Directions follow the GDD: left = MORE, right = LESS (V7C had them the other way round).

---


v7C merges two builds. **Level 1** is v7A (count the eyes). **Level 2** is v7B (measure the height). Both levels share the backdrop (`office.png`) and the client portrait (`aunt.png`); each level has its own card art.

## Level 1: count the eyes (from v7A)

Source art lives in `#doc/assets/`; Godot skips that folder (`#doc/.gdignore`). The art the game uses is copied into `assets/` and loaded with `Art.TryTex("<file>")`. When a file is missing, the game falls back to v7's procedural drawing.

| File | Used? | Where | Notes |
|---|---|---|---|
| `office.png` (1672x941) | yes | Home and play backdrop (`Backdrop.Create`, Views.cs) | Fills the 1920x1080 screen (aspect-cover). A 35% plum shade sits on top so panels stay readable. |
| `aunt.png` (1024x1536) | yes | Home, left side. In play: left-column client portrait (`NpcView.Portrait`, name "Aunt Morta" / 莫塔姨妈) | Framed 2:3. |
| `zombie-eyecount-1.png` (541x708), `zombie-eyecount-2.png` (561x719), `zombie-eyecount-3.png` (541x688) | yes | Card faces for the normal deck and the True Corpse (`Art.DrawCastFace`) | Designer portraits, each with **4 empty eye sockets** painted in. `LookId % 3` picks the portrait (level 1 looks are 0-2); looks 3-5 are the same portraits mirrored, which only happens for True Corpses. Each is shown head and shoulders: a 370x511 source crop (`Art.CastCrops`) fills the 420x580 photo. |
| `cast-edgar.png`, `cast-iris.png`, `cast-mina.png`, `cast-silas.png` (1254x1254) | no | (earlier Level 1 faces) | Replaced by the eye-count portraits; kept in `assets/` for reference. |
| `eye.svg` (39x39) | yes | The eye with a pupil: drawn into a socket (`Art.DrawEyeTex`) and used for the right-hand reference icon | Imported with `svg/scale=4` and mipmaps so it stays sharp at about 40-55 px. |
| `portraits.png` | no | n/a | No longer used; the cast art replaced it. |
| `intro-board.png` (1580x1219) | yes | Tutorial start board (`GameplayView.TutIntro`), all three levels | Shown at 960x741 over the phone with a UI-rendered "Tutorial" / 教程 label; slides in from the left, holds 1 s, slides out right (fades with reduced motion). Design ref: `ui-overhaul/designer-annotation/tutorial-ui-ref*.png`. |
| `screenshot.png` | reference only | n/a | Look and layout reference: cream phone screen, plum panels, dusty-rose borders, pastel direction pills, aunt on the left. |

### Counting stays authoritative
The cast art never decides a count. All four sockets are painted empty. `CardView` draws `eye.svg` only for items in `CardSpec.Items` whose kind is `EyePupil`. `EyeEmpty` items draw nothing, so the painted empty socket shows.

Painted socket centres and eye diameters (source px, from `Art.CastSockets`). Each centre sits in the visible white of its socket, measured by scanning the white socket blobs. Slot order is 0 = upper-left, 1 = upper-right, 2 = lower-left, 3 = lower-right:

| portrait | crop (x, y, w, h) | slot 0 | slot 1 | slot 2 | slot 3 | eye |
|---|---|---|---|---|---|---|
| eyecount-1 | (45, 0, 370, 511) | (157,236) | (295,211) | (164,286) | (301,266) | 34 |
| eyecount-2 | (70, 20, 370, 511) | (175,285) | (287,243) | (193,337) | (313,291) | 34 |
| eyecount-3 | (85, 0, 370, 511) | (178,264) | (299,216) | (196,295) | (313,251) | 32 |

The eye is drawn at the listed diameter, scaled to the card (420/370 ≈ 1.135). To add a portrait, measure its four sockets and add one row to `CastFiles` / `CastSockets` / `CastCrops`. `-- --shots` saves `l1_00_cast_gallery.png` for checking alignment.

With 3 portraits, a "4 pupils" card (every socket filled) has only one layout per face. So two of those within six cards can share a face: the deck relaxes appearance there, never the answers.

### Discovery fill
The pink fill rises inside the card as discovery goes 0→10. Over the art it is 40% opaque, with a 6 px border whose colour deepens per tier: rose → hot pink → wine → crimson. Once discovery is above 0, the card's own border takes the same colour and thickens from 4 to 6 px.

The palette constants are in `src/Game/UiKit.cs`:
- room panels: `Panel`, `Frame`, `Accent`, `Gold`
- phone screen: `Cream`, `PhoneInk`, `PhoneDim`, `Wine`, plus the `*Dark` feedback colours used on the cream screen

## Level 2: measure the height (from v7B)

| File in `assets/` | Source (`#doc/assets/`) | Where | Notes |
|---|---|---|---|
| `zombie-1.png` (580x1024, RGBA) | `Neon Gothic Zombie Chibi Duo 1.png` | Level 2 card, look 0 (`Art.DrawZombie`) | Visible bounds (alpha > 40): (15,9)-(574,1015) |
| `zombie-2.png` (520x1024, RGBA) | `Neon Gothic Zombie Chibi Duo 2.png` | Level 2 card, look 1 | Visible bounds: (20,8)-(488,1015) |
| `zombie-3.png` (488x1024, RGBA) | `Undead Goth Character Trio 1.png` | Level 2 card, look 2 | Visible bounds: (9,6)-(488,1017) |

### Height on the card
These values are in `src/Core/HeightRules.cs` and shared by drawing, judging and tests.
- **Card and floor:** the card is 420x580 px. The feet stand on the floor line at card y = 560.
- **Scale:** **2.5 px per cm**, so a zombie's head top is at `560 - height * 2.5`, and 210 cm = 525 px.
- **Sprite fitting:** each sprite is scaled so its visible bounds (top of hair or bow to the soles) span exactly `height * 2.5` px. It keeps its aspect ratio and is centred horizontally.
- **Heights dealt** (`HeightBands`):
  - match: 175–185
  - first 6 cards: short 150–165, tall 195–210
  - after that: short 160–172, tall 188–200
  - Non-matches are always at least 3 cm outside the range.

### On-card height guide
`Art.DrawHeightGuide` draws a guide under the zombie on every card:
- a slim **ruler** on the left edge, with ticks every 10 cm from the floor, labels at 150 and 200, and green ticks at 175 and 185 for the target range.
- a **marker at this zombie's height**: a dashed line across the card at its head line, plus a label on the ruler with the height in cm.

### Measuring
- **Hold W** (keyboard alternative): the rectangle grows up from the feet line at `MeasureKeyCmPerSec` (180 cm/s). Releasing W locks it, with the same judging as a mouse drag. A tap shorter than 20 px is ignored.
- **Drawing the rectangle:** the player presses anywhere on the card and drags up. The rectangle's **bottom always snaps to the feet (floor) line**; only its top follows the pointer and can't go below the feet. Its width follows the drag, with a 60 px minimum. A drag of less than 20 px, or a rectangle shorter than 20 px, is ignored. One measurement per card.
- **Judging** (`HeightRules.Measure`): the rectangle is **accurate** when its top is within ±`MeasureToleranceCm` (5 cm = 12.5 px) of the head line **and** its bottom is within ±5 cm of the floor line.
- **Label:** the label shows the **rectangle's own height** in cm (rounded):
  - green rectangle + ✓ when accurate
  - red rectangle + ✗ when not
- **Fading:** the rectangle and label fade after `MeasureShowSeconds` (1.2 s). The measurement still counts after that.
- **Sending:** ←/↑/→ or the TALL / MATCH / SHORT buttons are accepted only after measuring. An inaccurate measurement fails the card in any direction: it's a wrong answer, discovery resets and chaos +1.

### Tunables (`data/variants.json`)
`HeightMatchMin`, `HeightMatchMax`, `MeasureToleranceCm`, `MeasureShowSeconds`, `MeasureKeyCmPerSec` and `DiscoveryCardSeconds` (Level 2 default 5 s) can all be overridden per variant, shared or in the variant's `"L2"` section.

## UI overhaul (designer assets, in-round screen)
Source: `#doc/ui-overhaul/` (assets, designer notes, layout examples). Copied to `assets/ui/` (the 2000x2000 folders and brains were downscaled; `background.png` to 1920x1080). Loaded with `Art.Ui("<file>")`. Each one falls back to the old procedural drawing when it is missing.

| File in `assets/ui/` | Where (`MiniGameView` unless noted) |
|---|---|
| `background.png` | Full-screen room behind every screen (`Backdrop.Create`, light 12% shade) |
| `time_icon.png` | Heart next to the main time, top-left. It beats once a second, twice a second in the last 10 s |
| `client_1.png` | Client portrait, left (replaces Aunt Morta in play; Home keeps Aunt) |
| `service_card.png` | Today Service card, bottom-left, with "TBD" (the staff feature doesn't exist in v7C) |
| `card_frame.png` | Card frame around the 420x580 photo (`Art.DrawCardFrame`, 9-slice at 0.55; photo window = source (97,92)-(641,774)). Discovery fills the mat pink from the bottom, deeper per tier |
| `up_arrow.png`, `left_arrow.png`, `right_arrow.png` | Clickable direction buttons (Level 3: dimmed, not clickable) |
| `arrow_condition_indicator.png` | Label under each arrow: `Less / Match / More` on every level (zh 更少 / 匹配 / 更多) |
| `combo_time_bar_fire.png`, `combo_time_bar_bg.png` | Combo time bar under the card. Normal play: the card's answer window. True Corpse: the archive timer. The 10 dots above it show discovery (True Corpse: taps) |
| `flesh_earned.png` | Flesh score panel; a lime "+N" pops at its top-right on each gain |
| `archive_frame_empty.png`, `archive_frame_filled.png` | Archive folders; a filed candidate's card art is clipped into the filled folder's photo slot |
| `requirement_indicator.png` | Goal banner (eye jar + "3 eyes") for Level 1. L2/L3 use a placeholder panel (ruler + figure + "175–185 cm") because the jar is eye-specific |
| `chaos_brain_empty/filled/active.png` | Chaos brains: grey = no error, pink = one per wrong, all green when chaos starts; the green ones disappear as the chaos time runs out |

## Combo mode (True Corpse)
Behaviour from `designer-annotation/card-frame-ui-note.txt`:
- Combo mode starts with only the combo frame and the SPACE key.
- Each tap (Space or a click on the card) shows the blue splash behind the key and reveals the VFX pieces in numeric order.
- The 10th tap shows all of them (= `full-combo-frame-example.png`).
- Piece i of K appears at tap ceil((i+1)·10/K). With K = 7 that is taps 2, 3, 5, 6, 8, 9 and 10.
- The finished frame holds for 0.3 s, then the next card is dealt and the True Corpse flies into its folder.

| File in `assets/ui/` | Where (`Art.DrawCombo*`, drawn by `CardView` when the card is a True Corpse) |
|---|---|
| `card_combo_frame.png` (742x874) | Combo frame around the photo (9-slice like `card_frame`; photo window = source (90,96)-(633,775)) |
| `card_combo_space_key.png` | SPACE key under the photo, from the start; it dips on each tap |
| `combo_vfx_space_key.png` | Blue splash behind the key, from the first tap; it bounces on each tap |
| `combo_vfx_0.png` .. `combo_vfx_6.png` | Pieces, placed as in the full example: 0 small heart + spark, 1 two hearts (left), 2 small star (right), 3 big spark (left), 4 two big hearts (top-right), 5 skeleton cupid (top-left), 6 anatomical heart (bottom-right). `combo_vfx_7..9` have reserved slots and are picked up automatically if added |

Positions are in the example's coordinates (`Art.ComboPieceAt`, the frame at (255,115,745,885) in `full-combo-frame-example.png`) and mapped onto the card's frame. The True Corpse card is shown at 0.85 scale so the cupid, hearts and splash fit between the title and the combo time bar. The discovery dots are hidden in combo mode.

