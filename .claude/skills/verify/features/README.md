# MSQThai verification map

What a player sees of MSQThai, and how to prove each part. Read this, then the file of the feature that the change touches.

## Baseline preconditions

- `verify.py doctor` prints no `FAIL`.
- `verify.py pick` has made a run from the zip that is to be released.
- The game runs in English. The plugin matches English lines only.

## Driving conventions

- `V=.claude/skills/verify/verify.py`, run from the repo. `last` is the newest run.
- Cutscenes are driven by Claude with `play`. Anything else is played by the user and read with `played`.
- Never act in the user's own game for them.

## Proof and skip reporting

- A line is proved by its picture, its Japanese and its speaker together. A `HIT` in the log alone is not proof.
- Report a feature that was not driven as not tested, with the reason. NPC talk is not covered by a cutscene that passed.
- The user checks a video at normal speed (x1) of every cutscene. A faster run is for your own testing only.
- The user confirms last. Without that, the result is "not verified".

## Features

- [Cutscene dialogue](./cutscene-dialogue.md): the Thai of each line in a cutscene, for the quest it belongs to.
- [Choices](./choices.md): the question and the answers when a cutscene asks the player.
- [NPC talk](./npc-talk.md): the Thai outside cutscenes. The user has to play it.
- [Player's name](./player-name.md): the name of the character inside Thai lines.
- [Text box](./text-box.md): Thai drawn in the game's own box, without English behind it.
