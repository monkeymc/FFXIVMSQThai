# NPC talk

Lines in the talk box outside cutscenes appear in Thai, from the quest whose script is talking.

## Sub-features

- `npc-own-quest` the Thai comes from the quest the NPC is talking for.
- `npc-shared` other talk, such as an innkeeper's, takes the Thai of any quest, or stays English.
- `npc-no-file` a scene that the game counts as a cutscene but that has no cutscene file.

## How to get to it (user POV)

- Talk to an NPC of an active quest.
- Replay the quest in New Game+.

## Driving it with verify.py

Preconditions: the baseline. The user has the same zip loaded as a dev plugin, with the installed MSQThai turned off.

- **Choose.** In the run's `changes.json`, take a quest whose changed lines have a `speaker` and that the user has reached. Tell them the quest, the step and the line to look for.
- **Play.** The user plays it. `play` cannot: it plays cutscene files only.
- **Read.** Run `$V played last --since 08:40:00`. It prints each line with the quest it came from, the Thai, and faults.
- **Proof.** There are no pictures, so ask the user whether the Thai on screen is the one printed. `played.json` keeps the lines.

## Gotchas

- The log has the first 40 letters of a line and no Thai. The Thai that `played` prints is worked out from the zip.
- The log does not name the version. Lines without `in quest [...]` come from a version before 2.0.3.
- The game replaces `dalamud.log` when it starts and keeps one old file. Read it the same day.
