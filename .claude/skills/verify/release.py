"""What a released zip of the plugin shows for a line, worked out without the game. Mirrors DialogueDictionary, QuestSource and PlayerName."""
import csv, functools, io, json, pathlib, re, subprocess, unicodedata, zipfile

csv.field_size_limit(10 ** 9)
CONTROL = re.compile(r"[\x02][\s\S]{1,4}[\x03]|[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]")
PLACEHOLDER = re.compile(r"[\[{<]?(Forename Surname|Forename|Surname)[\]}>]?", re.I)
PER_QUEST = (2, 0, 3)  # the first version that looks in the quest being played before the shared table

# Faults that can be seen in the Thai alone.
MARKS = {
    "a note to translators is left in": re.compile(r"\[[A-Z]+_[A-Z_]+\]|\bTODO\b"),
    "the player's name is spelled out, so it is never replaced": re.compile("(ฟอร์|โฟร์|โฟ)เนม|เซอร์เนม"),
}
POLITE = {"male": re.compile("ครับ|ขอรับ|กระผม"), "female": re.compile("ค่ะ|คะ(?![ก-๙])|ดิฉัน")}


def line_key(text):
    found = re.sub("[^a-z0-9]", "", CONTROL.sub("", text).lower())
    for word in ("forenamesurname", "forename", "surname", "playerplayer", "player"):
        found = found.replace(word, "")
    return found


def variants(text):
    clean = CONTROL.sub("", text).replace("*", "")
    forms = [clean]
    if (bare := re.sub(r"^\(-.+?-\)", "", clean)) != clean:
        forms.append(bare)
    for match in re.finditer(r"\b(\w+)\s*/\s*(\w+)\b", clean):
        forms = [f.replace(match[0], side) for f in forms for side in (match[1], match[2])]
    return list(dict.fromkeys(k for k in map(line_key, forms) if k))


def name_key(name):
    return "".join(c for c in unicodedata.normalize("NFD", name) if c.isascii() and c.isalnum()).lower()


def same(a, b):
    """Whether two Thai lines differ only in spaces and punctuation."""
    bare = lambda t: re.sub(r"[\s.…!?~—─\-]", "", t or "")
    return bare(a) == bare(b)


def speaker(text_id):
    """TEXT_VOICEMAN_06006_008740_TATARU, TEXT_KINGMA120_04879_KRILE_000_141 and TEXT_MANFST009_00449_100300_KANESENNA each name one."""
    return next((part for part in text_id.split("_")[2:] if not part.isdigit() and not re.fullmatch(r"[A-Z]\d+", part)), "")


def politeness(thai):
    found = [kind for kind, words in POLITE.items() if words.search(thai)]
    return found[0] if len(found) == 1 else None


class Game:
    """Quests, cutscenes and their English and Japanese, from a checkout of ffxiv-datamining."""

    def __init__(self, folder):
        self.folder = pathlib.Path(folder)
        self.paths = {r[0]: r[1] for r in self._rows("en", "Cutscene")}
        self.quests, self.named, self.of_scene = {}, {}, {}
        rows = self._rows("en", "Quest")
        head = {name: i for i, name in enumerate(next(rows))}
        params = [(i, head[n.replace("Instruction", "Arg")]) for n, i in head.items() if n.endswith(".ScriptInstruction")]
        for row in rows:
            name, quest = row[head["Name"]], int(row[0]) if row[0].isdigit() else 0
            if not name_key(name):
                continue
            scenes = [int(row[arg]) for what, arg in params if "CUT" in row[what] and self.paths.get(row[arg])]
            self.quests[quest] = {"name": name, "id": row[head["Id"]], "scenes": list(dict.fromkeys(scenes))}
            for key in {name_key(name), name_key(row[head["Id"]])}:
                self.named.setdefault(key, []).append(quest)
            for scene in scenes:
                self.of_scene.setdefault(scene, []).append(quest)
        # The book at the inn lists more scenes than the quest's script names, and numbers the parts.
        self.book = {r[1]: [int(c) for c in r[5:29] if c not in ("0", "")] for r in self._rows("en", "CompleteJournal") if r[0].isdigit() and r[1]}

    def part(self, quest, scene):
        parts = self.book.get(self.quests[quest]["name"], [])
        return f"part {parts.index(scene) + 1} of {len(parts)}" if scene in parts else "not in the book"

    @functools.cached_property
    def spoken(self):
        """{text id: (English, Japanese)} of every cutscene line."""
        found = {}
        for file in (self.folder / "csv/en/cut_scene").rglob("*.csv"):
            ja = {r[1]: r[2] for r in self._file(self.folder / "csv/ja/cut_scene" / file.relative_to(self.folder / "csv/en/cut_scene")) if len(r) > 2}
            found.update({r[1]: (r[2], ja.get(r[1], "")) for r in self._file(file) if len(r) > 2 and r[2].strip()})
        return found

    @functools.cache
    def written(self, quest):
        """{text id: (English, Japanese)} of the quest's own sheet: its talk, and the cutscenes of early quests."""
        name = self.quests[quest]["id"]
        file = f"quest/{name.split('_')[-1][:3]}/{name}"
        ja = {r[1]: r[2] for r in self._rows("ja", file) if len(r) > 2}
        return {r[1]: (r[2], ja.get(r[1], "")) for r in self._rows("en", file) if len(r) > 2 and r[2].strip()}

    def text(self, text_id, quests):
        """(English, Japanese) of a line, or None."""
        return next((t[text_id] for t in (self.spoken, *map(self.written, quests)) if text_id in t), None)

    def talk(self, quest):
        """{line key: (speaker, Japanese)} of the quest's own sheet."""
        return {line_key(english): (speaker(i), ja) for i, (english, ja) in self.written(quest).items() if i.startswith("TEXT_")}

    def _rows(self, language, sheet):
        return self._file(self.folder / "csv" / language / f"{sheet}.csv")

    @staticmethod
    def _file(path):
        if path.exists():
            with open(path, encoding="utf-8-sig", newline="") as file:
                yield from csv.reader(file)


