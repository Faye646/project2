"""python sheet.py out.png cols img... : a labelled contact sheet."""
import sys, os
from PIL import Image, ImageDraw
out, cols, fs = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
w, h = 640, 360
s = Image.new('RGB', (cols * w, -(-len(fs) // cols) * h))
for i, f in enumerate(fs):
    s.paste(Image.open(f).convert('RGB').resize((w, h)), (i % cols * w, i // cols * h))
    ImageDraw.Draw(s).text((i % cols * w + 6, i // cols * h + 4), os.path.basename(f)[:-4], fill=(255, 0, 0), font_size=26)
s.save(out)
