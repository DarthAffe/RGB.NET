# Keyboards

## Units and rows
- 1u is 19.05 mm, the distance from one key to the next. Layouts use the full distance, so neighboring keys touch: a LED is the area of its key, not the keycap.
  On a photo the top of a keycap is smaller than the key and often not centered in it, as the front of the keycap is visible too.
  Place the rows by the outer edges of the keycaps and the pitch, not by the centers of the keycap tops.
- Write keyboards as rows: one `row` per row of keys, widths and gaps in units. The rows are 1u apart.
- Most full-size and tenkeyless keyboards have a gap of 0.5u between the function row and the number row.
  In their function row Escape is followed by a 1u gap, then F1–F4, a 0.5u gap, F5–F8, a 0.5u gap and F9–F12.
  Many keyboards differ, like a gap of a few mm above the number row or F-key blocks 2/3u apart: measure these gaps, don't take them from here.
- The blocks are 0.25u apart: the main block is 15u wide, the navigation block 3u and the numpad 4u.
- Compact keyboards (75%, 65%) often have no gaps, extra keys like a macro column or media keys are placed where they are.
- To check the unit of a keyboard, measure from the left edge of the first key of a long row to the left edge of its last key and divide by the number of keys minus one.
  Most keyboards are 19.05 mm. If it is more than about 0.1 mm off, which is 1.5 mm over 15 keys, set `unit`, like `"unit": 19`.
- The presets `keyboard`, `keyboard-tkl` and `keyboard-60` (`rgbnet-layout new`) are complete keyboards with an ISO variant.
  Keep the variant if the model is sold with ANSI and ISO keys. A model with one physical layout needs no variants: its keys are the base, also if they are ISO.

## ANSI
The main block, every row is 15u wide. Keys are 1u unless a width is given.

| Row | Keys |
|---|---|
| Number | `Keyboard_GraveAccentAndTilde`, `Keyboard_1` – `Keyboard_0`, `Keyboard_MinusAndUnderscore`, `Keyboard_EqualsAndPlus`, `Keyboard_Backspace` 2u |
| Tab | `Keyboard_Tab` 1.5u, `Keyboard_Q` – `Keyboard_P`, `Keyboard_BracketLeft`, `Keyboard_BracketRight`, `Keyboard_Backslash` 1.5u |
| Caps | `Keyboard_CapsLock` 1.75u, `Keyboard_A` – `Keyboard_L`, `Keyboard_SemicolonAndColon`, `Keyboard_ApostropheAndDoubleQuote`, `Keyboard_Enter` 2.25u |
| Shift | `Keyboard_LeftShift` 2.25u, `Keyboard_Z` – `Keyboard_M`, `Keyboard_CommaAndLessThan`, `Keyboard_PeriodAndBiggerThan`, `Keyboard_SlashAndQuestionMark`, `Keyboard_RightShift` 2.75u |
| Bottom | `Keyboard_LeftCtrl`, `Keyboard_LeftGui`, `Keyboard_LeftAlt` 1.25u each, `Keyboard_Space` 6.25u, `Keyboard_RightAlt`, `Keyboard_RightGui` (or `Keyboard_Function`), `Keyboard_Application`, `Keyboard_RightCtrl` 1.25u each |

The bottom row differs the most between keyboards, like 1.5u, 1u and 1.25u keys around a 6.5u space. Measure it.

- Function row: `Keyboard_Escape`, `Keyboard_F1` – `Keyboard_F12`, then `Keyboard_PrintScreen`, `Keyboard_ScrollLock` and `Keyboard_PauseBreak` above the navigation block.
- Navigation block: `Keyboard_Insert`, `Keyboard_Home`, `Keyboard_PageUp` in the number row, `Keyboard_Delete`, `Keyboard_End`, `Keyboard_PageDown` in the tab row,
  `Keyboard_ArrowUp` in the shift row above `Keyboard_ArrowDown`, and `Keyboard_ArrowLeft`, `Keyboard_ArrowDown`, `Keyboard_ArrowRight` in the bottom row.
- Numpad: `Keyboard_NumLock`, `Keyboard_NumSlash`, `Keyboard_NumAsterisk`, `Keyboard_NumMinus` in the number row,
  `Keyboard_Num7` – `Keyboard_Num9` and `Keyboard_NumPlus` (2u high) in the tab row, `Keyboard_Num4` – `Keyboard_Num6` in the caps row,
  `Keyboard_Num1` – `Keyboard_Num3` and `Keyboard_NumEnter` (2u high) in the shift row, `Keyboard_Num0` (2u wide) and `Keyboard_NumPeriodAndDelete` in the bottom row.
  Keys of a row are aligned at the top, so the tall keys are part of the upper row.

## ISO
ISO keyboards are ANSI with three changes, written as the `ISO` variant:
- The enter is tall: 1.5u wide in the tab row and 1.25u in the caps row, 2u high, with a path shape. `Keyboard_Backslash` is removed.
- `Keyboard_NonUsTilde` (`#` on UK keyboards) is left of the enter in the caps row.
- The left shift is 1.25u and followed by `Keyboard_NonUsBackslash` (`<`).

With the main block starting at x = 0.5u and the tab row at y = 3u:

