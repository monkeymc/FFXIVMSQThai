# Text box

Thai is drawn inside the game's own talk box, in every style the game has, and nothing of the English is left behind it.

## Sub-features

- `box-styles` normal, shout, dragon, Ascian, machine and the others.
- `box-no-english` no English behind or before the Thai.
- `box-fit` a long line becomes smaller instead of being cut.

## How to get to it (user POV)

- Any line. The style follows the speaker.

## Driving it with the cutscene player

Preconditions: the baseline, and no game open, or it takes twice as long.

- **Unpack.** Run `unzip -q <evidence>/<run>/candidate.zip -d <an empty folder>`.
- **All quick styles.** Run the cutscene player's own check of text boxes on that folder; its README has the command. It prints `0 faults` and the path of `sheet.png`.
- **Fit.** Look at `sheet.png`: no line is cut, and none touches the frame.
- **Proof.** `sheet.png` and the printed result.

## Gotchas

- It uses the program of the zip, but the translations of another folder. It proves how text is drawn, not what it says.
- It takes a picture about every 4 seconds, so a shorter flash of English is missed. A run that fails once and passes once is a bug.
- The box at the title screen is larger than in the user's layout, so lines break elsewhere.
