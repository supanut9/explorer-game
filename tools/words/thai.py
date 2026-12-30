"""The Thai of the game: checks the lists tools/words/thai_*.txt and builds Assets/UI/Resources/Stillwind/Thai.txt from them.

    python3 tools/words/thai.py            check and build (macOS, because its dictionary finds the gaps between Thai words)
    python3 tools/words/thai.py --check    only look for mistakes
    python3 tools/words/thai.py --code     also list texts of the code that have no Thai yet (some are never shown: look at them)

Each line of a list reads  English => Thai.  {0} stands for a text that has a line of its own, {0#} for a number, {0*} for anything.
Keys such as [Interact] stay as they are.  How the game finds the lines: Assets/Game/Stillwind/Core/Lingo.cs.
"""
import collections
import glob
import itertools
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
CODE = os.path.join(ROOT, "Assets", "Game", "Stillwind")
OUT = os.path.join(ROOT, "Assets", "UI", "Resources", "Stillwind", "Thai.txt")
GAP, HARD = "\u200b", "\u00a0"

# never taken apart at the end of a line
WHOLE = ["ยายเร็น", "ลุงแทม", "น้าแบรม", "อิเนส", "แบรม", "แทม", "เร็น", "โซล", "จูโน", "พิป", "น้ำนิ่ง", "มาริมบา", "สตีลดรัม", "คริสตัล", "โปสต์การ์ด", "บิสกิต", "แอปเปิล", "กราฟิก",
         "ซิกแซ็ก", "ฟิล์ม", "โฟกัส", "ซูม", "โฟล์", "เอฟเฟกต์", "ดึ๋ง", "มอส", "สูงลิบ", "ฮัดชิ่ว", "ซากุระ", "โซโล", "หินร้องเพลง", "ต้นไม้หัวใจ", "สุดขอบโลก", "น้ำตกโคมไฟ", "ประภาคาร", "กังหันลม"]
LATIN = {"Claude", "AI", "Anthropic", "Codex", "OpenAI", "Unity", "Blender", "Python", "Crimson", "Text", "Sorts", "Mill", "Goudy", "Kalam", "Taviraj", "Mali", "Charm", "SIL", "Open", "Font",
         "License", "English", "Y", "W", "A", "S", "D"}

# small words that belong to what follows, and others that belong to what came before: a line should not end or begin with them
AHEAD = set("ก็ จะ ไม่ ที่ ใน บน ใต้ ของ จาก กับ และ แต่ ถ้า พอ ให้ เป็น คือ ว่า ยัง ต้อง เคย กำลัง น่า ทุก แค่ ลูก ตัว สี หน้า โดย ขอ อย่า ห้าม แสน หลาย กว่า ทาง ตรง คง ทั้ง สัก".split())
BEHIND = set("นะ ล่ะ ละ เลย แล้ว ด้วย ไหม สิ หรอก จ้ะ เหรอ หนึ่ง อยู่ ไว้ ดู นี้ นั้น นั่น โน่น โน้น เอง เนอะ ตา ก่อน หน่อย หมด มาก ไป มา ได้ เท่านั้น พอดี กัน บ้าง อีก แหละ นี่ แห่ง เดียว สัก".split())

LOW, HIGH, TONE = "\u0e38\u0e39\u0e3a", "\u0e31\u0e34\u0e35\u0e36\u0e37\u0e47\u0e4d", "\u0e48\u0e49\u0e4a\u0e4b\u0e4c"
WRONG = [(r"\u0e40\u0e40", "two \u0e40 instead of \u0e41"), (r"\u0e4d\u0e32", "\u0e33 written in two pieces"), (f"[{TONE}][{LOW}{HIGH}]", "a tone mark before its vowel"),
         (f"[{TONE}]{{2}}", "two tone marks"), (f"[{LOW}{HIGH}]{{2}}", "two marks on one letter"), (f"(^|[^\u0e01-\u0e2e{LOW}{HIGH}])[{LOW}{HIGH}{TONE}]", "a mark without a letter"),
         (r"(?<! )  (?! ?\[)", "two spaces"), (r"[\u0e01-\u0e4c]\u0e46", "\u0e46 without a space before it"), (r"\u0e46[\u0e01-\u0e4c]", "\u0e46 without a space after it")]


