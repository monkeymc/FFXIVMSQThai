#!/usr/bin/env python3
"""Checks the Thai that a release of MSQThai puts on screen, in the real game, and keeps the evidence.

  verify.py doctor                                   is everything here that a run needs
  verify.py pick [--candidate REF|ZIP] [--base REF]  start a run: what changed, what looks wrong, which cutscenes show it
  verify.py play RUN [--fast] SCENE...               play cutscenes in a game of its own, with pictures
  verify.py video RUN SCENE...                       record cutscenes at normal speed for the user; OBS has to be open
  verify.py again RUN SCENE...                       work out the lines of scenes that were played before once more
  verify.py played RUN --since HH:MM                 judge what the user played in their own game, from its log
  verify.py judge RUN SCENE LINE ok|wrong "WHY"      what you read in the picture of a line
  verify.py report RUN                               write report.html for the user; exit code 1 while lines are not judged
  verify.py confirm RUN pass|fail "THEIR WORDS"      only after the user has said so

RUN is the name that pick printed, or "last". Settings are in ~/.config/msqthai-verify.json (see SKILL.md).
"""
import argparse, datetime, difflib, functools, hashlib, html, json, pathlib, re, shutil, signal, subprocess, sys, tempfile, types, zipfile

import release

HERE = pathlib.Path(__file__).resolve().parent
SETTINGS = pathlib.Path.home() / ".config/msqthai-verify.json"
NEEDED = {"cutscenes": "folder of the cutscene player, built", "datamining": "checkout of ffxiv-datamining",
          "gamefiles": "gamefiles.dll, which copies files out of the game", "evidence": "folder for the runs, outside any repo"}
CACHE = pathlib.Path.home() / ".cache/msqthai-verify"
QUESTS = 12     # how many of the most changed quests are looked up scene by scene
COPIES = 4      # how many copy files out of the game at once
LOOKUP = re.compile(r"^\S+ (\S+) .*\[MSQ-Thai\] Lookup '(.*?)'(?: in quest \[.*\])?\s*$")
RESULT = re.compile(r"\[MSQ-Thai\] (?:(MISS)|HIT(?: from (?:quest (\d+)|any quest))?)\s*$")


@functools.cache
def settings():
    if not SETTINGS.exists():
        sys.exit(f"{SETTINGS} is missing. It is JSON with: " + "; ".join(f"{k} ({v})" for k, v in NEEDED.items()))
    found = {k: pathlib.Path(v).expanduser() for k, v in json.loads(SETTINGS.read_text()).items()}
    if missing := NEEDED.keys() - found.keys():
        sys.exit(f"{SETTINGS} has no {', '.join(missing)}")
    return types.SimpleNamespace(**found)


@functools.cache
def game():
    return release.Game(settings().datamining)


@functools.cache
def tool():
    sys.path.insert(0, str(settings().cutscenes / "tools"))
    import capture, title_game
    return types.SimpleNamespace(capture=capture, title=title_game)


def player():
    return json.loads((tool().capture.CONFIG / "character.json").read_text(encoding="utf-8")).get("Name") or ""


class Run:
    def __init__(self, name):
        root = settings().evidence
        self.folder = max((f for f in root.glob("*/run.json")), key=lambda f: f.parent.name).parent if name == "last" else root / name
        self.about = json.loads((self.folder / "run.json").read_text())

    @functools.cached_property
    def release(self):
        return release.Release((self.folder / "candidate.zip").read_bytes(), game())

    def read(self, name, default):
        file = self.folder / name
        return json.loads(file.read_text(encoding="utf-8")) if file.exists() else default

    def write(self, name, value):
        (self.folder / name).write_text(json.dumps(value, ensure_ascii=False, indent=1), encoding="utf-8")


# Before the game

