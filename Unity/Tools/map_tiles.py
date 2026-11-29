"""Cuts 《清明上河图》 into the scroll map's tiles: Unity/Assets/Resources/Map/qm_00.jpg … (2048 px of the painting's width
each and its full 1800 px height, on 2048 × 2048 squares) and map.json (the tiles' widths and the
whole painting's size), which MapScreen reads.

The image is Wikimedia Commons' File:Alongtheriver_QingMing.jpg (Zhang Zeduan, 38414 × 1800, public domain; check the
source's terms again before any commercial use). Fetch it once, then:
    curl -L -A "<a client name>" -o qingming.jpg "https://upload.wikimedia.org/wikipedia/commons/8/86/Alongtheriver_QingMing.jpg"
    python Unity/Tools/map_tiles.py qingming.jpg
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), 'Assets', 'Resources', 'Map')
TILE = 2048

Image.MAX_IMAGE_PIXELS = None
im = Image.open(sys.argv[1]).convert('RGB')
w, h = im.size
os.makedirs(OUT, exist_ok=True)
widths = []
for k, x in enumerate(range(0, w, TILE)):
    tw = min(TILE, w - x)
    # each tile on a 2048 × 2048 square (power-of-two sides: it compresses, mipmaps and all, on every platform); the
    # painting in its top-left corner, its edge row and column run on into the rest
    tile = Image.new('RGB', (TILE, TILE))
    tile.paste(im.crop((x, 0, x + tw, h)), (0, 0))
    if tw < TILE:
        tile.paste(tile.crop((tw - 1, 0, tw, h)).resize((TILE - tw, h)), (tw, 0))
    if h < TILE:
        tile.paste(tile.crop((0, h - 1, TILE, h)).resize((TILE, TILE - h)), (0, h))
    path = os.path.join(OUT, f'qm_{k:02d}.jpg')
    tile.save(path, quality=84, optimize=True)
    widths.append(tw)
    print(path, tile.size, os.path.getsize(path) // 1024, 'KB')
with open(os.path.join(OUT, 'map.json'), 'w', encoding='utf-8') as f:
    json.dump({'source': 'Wikimedia Commons File:Alongtheriver_QingMing.jpg (Zhang Zeduan, public domain)',
               'width': w, 'height': h, 'tile': TILE, 'widths': widths}, f, ensure_ascii=False, indent=2)
print(len(widths), 'tiles')