def lists():
    """Every line of the lists as (file, number, English, Thai)."""
    for path in sorted(glob.glob(os.path.join(HERE, "thai_*.txt"))):
        for n, line in enumerate(open(path, encoding="utf-8").read().split("\n"), 1):
            if not line.strip() or line.startswith("#"):
                continue
            if " => " not in line:
                raise SystemExit(f"{os.path.basename(path)}:{n}: no ' => ' in it: {line}")
            english, thai = line.split(" => ", 1)
            yield os.path.basename(path), n, english.strip(), thai.strip()


def letters(thai):
    """Letters that take up room: marks above and below do not."""
    return len(re.sub(f"[{LOW}{HIGH}{TONE}{GAP}]", "", thai))


def check(rows):
    keys = set(re.search(r"enum UiKey \{([^}]*)\}", open(os.path.join(CODE, "UI", "UiKeys.cs"), encoding="utf-8").read()).group(1).replace(" ", "").split(","))
    seen, bad = {}, []
    for file, n, e, t in rows:
        def say(what):
            bad.append(f"{file}:{n}: {what}: {e} => {t}")
        if e in seen:
            say("there twice" + ("" if seen[e] == t else ", and not the same"))
        seen[e] = t
        if sorted(re.findall(r"\{(\d)[#*]?\}", e)) != sorted(re.findall(r"\{(\d)\}", t)):
            say("the holes do not match")
        if sorted(re.findall(r"\[(\w+)\]", e)) != sorted(re.findall(r"\[(\w+)\]", t)):
            say("the keys do not match")
        for k in re.findall(r"\[(\w+)\]", e + t):
            if k not in keys:
                say(f"no key is called {k}")
        if e != t and not re.search("[\u0e01-\u0e2e]", t):
            say("no Thai letter")
        for w in re.findall(r"[A-Za-z]+", re.sub(r"\[\w+\]|\{\d\}", "", t)):
            if w not in LATIN:
                say(f"'{w}' is not Thai")
        for pattern, what in WRONG:
            if re.search(pattern, t):
                say(what)
        if file == "thai_2_people.txt" and letters(t) > 84:
            say(f"{letters(t)} letters are too many for a bubble")
    return bad


def bind(words, longest=11):
    """Fewer places to end a line, and better ones."""
    out = []
    for w in words:
        last = out[-1].split(GAP)[-1] if out else ""
        if out and (w in BEHIND or last in AHEAD) and letters(out[-1] + w) <= (16 if last == "\u0e17\u0e32\u0e07" else longest):  # "to the south-west" is one word
            out[-1] += GAP + w
        else:
            out.append(w)
    return GAP.join(w.replace(GAP, "") for w in out)


def settle(thai, short=5):
    """A short last word does not stand alone on the last line."""
    i = thai.rfind(GAP)
    if i < 0 or " " in thai[i:] or letters(thai[i + 1:]) > short or len(re.split(f"[ {GAP}]", thai)) < 5:
        return thai
    return thai[:i] + thai[i + 1:]


def words(runs):
    """The same runs of Thai letters with gaps between their words."""
    r = subprocess.run(["swift", os.path.join(HERE, "split.swift")], input="\n".join(runs) + "\n", capture_output=True, text=True, encoding="utf-8")
    if r.returncode:
        raise SystemExit("The words could not be taken apart:\n" + r.stderr[-2000:])
    return dict(zip(runs, r.stdout.split("\n")))


def split(lines):
    # The dictionary gives up after a quotation mark, and next to a name it does not know it cuts in the wrong place. So it only gets what lies between them.
    names = re.compile("(" + "|".join(re.escape(w) for w in sorted(WHOLE, key=len, reverse=True)) + ")")
    cut = [[[p for p in names.split(run) if p] if re.match("[\u0e01-\u0e4e]", run) else [run] for run in re.findall("[\u0e01-\u0e4e]+|[^\u0e01-\u0e4e]+", line.replace(GAP, ""))] for line in lines]
    found = words(sorted({p for line in cut for run in line for p in run if re.match("[\u0e01-\u0e4e]", p) and p not in WHOLE}))
    out = ["".join(GAP.join(found.get(p, p) for p in run) for run in line) for line in cut]
    whole = [(re.compile(GAP.join(f"{re.escape(c)}" for c in w).replace(GAP, GAP + "?")), w) for w in sorted(WHOLE, key=len, reverse=True)]
    for i, s in enumerate(out):
        assert s.replace(GAP, "") == lines[i].replace(GAP, ""), f"changed on the way: {lines[i]}"
        for pattern, w in whole:
            s = pattern.sub(w, s)
        s = re.sub(f"{GAP}(?=[{LOW}{HIGH}{TONE}\u0e30\u0e32\u0e33\u0e45])", "", s)   # never before a mark or a vowel that follows its letter
        s = re.sub(f"(?<=[\u0e40-\u0e44]){GAP}", "", s)                              # never after a vowel that stands before its letter
        s = " ".join(bind(part.split(GAP)) for part in s.split(" "))
        s = re.sub(" \u0e46", HARD + "\u0e46", s)                                     # the sign for "twice" stays with its word
        s = re.sub(r"(\{\d\}|\d) (?=[\u0e01-\u0e44])", r"\1" + HARD, s)                # and a number with what it counts
        out[i] = settle(s)
    return out


