"""Puts pictures side by side on one sheet:  python3 tools/dev/sheet.py out.png columns width_of_one picture picture ..."""
import sys
from PIL import Image

out, columns, width = sys.argv[1], int(sys.argv[2]), int(sys.argv[3])
pictures = [Image.open(f).convert('RGB') for f in sys.argv[4:]]
height = int(pictures[0].height * width / pictures[0].width)
sheet = Image.new('RGB', (columns * width, (len(pictures) + columns - 1) // columns * height))
for i, p in enumerate(pictures):
    sheet.paste(p.resize((width, height), Image.LANCZOS), (i % columns * width, i // columns * height))
sheet.save(out)
