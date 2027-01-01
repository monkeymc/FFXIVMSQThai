# Cutscene dialogue

Each line of a cutscene appears in Thai. Many quests use the same English, such as "I see.", and the Thai is the one written for the quest that is playing.

## Sub-features

- `cut-own-quest` the Thai comes from the cutscene's quest when that quest has the line.
- `cut-shared` a line that the quest lacks takes the Thai of any quest.
- `cut-repeated` a line that the quest says twice, such as "Welcome home!" in 2728, has the Thai of this one.
- `cut-speaker` the Thai fits who speaks: gender, rank, manner.
- `cut-narration` text without a box, in the middle of the screen, is Thai too.

## How to get to it (user POV)

- Play the quest.
- Replay it from The Unending Journey, the book in an inn room. It numbers the parts; `pick` prints the same numbers.

## Driving it with verify.py

Preconditions: the baseline.

- **Choose.** Run `$V pick --candidate <ref>`. It lists cutscene ids with quest and part.
- **Play.** Run `$V play last 2728`. It prints every line with speaker, English, Japanese and Thai, and no `DID NOT PLAY TO THE END`.
- **Own quest.** No line has the fault `the Thai is from another quest` or `the log says quest X, verify.py expected Y`.
- **Speaker.** Read the sheets and judge each line with `$V judge`.
- **Narration.** Run `$V play last 2760` for lines without a box.
- **Proof.** `$V report last` exits with 0 and `report.html` shows each line beside its picture.

## Gotchas

- Some lines in a cutscene's file are only heard, never shown. In 2728, 10 lines have English and the game shows 4. So `pick` can promise more changed lines than `play` gets.
- A quest can say the same English twice and need other Thai. The plugin takes the one that stands nearest, in the translation file, to the line shown before. At the very start of a cutscene there is no line before, so it can be the wrong one. `verify.py` names the other Thai in the fault; check that the speaker is the right one.
- A cutscene that asks the player something takes the first answer.
- The cutscene is known by its id, so a replay from the inn and a run at the title screen are matched the same way as the quest itself.
- Some cutscenes have no file of their own. They are matched as NPC talk.
- Quests of the three starting cities share cutscenes, such as 63. At the title screen and from the inn nothing says which of them is playing, so the plugin takes the first one that has the line. Only the quest itself shows the right one.