def inside(calls, before):
    """Whether one of these calls is still open where the text begins:  if (!Progress.Has("a")) Tell("b")  has closed the first one."""
    for m in calls.finditer(before):
        rest = re.sub(r'"(?:\\.|[^"\\])*"', '""', before[m.end():])
        depth, closed = m.group().count("("), False
        for c in rest:
            depth += (c == "(") - (c == ")")
            closed |= c == ";" or c == ")" and depth <= 0
        if not closed:
            return True
    return False


def texts():
    """Texts in the code that a player might read: (file, line, text), with {0} for what is put in at run time."""
    skip = re.compile(r"(Debug\.Log|Shader\.PropertyToID|Shader\.Find|Bank\.|Sfx\.|Tooltip|Header\(|GetComponent|AddComponent|new GameObject|PlayMesh\.Get|LandmarkFx\.|Resources\.|Called\(|Island\.(Place|HasPlace|FlatDistance)"
                      r"|name = |Exception\(|LandmarkPart|\.Bone\(|new Part\(|ProfilerMarker|Gesture\(|Emote\(|Progress\.(Has|Set|Discover))")
    piece = re.compile(r"//[^\n]*|/\*.*?\*/|'(?:\\.|[^'\\])'|(\$?)\"((?:\\.|\{[^{}\"]*(?:\"[^\"]*\"[^{}\"]*)*\}|[^\"\\])*)\"", re.S)
    for folder, _, files in os.walk(CODE):
        if re.search(r"/(Dev|Audio|World|Fx|Sky)\b", folder):
            continue
        for f in sorted(files):
            if not f.endswith(".cs"):
                continue
            s = open(os.path.join(folder, f), encoding="utf-8").read()
            for m in piece.finditer(s):
                t = m.group(2)
                if t is None or inside(skip, s[max(0, m.start() - 120):m.start()].split("\n")[-1]):
                    continue
                if m.group(1):
                    count = itertools.count()
                    t = re.sub(r"\{[^{}\"]*(?:\"[^\"]*\"[^{}\"]*)*\}", lambda _: "{%d}" % next(count), t)
                t = t.replace("\\n", "\n").replace('\\"', '"')
                if not re.search(r"[A-Za-z]{2}", t) or t[0] in "_." or re.fullmatch(r"[a-z0-9_\-./]+", t):
                    continue
                yield os.path.relpath(os.path.join(folder, f), CODE), s.count("\n", 0, m.start()) + 1, t


def missing(rows):
    known = [e for _, _, e, _ in rows]
    have = set(known) | {e.rstrip(".") for e in known}
    shape = [re.compile(re.sub(r"\\\{\d[^}]*\\\}", ".+", re.escape(e))) for e in known if "{" in e]
    out = collections.OrderedDict()
    for f, n, t in texts():
        for line in t.split("\n"):
            line = line.strip()
            if line and line not in have and line.rstrip(".") not in have and re.search(r"[A-Za-z]{2}", line) and not any(p.fullmatch(line) for p in shape):
                out.setdefault(line, f"{f}:{n}")
    return out


def main():
    rows = list(lists())
    bad = check(rows)
    print(f"{len(rows)} lines, {len(bad)} mistakes")
    for b in bad:
        print("  " + b)
    if "--code" in sys.argv:
        for line, where in missing(rows).items():
            print(f"  {where}\t{line}")
    if bad or "--check" in sys.argv:
        sys.exit(1 if bad else 0)
    thai = split([t for _, _, _, t in rows])
    with open(OUT, "w", encoding="utf-8", newline="\n") as o:
        o.write("# Made by tools/words/thai.py from tools/words/thai_*.txt. Change it there.\n")
        for (_, _, e, _), t in zip(rows, thai):
            o.write(f"{e} => {t}\n")
    print(f"{os.path.relpath(OUT, ROOT)}: {os.path.getsize(OUT) / 1024:.0f} KB, {sum(t.count(GAP) for t in thai)} places where a line may end")


if __name__ == "__main__":
    main()