```jsonc
{
  "format": 2,
  "type": "Keyboard",
  "leds": [
    { "row": { "x": "14u", "y": "3u" }, "leds": [ { "id": "Keyboard_Backslash", "w": "1.5u" } ] },
    { "row": { "x": "13.25u", "y": "4u" }, "leds": [ { "id": "Keyboard_Enter", "w": "2.25u" } ] },
    { "row": { "x": "0.5u", "y": "5u" }, "leds": [ { "id": "Keyboard_LeftShift", "w": "2.25u" } ] }
  ],
  "variants": {
    "ISO": {
      "remove": [ "Keyboard_Backslash" ],
      "leds": [
        { "id": "Keyboard_Enter", "x": "14u", "y": "3u", "w": "1.5u", "h": "2u", "shape": "M0,0 L1,0 L1,1 L0.166667,1 L0.166667,0.5 L0,0.5 Z" },
        { "id": "Keyboard_NonUsTilde", "x": "13.25u", "y": "4u" },
        { "row": { "x": "0.5u", "y": "5u" }, "leds": [ { "id": "Keyboard_LeftShift", "w": "1.25u" }, "Keyboard_NonUsBackslash" ] }
      ]
    }
  }
}
```

## JIS, ABNT and KS
These layouts add keys with the ids named after the USB keyboard usages. The widths of the space bar and the keys around it differ between keyboards, measure them.

- **JIS** (Japanese): the tall enter, `Keyboard_NonUsTilde` left of it and the long left shift without `Keyboard_NonUsBackslash`.
  `Keyboard_International3` (¥) is between `Keyboard_EqualsAndPlus` and a 1u backspace,
  `Keyboard_International1` (ろ, `\`) between `Keyboard_SlashAndQuestionMark` and a shorter right shift.
  The bottom row has `Keyboard_International5` (無変換, Muhenkan) left of a short space and `Keyboard_International4` (変換, Henkan) and `Keyboard_International2` (かな, Kana) right of it.
- **ABNT** (Brazilian): like ISO, plus `Keyboard_International1` (`/`, `?`) between `Keyboard_SlashAndQuestionMark` and a shorter right shift.
  Some have `Keyboard_NumComma` on the numpad, where the plus is split into two 1u keys.
- **KS** (Korean): like ANSI, plus `Keyboard_Lang2` (한자, Hanja) between the left alt and a shorter space and `Keyboard_Lang1` (한/영, Han/Yeong) after it.
  Korean keyboards without these keys are ANSI and need no variant.

## Other keys
- Media keys: `Keyboard_MediaMute`, `Keyboard_MediaVolumeDown`, `Keyboard_MediaVolumeUp`, `Keyboard_MediaPlay`, `Keyboard_MediaStop`, `Keyboard_MediaPreviousTrack`, `Keyboard_MediaNextTrack`.
- Macro keys: `Keyboard_Programmable1` – `Keyboard_Programmable64`. Function keys beyond F12: `Keyboard_F13` – `Keyboard_F24`.
- Keys and LEDs of the keyboard itself: `Keyboard_Brightness`, `Keyboard_WinLock`, `Keyboard_Profile`, `Keyboard_MacroRecording`, `Keyboard_LedProgramming`,
  indicators like `Keyboard_IndicatorCapsLock`, `Logo`, and `Keyboard_Custom1` – `Keyboard_Custom128` for everything else, like light bars.
- Which of these a keyboard has and which id an extra LED gets is decided by its device provider. Use the ids the device reports.

## Importing from keyboard-layout-editor.com (KLE)
`rgbnet-layout convert --from kle keyboard.json --vendor "Vendor" --model "Model"` imports the downloaded JSON or the raw data of KLE.
- Positions and sizes are taken as they are, with 1u = 19.05 mm. The keys are written as rows with gaps in units.
- Keys with a second rectangle (`x2`, `y2`, `w2`, `h2`), like the ISO enter, get a path shape. Decals are skipped.
  Rotated keys are placed unrotated with a warning, LEDs cannot be rotated.
- The device is as large as the keys. Set `w` and `h` to the real size and move the keys if the keyboard has a frame.

The legends become LED ids. A legend is compared as the set of its words, the case, the order, line breaks and HTML don't matter: `Caps Lock`, `caps\nlock` and `<b>Lock Caps</b>` are the same.
In this order:
1. A legend in the map: `--map legends.json` with a JSON object of legends and ids, like `{ "Fn": "Keyboard_Function", "Light": "Keyboard_Brightness" }`.
2. A legend that is a LED id, like `Keyboard_Escape` or `Logo`. To describe a keyboard as KLE yourself, use the ids as legends.
3. The table below. Letters, digits and F1–F24 are their key, digits on the numpad are the numpad keys.
4. A known part of a legend with more meanings, like `£ 3` is `Keyboard_3`. A letter wins over other parts, `U 7` is `Keyboard_U`.
5. The legend as a name, `Page Up` is `Keyboard_PageUp`.
6. A key without legend that is at least 3u wide is the space bar.

Legends with more than one id are given from left to right, after the keys with a clear legend: the first `Shift` is `Keyboard_LeftShift`, the second `Keyboard_RightShift`,
the first `Enter` the main enter and the second the numpad enter, digits of the number row come before the numpad.
A `|\` key right next to the left shift is `Keyboard_NonUsBackslash`.
Keys that match nothing become `Keyboard_Custom1`, `Keyboard_Custom2`, … with a warning that names their legend, map them or change the legend.

<!-- kle-legends -->
