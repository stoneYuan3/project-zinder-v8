# Asset map (v8.2, CDD V5.2)

The art batch `#doc/asset-1201/assets` is imported into `assets/v52/<area>/`.
- **Import:** a script trims transparent margins and downscales each image (backgrounds to 1920x1080, characters to 1300 tall). File names become ASCII.
- **Loading:** code loads the files with `V52.Tex("<area>/<file>")` (`src/Game/Art52.cs`).
- **Fallback:** a missing file falls back to the older V7C art or to procedural drawing, so new art can be dropped in under the same name.
- **Older art:** the V7C files in `assets/` and `assets/ui/` are still used for the in-round HUD: arrows, labels, the card frame, the combo frame / VFX, the Flesh panel, the archive folders and the chaos brains. That art matches `MAIN GAMEPLAY/LAYOUT.PNG`.

## Backgrounds (`assets/v52/bg`)

| File | Source | Used for |
|---|---|---|
| `office.png` | `backgrounds/office.png` | Front desk between chapters, dialogue and interactions. The folder stack (3 cream + Morta's magenta) is the clickable request entry, hotspot `MainScene.FolderStack`. |
| `play.png` | `MAIN GAMEPLAY/IMG_1260.PNG` | In-round room (darker office with the desk). |
| `title_closed.png` / `title_open.png` | `backgrounds/starting-screen-bg-0/1.png` | Title door with the CLOSED / OPEN sign. The button layout follows `starting-screen-reference.png`; `button 1` / `button 2` are the normal / hover tapes. |
| `results.png` | `backgrounds/关卡结算界面.png` | Results board. NEW! is painted in, so the board colour covers it when nothing unlocked. |
| `staff_room.png` | `staff room/staff room background.PNG` | Staff room; the layout follows `员工界面.png`. |

## Characters (`assets/v52/char`)
- **Mapping:** `morta` (AUNT 2), `zombella` (level 1/client 1), `zombella_play` (level 1/in game client, used in the left column during play), `calla`, `mortimer`, `edgar`, `maggie`.
- **Partners:** `s1`–`s3` (the L1–L3 soulmates, shown in the prop frame after a level).
- **Variants:** each character has one image. The CDD mood variants (Morta guilty, Zombella cry, Calla smile, Mortimer smile, Edgar excited, Maggie with plates) are still missing; `mood` is stored per line in `story.json` and drawing ignores it for now.

## Level art
- **L1** (`l1/cand_1..3.png` = sources `L1 candidate 1`, `3`, `4`):
  - Full-body candidates cropped to the face (`V52.FaceCrop`). Each has **5 painted sockets** (`V52.Sockets`, measured by scanning the white socket blobs): 0 upper-left, 1 upper-right, 2 lower-left, 3 lower-right, 4 chin.
  - A pupil is drawn only where the card data has one, so counting stays authoritative.
  - `L1 candidate 2` is not used: its eyes are painted in.
- **L2** (`l2/xray_4/5/6.png` = `L2 candidate1` (4 bright ribs), `candidate3` (5), `candidare2` (6)):
  - The images are used as delivered (user decision).
  - **Deviation from the CDD:** the target is 5 ribs (not 4), and the cards show 4 / 5 / 6 (not 3 / 4 / 5). The blood painted into the X-rays stays.
  - When the layered X-ray (base + 6 ribs + shadows + cracks, CDD VI.E) arrives, the target can go back to 4 with 3 / 4 / 5 cards.
  - Chaos "Encore" draws `l2/blood_1.png` (L2 chaos 2, about 4 % opaque) over the X-ray. `blood_2` (chaos1, 37 %) is imported but unused because it breaks the 15 % cap.
- **L3:**
  - `l3/cand_1..6.png` (L3 candidate 1–6) are scaled so the **skull top** sits at the height (`V52.SkullTop`, offset below the hair per sprite).
  - `l3/tombstone.png` is stacked 5× beside the card, 40 cm each, with band lines and the target glow drawn by code.
  - The tall hat / tall hair distractor is drawn in code until art exists.

## HUD (`assets/v52/hud`)
- **Goal icons:** `goal_l1` (EYES jar), `goal_l2` (PLATE). L3 uses the tombstone. L1 keeps the V7C jar banner; L2 / L3 draw the same torn banner in code.
- **Imported for a later HUD pass:** `brain_*`, `archive_*`, `flesh_*`, `heart`, `tag`, `new`. The current HUD still uses the matching V7C files.

## UI chrome (`assets/v52/ui`)
- **Buttons:** `button` / `button_hover` are every button in the theme (9-sliced tape; hover = blue / lime).
- **Dialogue:** `dialog_box` is the dialog panel with the name tab; `dialog_box_player` (v8.6, from Drive `dialog box2.png` 3382×1902: alpha bounds 293,406 2825×1016 scaled to 1312×472 at 2,4 on a 1318×480 canvas, matching `dialog_box`) is shown while the player speaks; `hand` is the continue arrow.
- **Prop display:** `note` is the prop display frame.
- **Folders:** `folder` is the request folders and the staff upgrade panel; `folder_special` is Morta's 4th folder. Labels and stamps are drawn by the UI.
- **Staff room:** `polaroid` is the five portrait frames. A locked portrait is converted to greyscale in code.

## Staff room (`assets/v52/staff`)
`edgar_desk`, `maggie_desk` (each drawn behind its staff member); `plate_1..3` are imported, and the plates on the Today's Service card are still drawn in code.

## Props (`assets/v52/prop`)
- **L1:** `handkerchief` (click 3×), `family_photo` (ending, flips to a UI-drawn back).
- **L2:** `xylophone` + `mallet` (drag), `tape` (ending, plays the duet).
- **L3:** `coffin_lid` + `nameplate` (drag; "Room for two" is drawn by the UI), `nail` (click 3×), `coffin_sketch` (L3OPEN12).
- **Ending:** `ring` (INTRO11 / END10), `postcard_front` (Ghoulywood postcard). `postcard_back` (ZINDERPOSTCARD1) is imported but unused: the CDD asks for a blank back, and END15 is UI text.

## Still missing (placeholders: a labelled paper in the prop frame, or code drawing)
- **Props:**
  - door gap / veil
  - invitation (A-PR14)
  - rib tuning fork (A-PR24)
  - cemetery notice (A-PR36)
  - quote sheet (A-PR35)
  - Mortimer's postcard
  - trial → permanent sign (A-PR44)
  - the folded reject card (drawn from an L1 face)
  - blank back of Morta's postcard
- **Request folders:** closed / open / stamped states (all drawn from `folder.png` + UI text).
- **Characters:** all mood variants; a Maggie full-body art separate from her dialogue art (the same image serves both).
- **L2:** the layered X-ray (CDD VI.E); S2 with four, or now five, visible ribs.
- **L3:** hat / tall-hair distractor art and the Mismeasured stamp art.
