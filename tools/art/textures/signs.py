"""Names for the boards of the signposts, brushed on by somebody from the village. White, the shader gives them their colour.

The places and their order come from Curio.cs, two to a row, so the picture and the game cannot disagree.
The Thai names come from the word list of the game, tools/words/thai_1_game.txt.
"""
import os
import re

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, map_coordinates

import swtex as T
from swtex import ROOT

ACROSS, DOWN, W, H = 2, 8, 512, 128
CODE = os.path.join(ROOT, "Assets", "Game", "Stillwind", "Interact", "Curio.cs")
FONTS = os.path.join(ROOT, "Assets", "UI", "Resources", "Stillwind", "Fonts")
WORDS = os.path.join(ROOT, "tools", "words", "thai_1_game.txt")


def names():
    part = re.search(r"s_Places =\s*\{(.*?)\n\s*\};", open(CODE, encoding="utf-8").read(), re.S).group(1)
    out = [board for _, _, board in re.findall(r'\("(\w+)", "([^"]+)", "([^"]+)"\)', part)]
    assert 0 < len(out) <= ACROSS * DOWN, f"{len(out)} names for {ACROSS * DOWN} fields"
    return out


def thai(name):
    for line in open(WORDS, encoding="utf-8"):
        if line.startswith(name + " => "):
            return line.split(" => ")[1].strip()
    raise SystemExit(f"no Thai for the signpost {name!r} in {WORDS}")


def noise(shape, size, r):
    n = gaussian_filter(r.standard_normal(shape), size, mode="wrap")
    return n / n.std()


def letters(text, r, ss=3, font_file="Hand.ttf"):
    """Coverage of one name, as large as its field allows, a little uneven like every brush."""
    w, h, size = W * ss, H * ss, 104 * ss
    while True:
        font, fat = ImageFont.truetype(os.path.join(FONTS, font_file), size), round(size * 0.028)
        box = font.getbbox(text, stroke_width=fat)
        if box[2] - box[0] <= w - 22 * ss and box[3] - box[1] <= h - 10 * ss:
            break
        size -= ss
    im = Image.new("L", (w, h))
    ImageDraw.Draw(im).text(((w - box[0] - box[2]) / 2, (h - box[1] - box[3]) / 2), text, 255, font, stroke_width=fat, stroke_fill=255)
    a = np.asarray(im, np.float32) / 255
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    a = map_coordinates(a, [y + noise((h, w), 26 * ss, r) * 1.1 * ss, x + noise((h, w), 26 * ss, r) * 1.1 * ss], order=1)
    edge = gaussian_filter(a, 1.6 * ss) + noise((h, w), 1.3 * ss, r) * 0.055 + noise((h, w), 6 * ss, r) * 0.035
    a = np.clip((edge - 0.43) / 0.16, 0, 1)
    dry = noise((h, w), (0.8 * ss, 9 * ss), r)                         # where the brush ran dry
    a *= 1 - 0.5 * np.clip((dry - 1.35) / 0.5, 0, 1)
    return a.reshape(H, ss, W, ss).mean((1, 3))


def boards(file, font_file, words, ss=3):
    out = np.zeros((H * DOWN, W * ACROSS, 4), np.uint8)
    out[..., :3] = 255
    for i, n in enumerate(names()):
        y, x = i // ACROSS * H, i % ACROSS * W
        out[y:y + H, x:x + W, 3] = np.round(letters(words(n), np.random.default_rng(40 + i), ss, font_file) * 255)
    T.write("Fx", file, out)


def sign_names():
    boards("sign_names", "Hand.ttf", lambda n: n)


def sign_names_th():
    boards("sign_names_th", "ThaiHand.ttf", thai)


def show(name, pv):
    im = Image.open(os.path.join(T.OUT, "Fx", name + ".png"))
    back = Image.new("RGBA", im.size, (63, 128, 134, 255))
    back.alpha_composite(im)
    back.convert("RGB").save(os.path.join(T.PREV, name + ".png"))


BUILD = {"sign_names": sign_names, "sign_names_th": sign_names_th}
PREVIEW = {"sign_names": show, "sign_names_th": show}