def doctor(_):
    checks, title = [], tool().title
    add = lambda what, good, fix="": checks.append(bool(good)) or print("ok  " if good else "FAIL", what, "" if good else f"-> {fix}")
    add("the cutscene player is built", (title.BUILD / f"{title.NAME}.dll").exists(), "build it as its README says")
    add("the cutscene player can be given a release", hasattr(title.Game, "_copy_thai"), "title_game.py changed; fix give() in verify.py")
    add("a character is saved", tool().capture.CONFIG and (tool().capture.CONFIG / "character.json").exists(), "the user saves one with the cutscene player")
    add("game data", (settings().datamining / "csv/en/Quest.csv").exists(), "clone ffxiv-datamining")
    add("gamefiles.dll", settings().gamefiles.exists(), "build it")
    add("the game's files", sqpack().exists(), "check GamePath in launcherConfigV3.json")
    open_games = len(title.games())
    add(f"room for a game ({open_games} of {title.MOST_GAMES} open)", open_games < title.MOST_GAMES, "ask the user to close one; never close theirs")
    sys.exit(0 if all(checks) else 1)


def sqpack():
    path = json.loads((tool().title.LAUNCHER / "launcherConfigV3.json").read_text(encoding="utf-8-sig"))["GamePath"]
    return pathlib.Path(f"/mnt/{path[0].lower()}{path[2:]}".replace("\\", "/")) / "game/sqpack"


