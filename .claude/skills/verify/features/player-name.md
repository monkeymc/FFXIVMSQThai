# Player's name

Where a line calls the player by name, the Thai has the character's own name.

## Sub-features

- `name-forename` the first name alone.
- `name-full` the full name.
- `name-spelled` no line shows "ฟอร์เนม" or "Forename".

## How to get to it (user POV)

- Lines without a voice, mostly early in the story. Voiced lines never say the name.

## Driving it with verify.py

Preconditions: the baseline.

- **Spelled out.** Run `$V pick`. Lines with `the player's name is spelled out, so it is never replaced` show that word to everyone.
- **First name.** Run `$V play last 30`. The Thai in the sheet has the character's first name.
- **Full name.** Run `$V play last 220`. The Thai has the full name.
- **The plugin's own code.** The user opens one of these lines in their own game, logged in, and says what name it shows.
- **Proof.** The sheets, and the user's answer for the last one.

## Gotchas

- Nobody is logged in at the title screen, so the run writes the name into its copy of the translations. `play` therefore proves the translations, not `PlayerName.cs`. Say so in the report when that file changed.
