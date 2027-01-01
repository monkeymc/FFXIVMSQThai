---
name: verify
description: Proves what a release of MSQThai (this Dalamud plugin for FFXIV) shows on screen, in the real game, before it is merged. Picks the cutscenes whose Thai changed, plays them in a game of its own, keeps pictures and logs, and has the user confirm. Use for /verify, before merging any change to release/latest.zip, the translations or how a line is matched, and when a user reports wrong Thai on screen.
---

# Verify MSQThai

Merging to `master` updates every user at once: `pluginmaster.json` points at `release/latest.zip` there. So what has to be proved is the zip, not the source.

A log that says `HIT from quest N` is not proof. It tells where the Thai came from, not whether it is right. On 2027-01-01, 23 of 23 lines were hits, and in one of them Tataru spoke as a man. Only the picture and the Japanese show that.

This skill checks and reports. It does not change translations, push or merge.

`V=.claude/skills/verify/verify.py` below. Run it from the repo.

## Setup, once per machine

`~/.config/msqthai-verify.json`, never committed:

```json
{
 "cutscenes": "the folder of the cutscene player, built",
 "datamining": "a checkout of ffxiv-datamining, with csv/en and csv/ja",
 "gamefiles": "gamefiles.dll: takes <sqpack> <folder> <game path>... and copies the files out",
 "evidence": "a folder for the runs, outside any repo"
}
```

It also needs Python 3.12 with Pillow, .NET 10, and Windows with XIVLauncher, seen from WSL. Nothing here runs without the cutscene player.

## Doctor

```bash
$V doctor
```

Run it first, and again whenever something looks off. It only reads. `FAIL` comes with what to do. The game allows two at once, and the user's own counts: never close theirs.

## Launch

Nothing to start by hand. `play` opens a game at the title screen, without a login, with the run's zip in place of the installed plugin. It closes that game itself, also when it is stopped. The user's plugins, settings and game are not touched. It is ready when the first cutscene starts, after 30 to 90 seconds.

## Drive

1. **Pick.** About 25 seconds the first time after a game patch, then 5.

   ```bash
   $V pick --candidate origin/<branch>
   ```

   `--candidate` also takes a path to a zip. The default is `HEAD`. `--base` is what users have now, by default `origin/master`. It prints the run's name, the cutscenes that show the most change, the lines that already look wrong, and the short lines whose Thai changed completely. Compare that last list with the Japanese yourself: no script knows that "แกว๊ก!" is not 「知っていたが……」.

2. **Play.** Take two or three cutscenes from the list, from different quests. Each takes as long as it does in the game, so run it in the background. `last` is the newest run.

   ```bash
   $V play last --fast 2728 3505
   ```

   `--fast` hurries through the time between pictures, in about a third of the time. The lines are the same; a picture can land on the next camera angle. Two can run at once when no game is open. Leave it out when timing matters.

   Exit code 1: a cutscene did not play to the end. Play it again; do not judge half of one.

3. **Judge every line.** Open each `sheet-N.png` that `play` prints. Read the Thai **from the picture**, and compare it with the `th` it printed, the Japanese, and who is speaking: their gender, and how they talk. Write down each one:

   ```bash
   $V judge last 2728 4 wrong "Tataru พูดขอรับ ต้องเป็นค่ะ"
   $V judge last 2728 1 ok "ตรงกับญี่ปุ่น"
   ```

   Where the English and the Japanese say different things, Thai that follows the English is `ok`; say so in the reason.

   A `FAULT` is a question, not a verdict: answer it in the reason.

4. **Check again.** Go through the sheets a second time from the last line to the first, without looking at your reasons, and change what you now see differently. `report` refuses while a line has no verdict.

   ```bash
   $V report last
   ```

5. **Make the user's video, at normal speed.** The user's rule: the video they check is always x1. Timing decides whether a line can be read and fits the scene, so a faster run proves only the code. Play faster as often as you like while you work; then play each cutscene once more at x1, from the same zip, and save it as `<evidence>/<run>/video/<scene>.mp4`. Do not speed a video up, or slow a fast one down to look like x1.

   ```bash
   $V video last 2728
   ```

   It records through OBS, so OBS has to be open and no other game may run. The game covers the whole screen and plays sound until it is done, so ask the user first. `confirm ... pass` refuses without a video of every cutscene played.

6. **Let the user confirm.** Give them the path of `report.html`, which has the videos, the lines you judged wrong, and what was not tested. Ask pass or fail. Record it only after they answered, in their words:

   ```bash
   $V confirm last fail "ผู้ใช้: Tataru ต้องพูดค่ะ"
   ```

Until a pass is recorded the release is **not verified**, whatever the counts say. A new commit needs a new run.

What cannot be played this way, such as talking to an NPC, is in [features/](features/README.md): the user plays it and `played` reads their log.

## Evidence

Everything is in `<evidence>/<run>/` and stays there:

| File | What |
|---|---|
| `candidate.zip`, `run.json` | exactly what was tested, and against what |
| `changes.json` | every line that changed, with Japanese, speaker and faults |
| `scenes/<id>/` | pictures, `events.jsonl` from the game, `plugin.log`, `lines.json`, sheets |
| `played.json` | lines from the user's own game |
| `video/<scene>.mp4` | the cutscene at normal speed, for the user |
| `judged.json`, `confirmed.json` | your verdicts, and the user's |
| `report.html` | all of it for the user, the wrong lines first |

Pictures show the player's character and name. Do not commit them or attach them to a public PR without asking. In a PR comment, give numbers and lines.

## Cleanup

`play` closes the game it opened. If a run was killed, the next `play` closes what it left. Never end `ffxiv_dx11.exe` by name: it may be the user's. Evidence stays, except that playing a cutscene again in the same run replaces its pictures and drops your verdicts on them.

## Helpers

`verify.py` is the command; `verify.py --help` lists it all. `release.py` works out what a zip shows without the game, and copies the rules of `DialogueDictionary.cs`, `QuestSource.cs` and `PlayerName.cs`. When one of those changes, change it too. `play` and `played` catch it when they drift apart: `the log says quest X, verify.py expected Y`.