def script(scenes):
    """{scene: {text id: (English, Japanese)}}: the lines in each cutscene's file, in order. Some are only heard, never shown."""
    cache = CACHE / (sqpack().parent / "ffxivgame.ver").read_text().strip()
    files = {s: f"cut/{game().paths[str(s)]}.cutb" for s in scenes}
    if wanted := [f for f in files.values() if not (cache / f).exists()]:
        # The game's disk answers slowly, one file at a time.
        for copy in [subprocess.Popen(["dotnet", settings().gamefiles, sqpack(), cache, *wanted[i::COPIES]], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                     for i in range(min(COPIES, len(wanted)))]:
            copy.wait()
    found = {}
    for scene, file in files.items():
        data = (cache / file).read_bytes() if (cache / file).exists() else b""
        ids = dict.fromkeys(i.decode() for i in re.findall(rb"TEXT_[A-Z0-9_]+", data))
        quests = game().of_scene.get(scene, [])
        found[scene] = {i: text for i in ids if (text := game().text(i, quests))}
    return found


def pick(args):
    repo = HERE.parents[2]
    (data, commit), (old, old_commit) = release.zip_of(args.candidate, repo), release.zip_of(args.base, repo)
    new, base = release.Release(data, game()), release.Release(old, game())
    run = f"{datetime.datetime.now():%Y%m%d-%H%M%S}-{pathlib.PurePath(commit).stem}"
    folder = settings().evidence / run
    folder.mkdir(parents=True)
    (folder / "candidate.zip").write_bytes(data)

    changed = {}
    for quest, lines in new.own.items():
        for key, found in lines.items():
            before = base.find_key([key], [quest])
            other = next(((english, thai) for _, english, thai in found if before is None or not release.same(before[0], thai)), None)
            if other:
                others = [t for t in dict.fromkeys(l[2] for l in found) if not release.same(t, other[1])]
                changed.setdefault(quest, {})[key] = {"en": other[0], "th": other[1], "was": before and before[0], "others": others}
    print(f"run {run}: {new.version} ({commit}) against {base.version} ({old_commit})")
    print(f"{sum(map(len, changed.values()))} lines in {len(changed)} quests show other Thai than before")

    only_repeated = lambda c: all("other Thai" in f for f in c["faults"])
    weight = lambda c: 1 - difflib.SequenceMatcher(None, c["th"], c["was"] or "", autojunk=False).ratio()
    top = sorted(changed, key=lambda q: -sum(map(weight, changed[q].values())))[:QUESTS]
    scripts = script({s for q in top for s in game().quests[q]["scenes"]})
    scenes, faults = [], []
    for quest in changed:
        who = {}
        for scene in game().quests[quest]["scenes"] if quest in top else []:
            hits = []
            for text_id, (english, ja) in scripts[scene].items():
                if change := changed[quest].get(release.line_key(english)):
                    hits.append(change)
                    who.setdefault(release.line_key(english), (release.speaker(text_id), ja))
            scenes.append({"scene": scene, "quest": quest, "where": game().part(quest, scene), "lines": len(scripts[scene]), "changed": len(hits), "weight": sum(map(weight, hits))})
        talk = game().talk(quest)
        for key, change in changed[quest].items():
            change["speaker"], change["ja"] = who.get(key) or talk.get(key) or ("", "")
            change["faults"] = new.faults(change["en"], change["th"], change["speaker"], change["others"])
            if change["faults"]:
                faults.append((quest, change))
    scenes.sort(key=lambda s: -s["weight"])

    (folder / "run.json").write_text(json.dumps({"version": new.version, "commit": commit, "base": base.version, "base_commit": old_commit}))
    Run(run).write("changes.json", {str(q): {"name": game().quests[q]["name"], "lines": list(c.values())} for q, c in changed.items()})
    print("\nCutscenes that show the most of it (play these):")
    once = {s["scene"]: s for s in reversed(scenes)}  # quests of the three cities share cutscenes; keep the one that changed most
    for s in [s for s in scenes if once[s["scene"]] is s][:args.top]:
        print(f"  {s['scene']:>5}  {game().quests[s['quest']]['name']}, {s['where']}: {s['changed']} of {s['lines']} lines changed")
    print(f"\n{len(faults)} changed lines look wrong already, {sum(not only_repeated(c) for _, c in faults)} of them for more than repeated English:")
    for quest, c in sorted(faults, key=lambda f: only_repeated(f[1]))[:args.show]:
        print(f"  {game().quests[quest]['name']} | {c['speaker']} | {c['en'][:60]} | {c['th'][:60]} | {'; '.join(c['faults'])[:160]}")
    print(f"\nShort lines whose Thai changed completely; compare each with the Japanese:")
    odd = [(q, c) for q, lines in changed.items() for c in lines.values() if c["ja"] and len(c["en"]) < 45 and c["was"]]
    for quest, c in sorted(odd, key=lambda o: -weight(o[1]))[:args.show]:
        print(f"  {game().quests[quest]['name']} | {c['speaker']} | {c['en']} | {c['ja'][:40].strip()!r} | {c['th'][:50]} | was {c['was'][:40]}")
    print(f"\neverything: {folder / 'changes.json'}")


# In the game

def lookups(log):
    """[(time, line as the log cuts it, "miss", quest id or None)], in order."""
    found, last = [], None
    for row in log.splitlines():
        if match := LOOKUP.match(row):
            last = match
        elif last and (match := RESULT.search(row)):
            found.append({"at": last[1], "text": last[2], "result": "miss" if match[1] else "hit", "quest": match[2] and int(match[2])})
            last = None
    return found


def take(log, text):
    """(the log's entry for a line or None, the log after it)."""
    cut = release.line_key(text)
    at = next((i for i, l in enumerate(log) if cut.startswith(release.line_key(l["text"].rstrip("…")))), None)
    return (None, log) if at is None else (log[at], log[at + 1:])


def check(run, text, speaker, quests, seen, name, last, answer=False):
    """What the plugin should have shown for a line, and what is wrong with it. seen is its entry in the log, last as in Release.find."""
    found = run.release.find(text, quests, name, last)
    if answer and found and found[1] is None:
        found = None  # what the player answers never takes another quest's Thai
    line = {"en": text, "speaker": speaker, "th": found and release.from_placeholders(found[0], name), "faults": []}
    if seen is None:
        line["faults"].append("the plugin never saw this line")
    elif seen["result"] == "miss":
        line["faults"].append("no Thai on screen")
    elif run.release.per_quest and seen["quest"] is None and any(q in run.release.own for q in quests):
        line["faults"].append("the Thai is from another quest")
    if seen and run.release.per_quest and (found and found[1]) != seen["quest"]:
        line["faults"].append(f"the log says quest {seen['quest']}, verify.py expected {found and found[1]}")
    if found:
        line["faults"] += run.release.faults(text, found[0], speaker, found[2])
    return line


def choice(run, event, texts, quests, log, name, last):
    """(a question and its answers as one line, the log after them). They are on screen together, so one picture shows them all."""
    line = {"en": event["text"], "speaker": "", "id": None, "faults": []}
    japanese = {release.line_key(english): ja for english, ja in texts.values()}
    thai = []
    for i, text in enumerate(event["text"].split("\n")):
        seen, log = take(log, text)
        if not release.line_key(text):
            thai.append(text)  # "..." is the same in Thai
            continue
        part = check(run, text, "", quests, seen, name, last, answer=i > 0)
        # Nearly every question is "What will you say?", so it may come from any quest.
        line["faults"] += [f"{text}: {fault}" for fault in part["faults"] if i > 0 or fault != "the Thai is from another quest"]
        thai.append(part["th"] or text)
    line |= {"th": "\n".join(thai), "ja": "\n".join(japanese.get(release.line_key(t), "") for t in event["text"].split("\n"))}
    return line, log


def give(run):
    """Makes the test game load this run's release, whole, in place of the installed one."""
    title = tool().title

    def copy(self, _translations, _build):
        target = self.root / "verify" / hashlib.sha256((run.folder / "candidate.zip").read_bytes()).hexdigest()[:12]
        if not target.exists():
            shutil.rmtree(target.parent, ignore_errors=True)
            with tempfile.TemporaryDirectory() as made:  # far quicker here than on the Windows side
                with zipfile.ZipFile(run.folder / "candidate.zip") as archive:
                    archive.extractall(made)
                # Nobody is logged in, so the plugin cannot ask the game for the name.
                title.put_name(pathlib.Path(made) / "content", player())
                part = target.with_name("part")
                shutil.copytree(made, part)
                part.rename(target)
        config = title.LAUNCHER / "pluginConfigs" / f"{title.THAI}.json"
        if config.exists():
            shutil.copyfile(config, self.config.parent / config.name)
        return target

    title.Game._copy_thai = copy


def play(args):
    run = Run(args.run)
    capture, title = tool().capture, tool().title
    give(run)
    scripts, good, last = script(args.scenes), True, {}
    with title.running(capture.CONFIG / "character.json", thai=True) as own:
        for scene in args.scenes:
            log = own.log / "dalamud.log"
            start = log.stat().st_size if log.exists() else 0
            made = capture.follow(types.SimpleNamespace(thai=True, quest=scene, scene=None, choice=None, fast=args.fast), own.config, capture.TITLE_S, own.alive)
            folder = run.folder / "scenes" / str(scene)
            shutil.rmtree(folder, ignore_errors=True)
            folder.parent.mkdir(exist_ok=True)
            shutil.move(made, folder)
            # What was said about the earlier pictures does not hold for these.
            run.write("judged.json", {k: v for k, v in run.read("judged.json", {}).items() if k.split("/")[0] != str(scene)})
            with open(log, "rb") as file:
                file.seek(start)
                text = file.read().decode("utf-8", "replace")
            (folder / "plugin.log").write_text("".join(l + "\n" for l in text.splitlines() if "[MSQ-Thai]" in l or title.THAI in l), encoding="utf-8")
            good &= examine(run, scene, scripts[scene], last)
    sys.exit(0 if good else 1)


def video(args):
    """One game per cutscene. The recorder only ever plays at normal speed."""
    run = Run(args.run)
    tool()  # so that its folder can be imported from
    import record
    give(run)
    made, cut = [], record.finish
    record.finish = lambda *recording: made.append(cut(*recording)) or made[-1]
    for scene in args.scenes:
        made.clear()
        if not record.main(types.SimpleNamespace(quest=scene, scene=None)) or len(made) != 1:
            sys.exit(f"{scene}: no good video, nothing was saved")
        target = run.folder / "video" / f"{scene}.mp4"
        target.parent.mkdir(exist_ok=True)
        shutil.move(made[0], target)
        print(target)


def again(args):
    run, scripts, good = Run(args.run), script(args.scenes), True
    for scene in args.scenes:
        made = run.read(f"scenes/{scene}/lines.json", {})
        good &= examine(run, scene, scripts[scene], {int(quest): place for quest, place in made.get("last", {}).items()})
    sys.exit(0 if good else 1)


def examine(run, scene, texts, last):
    """Puts each line a scene showed next to its Japanese, its Thai, its picture and its faults. True if it played to the end."""
    folder, name = run.folder / "scenes" / str(scene), player()
    events, log = tool().capture.read(folder), lookups((folder / "plugin.log").read_text(encoding="utf-8"))
    quests, ids, before = game().of_scene.get(scene, []), list(texts), dict(last)
    lines = []
    for event in events:
        if event["event"] != "line":
            continue
        pictures = {"line": event["line"], "pictures": [e["file"] for e in events if e["event"] == "picture" and e["line"] == event["line"]]}
        if event["kind"] == "choice":
            line, log = choice(run, event, texts, quests, log, name, last)
            lines.append(line | pictures)
            continue
        seen, log = take(log, event["text"])
        keys = {release.line_key(f) for f in release.with_placeholders(event["text"], name)}
        same = [i for i in ids if release.line_key(texts[i][0]) in keys]
        # Several can say the same English. The game names the speaker, unless it is still a secret.
        text_id = next((i for i in same if release.speaker(i) == release.name_key(event["speaker"] or "").upper()), next(iter(same), None))
        ids = [i for i in ids if i != text_id]
        speaker = event["speaker"] or (release.speaker(text_id) if text_id else "")
        line = check(run, event["text"], speaker, quests, seen, name, last)
        line |= {"ja": texts[text_id][1] if text_id else "", "id": text_id} | pictures
        lines.append(line)
    for line in lines:
        if not line["pictures"]:
            line["faults"].append("no picture")
    ended = [e for e in events if e["event"] == "ended"]
    done = bool(lines) and bool(ended) and all(e["how"] == "finished" for e in ended) and events[-1]["event"] == "done"
    (folder / "lines.json").write_text(json.dumps({"quests": quests, "finished": done, "last": before, "lines": lines}, ensure_ascii=False, indent=1), encoding="utf-8")
    sheets = draw(folder, lines)
    names = ", ".join(game().quests[q]["name"] for q in quests)
    print(f"\n{scene} {names}: {len(lines)} lines, {sum(bool(l['faults']) for l in lines)} with faults{'' if done else ', DID NOT PLAY TO THE END'}")
    for line in lines:
        print(f"  {line['line']}. {line['speaker']} | {line['en'][:50]} | {(line['ja'] or '')[:30]!r} | {line['th']}" + "".join(f"\n     FAULT {f}" for f in line["faults"]))
    print("read the Thai in:", *sheets, sep="\n  ")
    return done


def draw(folder, lines, each=10):
    """Sheets of the text boxes, each with its line number, so that one look covers many lines."""
    from PIL import Image, ImageDraw
    tiles = []
    for line in lines:
        if line["pictures"]:
            picture = Image.open(folder / line["pictures"][0]).convert("RGB")
            w, h = picture.size
            tile = picture.crop((w // 6, round(h * .74), w * 5 // 6, round(h * .97)))
            ImageDraw.Draw(tile).text((4, 2), f"{line['line']}  {line['speaker']}", fill="lime", stroke_width=2, stroke_fill="black", font_size=20)
            tiles.append(tile)
    sheets = []
    for start in range(0, len(tiles), each):
        some = tiles[start:start + each]
        sheet = Image.new("RGB", (some[0].width, some[0].height * len(some)))
        for i, tile in enumerate(some):
            sheet.paste(tile, (0, tile.height * i))
        sheets.append(folder / f"sheet-{len(sheets) + 1}.png")
        sheet.save(sheets[-1])
    return sheets


@functools.cache
def voices(quest):
    """{line key: (speakers, Japanese)} of a quest, in cutscenes and outside. More than one speaker when they say the same English."""
    found = {key: ([who], [ja]) for key, (who, ja) in game().talk(quest).items()}
    for texts in script(game().quests[quest]["scenes"]).values():
        for text_id, (english, ja) in texts.items():
            who, all_ja = found.setdefault(release.line_key(english), ([], []))
            if (name := release.speaker(text_id)) not in who:
                who.append(name)
                all_ja.append(ja)
    return {key: (" / ".join(who), " / ".join(ja)) for key, (who, ja) in found.items()}


def played(args):
    """Lines the user saw themselves. There are no pictures, so the user is the one who reads the Thai."""
    run = Run(args.run)
    day = datetime.date.today().isoformat()
    log = "".join((tool().title.LAUNCHER / n).read_text(encoding="utf-8", errors="replace") for n in ("dalamud.old.log", "dalamud.log") if (tool().title.LAUNCHER / n).exists())
    rows = [r for r in log.splitlines() if "[MSQ-Thai]" in r and r.startswith(day) and r.split(" ")[1] >= args.since]
    lines, last = [], {}
    for seen in lookups("\n".join(rows)):
        part = release.line_key(seen["text"].rstrip("…"))
        whole = next((found[0][1] for k, found in run.release.own.get(seen["quest"], {}).items() if k.startswith(part)), seen["text"]) if seen["quest"] else seen["text"]
        speaker, ja = voices(seen["quest"]).get(release.line_key(whole), ("", "")) if seen["quest"] else ("", "")
        line = check(run, whole, speaker, [seen["quest"]] if seen["quest"] else [], seen, player(), last)
        lines.append(line | {"at": seen["at"], "quest": seen["quest"], "ja": ja})
    run.write("played.json", lines)
    for line in lines:
        print(f"  {line['at'][:8]} {line['quest'] or 'any quest'} {line['speaker']} | {line['en'][:50]} | {line['th']}" + "".join(f"\n     FAULT {f}" for f in line["faults"]))
    print(f"{len(lines)} lines, {sum(bool(l['faults']) for l in lines)} with faults")


# After the game

def judge(args):
    run = Run(args.run)
    lines = json.loads((run.folder / "scenes" / args.scene / "lines.json").read_text(encoding="utf-8"))["lines"]
    if args.line not in {l["line"] for l in lines}:
        sys.exit(f"scene {args.scene} has no line {args.line}")
    judged = run.read("judged.json", {})
    judged[f"{args.scene}/{args.line}"] = {"verdict": args.verdict, "why": args.why}
    run.write("judged.json", judged)


def report(args):
    run, judged = Run(args.run), None
    judged = run.read("judged.json", {})
    about, parts, left, wrong, total, cut = run.about, [], [], 0, 0, []
    for file in sorted(run.folder.glob("scenes/*/lines.json")):
        scene, found = file.parent.name, json.loads(file.read_text(encoding="utf-8"))
        if not found["finished"]:
            cut.append(scene)
        rows = []
        for line in found["lines"]:
            total += 1
            verdict = judged.get(f"{scene}/{line['line']}")
            if verdict is None:
                left.append(f"{scene}/{line['line']}")
            bad = bool(verdict and verdict["verdict"] == "wrong")
            wrong += bad
            notes = [*([f"{verdict['verdict']}: {verdict['why']}"] if verdict else ["not judged"]), *line["faults"]]
            picture = f'<img loading="lazy" src="scenes/{scene}/{line["pictures"][0]}">' if line["pictures"] else ""
            rows.append((not bad, not line["faults"], f'<article class="{"bad" if bad else "ask" if line["faults"] else ""}">{picture}<div><b>{line["line"]}. {html.escape(line["speaker"])}</b>'
                         + "".join(f"<p>{html.escape(t or '')}</p>" for t in (line["en"], line["ja"], line["th"])) + "".join(f"<p class=note>{html.escape(n)}</p>" for n in notes) + "</div></article>"))
        names = ", ".join(game().quests[q]["name"] for q in found["quests"])
        video = f'<video controls preload="metadata" src="video/{scene}.mp4"></video>' if scene not in without_video(run) else "<p class=note>ยังไม่มีวิดีโอความเร็วปกติ (x1)</p>"
        parts.append(f"<h2>{scene} {html.escape(names)}</h2>{video}" + "".join(r[2] for r in sorted(rows, key=lambda r: r[:2])))
    (run.folder / "report.html").write_text(f"""<!doctype html><html lang="th"><meta charset="utf-8"><title>MSQThai {about['version']}</title>
<style>body{{font:16px/1.5 system-ui,sans-serif;max-width:1100px;margin:auto;padding:16px;background:#fff;color:#222}}article{{display:flex;gap:16px;padding:12px;margin:12px 0;border:1px solid #ccc}}
img{{width:640px;max-width:60%;align-self:start}}video{{width:100%}}p{{margin:4px 0;white-space:pre-line}}.bad{{border:3px solid #c00}}.ask{{border:3px solid #d90}}.note{{color:#555;font-size:14px}}@media(max-width:700px){{article{{display:block}}img{{max-width:100%}}}}</style>
<h1>MSQThai {about['version']} ({html.escape(about['commit'])})</h1><p>{total} บรรทัดจากเกมจริง ผิด {wrong} บรรทัด เทียบกับ {about['base']} กรอบแดงคือผิด กรอบเหลืองคือสคริปต์สงสัย</p>{''.join(parts)}</html>""", encoding="utf-8")
    print(run.folder / "report.html")
    print(f"{total} lines, {wrong} wrong, {len(left)} not judged" + (f"; cut short: {', '.join(cut)}" if cut else ""))
    if left:
        print("not judged:", *left)
    if missing := without_video(run):
        print("no video at normal speed:", *missing)
    answer = run.read("confirmed.json", None)
    print(f"the user said {answer['verdict']}: {answer['words']}" if answer else "NOT VERIFIED until the user confirms")
    sys.exit(1 if left or cut or not total else 0)


def without_video(run):
    """The scenes played that the user has no video of."""
    return [f.parent.name for f in sorted(run.folder.glob("scenes/*/lines.json")) if not (run.folder / "video" / f"{f.parent.name}.mp4").exists()]


def confirm(args):
    run = Run(args.run)
    if args.verdict == "pass" and (missing := without_video(run)):
        sys.exit(f"the user has no video at normal speed of {', '.join(missing)}; see SKILL.md")
    run.write("confirmed.json", {"verdict": args.verdict, "words": args.words, "at": datetime.datetime.now().isoformat(timespec="seconds"), "commit": run.about["commit"]})
    print(f"{run.folder.name}: {args.verdict}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(required=True, metavar="COMMAND")

    def command(function, *arguments):
        made = sub.add_parser(function.__name__)
        made.set_defaults(run_command=function)
        for names, options in arguments:
            made.add_argument(*names.split(), **options)

    run = ("run", {})
    command(doctor)
    command(pick, ("--candidate", {"default": "HEAD"}), ("--base", {"default": "origin/master"}), ("--top", {"type": int, "default": 8}), ("--show", {"type": int, "default": 20}))
    command(play, run, ("scenes", {"type": int, "nargs": "+"}), ("--fast", {"action": "store_true"}))
    command(video, run, ("scenes", {"type": int, "nargs": "+"}))
    command(again, run, ("scenes", {"type": int, "nargs": "+"}))
    command(played, run, ("--since", {"required": True}))
    command(judge, run, ("scene", {}), ("line", {"type": int}), ("verdict", {"choices": ("ok", "wrong")}), ("why", {}))
    command(report, run)
    command(confirm, run, ("verdict", {"choices": ("pass", "fail")}), ("words", {}))
    args = parser.parse_args()
    signal.signal(signal.SIGTERM, lambda *_: sys.exit("stopped"))  # so that the game is closed then too
    args.run_command(args)


if __name__ == "__main__":
    main()
