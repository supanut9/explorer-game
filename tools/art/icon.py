"""The picture of the app: cuts a square out of a screenshot and gives it the rounded shape of a Mac icon.

    AWAKE=1 SIZE="1024 1024" tools/dev/robot.sh scenes <new folder> icon     (48 looks at the whale)
    python3 tools/art/icon.py <picture.jpg> [left top side]                  (writes Assets/UI/icon.png)

Builder puts it into the game.
"""
import os, sys
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "UI", "icon.png")
SIZE, BODY, ROUND, DROP = 1024, 824, 185, 10  # Apple's grid: the shape does not fill the square


def rounded(body, r, fine=4):
    m = Image.new("L", (body * fine, body * fine), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, body * fine - 1, body * fine - 1), r * fine, fill=255)
    return m.resize((body, body), Image.LANCZOS)


def icon(picture):
    face = picture.convert("RGB").resize((BODY, BODY), Image.LANCZOS)
    # An icon is seen small, between others: more contrast and colour than the game itself has.
    for change, much in ((ImageEnhance.Contrast, 1.22), (ImageEnhance.Color, 1.42), (ImageEnhance.Brightness, 1.06)):
        face = change(face).enhance(much)
    mask, edge = rounded(BODY, ROUND), (SIZE - BODY) // 2
    shadow = Image.new("L", (SIZE, SIZE), 0)
    shadow.paste(mask, (edge, edge + DROP))
    shadow = shadow.filter(ImageFilter.GaussianBlur(14)).point(lambda v: int(v * 0.35))
    under, over = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0)), Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    under.putalpha(shadow)
    over.paste(face, (edge, edge), mask)
    return Image.alpha_composite(under, over)


if __name__ == "__main__":
    source = Image.open(sys.argv[1])
    left, top, side = map(int, sys.argv[2:5]) if len(sys.argv) > 4 else (0, 0, min(source.size))
    if left + side > source.width or top + side > source.height:
        sys.exit(f"The square does not fit into {source.size}.")
    out = sys.argv[5] if len(sys.argv) > 5 else OUT
    icon(source.crop((left, top, left + side, top + side))).save(out, optimize=True)
    print(out, os.path.getsize(out) // 1024, "KB")
