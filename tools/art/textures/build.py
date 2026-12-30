"""Build Stillwind textures.

python3 tools/art/textures/build.py grass_meadow leaves_oak     build by name (and refresh the previews)
python3 tools/art/textures/build.py --list                      names by group
python3 tools/art/textures/build.py -j 3 grass_meadow ...       up to 3 worker processes
python3 tools/art/textures/build.py --draft grass_meadow        half the supersampling, for a quick look
"""
import importlib
import sys
import time
from concurrent.futures import ProcessPoolExecutor

MODULES = ("terrain", "materials", "barks", "foliage", "flowers", "fx", "noisemaps", "signs", "homes")


def registry():
    out = {}
    for m in MODULES:
        try:
            mod = importlib.import_module(m)
        except ModuleNotFoundError as e:
            if e.name != m:
                raise
            continue
        out.update({k: (m, f) for k, f in mod.BUILD.items()})
    return out


def one(name, draft=False):
    t = time.time()
    m, f = registry()[name]
    f(**({"ss": 1} if draft else {}))
    import preview
    getattr(importlib.import_module(m), "PREVIEW", {}).get(name, default_preview)(name, preview)
    return f"{name:18s} {time.time() - t:5.1f} s"


def default_preview(name, pv):
    (pv.over if pv.find(name, "_a") == "Foliage" else pv.tiled)(name)


if __name__ == "__main__":
    a = sys.argv[1:]
    if "--list" in a or not a:
        for k, (m, _) in registry().items():
            print(f"{m:10s} {k}")
        sys.exit()
    draft = "--draft" in a
    jobs = int(a[a.index("-j") + 1]) if "-j" in a else 1
    names = [n for i, n in enumerate(a) if not n.startswith("-") and (i == 0 or a[i - 1] != "-j")]
    if min(jobs, len(names)) > 1:
        with ProcessPoolExecutor(min(jobs, 3)) as ex:
            for line in ex.map(one, names, [draft] * len(names)):
                print(line, flush=True)
    else:
        for n in names:
            print(one(n, draft), flush=True)
