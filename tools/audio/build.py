"""Build Stillwind audio.

    python3 build.py Music                      one group
    python3 build.py song_4_tree sea_shore      single sounds
    python3 build.py 'foot_*' 'voice_low_*'     patterns
    python3 build.py --list                     every name
    python3 build.py --one 'foot_*'             the same with a single process, for a busy or fanless machine

At most three workers run at once so the machine stays usable.
"""
import fnmatch
import importlib
import multiprocessing as mp
import sys
import time
import traceback

MODULES = {"Music": "music", "Ambience": "ambience", "Sfx": "sfx", "Creatures": "creatures", "Voice": "voice", "Homes": "homes"}


def catalogue(groups=None):
    out = {}
    for g, m in MODULES.items():
        if groups and g not in groups:
            continue
        try:
            mod = importlib.import_module(m)
        except ModuleNotFoundError as e:
            if e.name == m:
                continue
            raise
        for name in mod.MAKE:
            out[name] = g
    return out


def run(job):
    group, name = job
    t = time.time()
    try:
        importlib.import_module(MODULES[group]).MAKE[name]()
        err = ""
    except Exception:                       # one bad sound must not stop the rest
        err = traceback.format_exc()
    return group, name, time.time() - t, err


def main(args):
    alone = "--one" in args
    args = [a for a in args if a != "--one"]
    cat = catalogue()
    if not args or args == ["--list"]:
        for g in MODULES:
            print(g, *[n for n, q in cat.items() if q == g])
        return
    names = []
    for a in args:
        hit = [n for n, g in cat.items() if g == a or fnmatch.fnmatch(n, a)]
        if not hit:
            sys.exit(f"nothing matches {a}")
        names += [n for n in hit if n not in names]
    jobs = [(cat[n], n) for n in names]
    t = time.time()
    if alone or len(jobs) == 1:
        done = [run(q) for q in jobs]
    else:
        with mp.get_context("spawn").Pool(min(3, len(jobs))) as p:
            done = list(p.imap_unordered(run, jobs))
    slow = sorted(done, key=lambda q: -q[2])[:3]
    print(f"{len(done)} files in {time.time() - t:.1f}s, slowest: " + ", ".join(f"{q[1]} {q[2]:.1f}s" for q in slow))
    music = importlib.import_module("music")
    if any(q[1] in music.STEMS for q in done):
        music.balance()
    bad = [q for q in done if q[3]]
    for q in bad:
        print(f"FAILED {q[1]}\n{q[3]}")
    if bad:
        sys.exit(1)


if __name__ == "__main__":
    main(sys.argv[1:])