class Release:
    def __init__(self, data, game):
        self.data, self.game = data, game
        archive = zipfile.ZipFile(io.BytesIO(data))
        self.version = json.loads(archive.read("ffxiv-msq-thai.json").decode("utf-8-sig"))["AssemblyVersion"]
        self.per_quest = tuple(map(int, self.version.split(".")[:3])) >= PER_QUEST
        self.aliases, self.shared = {}, {}
        self.own = {}  # {quest: {key: [(place in the quest, English, Thai)]}}
        self.places = 0
        files = [n for n in archive.namelist() if n.startswith("content/") and n.endswith(".json")]
        # As .NET lists them: a folder's own files before its subfolders, by name. The first translation of a line wins.
        for name in sorted(files, key=lambda n: (n.count("/"), n.upper())):
            try:
                found = json.loads(archive.read(name).decode("utf-8-sig"))
            except ValueError:
                continue  # the plugin skips a file it cannot read, too
            if name == "content/alignment.json":
                self.aliases = found
            elif isinstance(found, dict):
                self._add(found.get("dialogues") or [], game.named.get(name_key(pathlib.PurePath(name).stem), []))
        for key, alias in self.aliases.items():
            if alias in self.shared:
                self.shared.setdefault(key, self.shared[alias])

    def _add(self, lines, quests):
        for line in lines:
            english, thai = line.get("text_en") or "", line.get("text") or ""
            if not english.strip() or not thai.strip():
                continue
            for key in dict.fromkeys([*variants(english), *([line["key"]] if line.get("key") else [])]):
                self.shared.setdefault(key, (english, thai))
                for quest in quests:
                    self.own.setdefault(quest, {}).setdefault(key, []).append((self.places, english, thai))
            self.places += 1

    def find(self, text, quests, player="", last=None):
        """(Thai, quest it came from or None, the quest's other Thai for the same English), or None.

        last is {quest: place of the line found last}. Pass the same one for every line, in the order they are shown.
        """
        return self.find_key(list(dict.fromkeys(line_key(form) for form in with_placeholders(text, player))), quests, last)

    def find_key(self, keys, quests, last=None):
        last = {} if last is None else last
        for quest in quests if self.per_quest else []:
            lines = self.own.get(quest, {})
            for key in keys:
                for known in (key, self.aliases.get(key)):
                    if known in lines:
                        before = last.get(quest, -1)
                        place, _, thai = min(lines[known], key=lambda l: (abs(l[0] - before), l[0] < before))
                        last[quest] = place
                        return thai, quest, [t for t in dict.fromkeys(l[2] for l in lines[known]) if not same(t, thai)]
        for key in keys:
            if key in self.shared:
                return self.shared[key][1], None, []
        return None

    @functools.cached_property
    def usual(self):
        """{speaker: "male" or "female"}: how each one ends sentences, from cutscene lines that have a single Thai."""
        single = {}
        for lines in self.own.values():
            for key, found in lines.items():
                single.setdefault(key, set()).update(thai for _, _, thai in found)
        counts = {}
        for text_id, (english, _) in self.game.spoken.items():
            thais = single.get(line_key(english), ())
            if len(thais) == 1 and (kind := politeness(next(iter(thais)))):
                count = counts.setdefault(speaker(text_id), {"male": 0, "female": 0})
                count[kind] += 1
        return {who: max(c, key=c.get) for who, c in counts.items() if who != "MYSTERIOUSPERSON" and sum(c.values()) >= 5 and max(c.values()) >= .8 * sum(c.values())}

    def faults(self, english, thai, who="", others=()):
        found = [what for what, words in MARKS.items() if words.search(thai)]
        if len(thai) > 2.5 * len(english) + 10:
            found.append("far longer than the English, so maybe the Thai of another line")
        kind, usual = politeness(thai), self.usual.get(name_key(who).upper())
        if kind and usual and kind != usual:
            found.append(f"{kind} polite words, but {who} uses {usual} ones")
        if others:
            found.append("the quest has other Thai for the same English: " + " / ".join(others))
        return found


def with_placeholders(text, player):
    yield text
    if not player:
        return
    first, _, last = player.partition(" ")
    put = lambda t, word, name: re.sub(rf"(?<!\w){re.escape(word)}(?!\w)", name, t) if word else t
    yield put(text, player, "Forename Surname")
    yield put(text, first, "Forename")
    yield put(text, last, "Surname")
    yield put(put(text, first, "Forename"), last, "Surname")


def from_placeholders(thai, player):
    first, _, last = player.partition(" ")
    return PLACEHOLDER.sub(lambda m: {"forename": first, "surname": last}.get(m[1].lower(), player), thai) if player else thai


def zip_of(source, repo):
    """(bytes, commit or file) of a release: a zip on disk, or release/latest.zip of a git ref."""
    if source.endswith(".zip"):
        return pathlib.Path(source).expanduser().read_bytes(), pathlib.Path(source).name
    git = lambda *words: subprocess.run(["git", "-C", repo, *words], capture_output=True, check=True).stdout
    commit = git("rev-parse", "--short", f"{source}^{{commit}}").decode().strip()
    return git("show", f"{commit}:release/latest.zip"), commit
