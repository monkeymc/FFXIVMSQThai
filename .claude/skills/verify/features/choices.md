# Choices in cutscenes

When a cutscene asks the player to choose an answer, the question and the answers are in Thai. An answer without Thai of its own quest stays English.

## Sub-features

- `choice-question` the question takes the Thai of any quest. Nearly all of them are "What will you say?".
- `choice-answer` an answer takes only the Thai of its own quest. Another quest's can mean something else, and the player decides by it.
- `choice-mixed` answers in Thai and in English stand together when only some are translated.
- `choice-pointed` the answer pointed at has a golden edge, in Thai too.

## How to get to it (user POV)

- Play the quest, or replay it from The Unending Journey.

## Driving it with verify.py

Preconditions: the baseline.

- **Play.** Run `$V play last 2709` for answers in Thai, at the end of 6 minutes. Run `$V play last 2346` for a question in Thai over answers in English, in 47 seconds.
- **Proof.** The question and its answers are one line in `lines.json`, with one picture. `no Thai on screen` names the answers that are not translated.

## Gotchas

- `play` takes the first answer by itself after 3 seconds and never points at one. The golden edge, and a real click, are for the user to check.
- Only the window `CutSceneSelectString` is covered. Choices in NPC talk outside cutscenes have not been looked at in the game.
