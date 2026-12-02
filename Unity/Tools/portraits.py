"""The argument's 立绘 (the user, 2026-11-30: "人物立绘源文件我放进来了，然后主角的立绘也要换成 main character 的立绘"):

  · the three keepers from 人物立绘.psd (the project's root, not in git): its groups 屠夫, 老太, 小女孩老板, each composited
    on its own (the 背景 layer left out), the whole 3500 square canvas kept so that the three stand as they were drawn
    against each other, taken down to 1400 square;
  · the main character, the player, from the school portfolio's 人物定稿.jpg ("Main Character player", on white): cut out
    of the white (everything white that reaches the picture's edge, and any big white hole, e.g. between an arm and the
    body; its edge pulled in a pixel and softened, so no white rim shows over the shop behind), and stood on a canvas of
    the same 1400 square, taken up so that his head is about as big as theirs, as high as theirs.

    python Unity/Tools/portraits.py [人物立绘.psd] [人物定稿.jpg]   -> Unity/Assets/Resources/UI/Portraits/{butcher,granny,girl,chef}.png
"""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter
from psd_tools import PSDImage
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(HERE, '..', 'Assets', 'Resources', 'UI', 'Portraits')
SIZE = 1400
KEEPERS = {'屠夫': 'butcher', '老太': 'granny', '小女孩老板': 'girl'}


def keepers(psd_path):
    psd = PSDImage.open(psd_path)
    W, H = psd.size
    done = []
    for group in psd:
        key = KEEPERS.get(group.name)
        if key is None or not group.is_group():
            continue
        canvas = Image.new('RGBA', (W, H), (0, 0, 0, 0))
        im = group.composite()
        canvas.alpha_composite(im.convert('RGBA'), (group.bbox[0], group.bbox[1]))
        canvas = canvas.resize((SIZE, SIZE), Image.LANCZOS)
        canvas.save(os.path.join(OUT, key + '.png'))
        print(key, group.name, 'content', canvas.getbbox())
        done.append(key)
    missing = set(KEEPERS.values()) - set(done)
    if missing:
        sys.exit(f'not in the PSD: {missing}')


def chef(jpg_path):
    """The main character cut out of the white of 人物定稿.jpg (3700 × 2500; the boy stands at its left, the system character
    and the captions to his right and under him are left out by the crop)."""
    src = Image.open(jpg_path).convert('RGB')
    if src.size != (3700, 2500):
        print('note: 人物定稿.jpg is', src.size, '(the crop below was measured on 3700 × 2500)')
    crop = src.crop((280, 300, 895, 2075))
    rgb = np.asarray(crop).astype(np.int16)
    white = rgb.min(axis=2) >= 236
    lab, n = ndimage.label(white)
    edge = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    sizes = ndimage.sum(np.ones_like(lab), lab, index=np.arange(1, n + 1))
    bg = np.zeros_like(white)
    for k in range(1, n + 1):
        if k in edge or sizes[k - 1] > 400:          # (a white hole bigger than an eye's glint: background)
            bg |= lab == k
    fg = ~bg
    fg = ndimage.binary_opening(fg, iterations=1)    # (stray specks of the JPEG's noise)
    fg = ndimage.binary_erosion(fg, iterations=1)    # (the rim blended with the white)
    alpha = Image.fromarray((fg * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    cut = crop.convert('RGBA')
    cut.putalpha(alpha)
    cut = cut.crop(cut.getbbox())
    w, h = cut.size
    print('chef cut out', cut.size)
    # drawn full length, he is taken up to 1.3 times the canvas's height, so that his head is about as big as the keepers'
    # (they are drawn half length, close): his head a tenth of the way down, in the middle; below his knees off the canvas
    # (and his thighs, in the game, behind the box along the bottom)
    s = 1.3 * SIZE / h
    cut = cut.resize((round(w * s), round(h * s)), Image.LANCZOS)
    canvas = Image.new('RGBA', (SIZE, SIZE), (0, 0, 0, 0))
    canvas.alpha_composite(cut.crop((0, 0, cut.width, SIZE - 140)), ((SIZE - cut.width) // 2, 140))
    canvas.save(os.path.join(OUT, 'chef.png'))
    print('chef', 'content', canvas.getbbox())


def system(jpg_path):
    """The 系统 (the little bun with a sprout on its head, the user's drawing beside the main character in 人物定稿.jpg,
    captioned "Main Character system") cut out of the white the same way, for the story's dialogue (the user, 2026-12-01:
    "厨师和系统说话都放厨师和系统的立绘啊，不然我不白画了吗"). On a square canvas of its own, a little room round it."""
    src = Image.open(jpg_path).convert('RGB')
    crop = src.crop((930, 1110, 1290, 1470))                # (measured on 3700 × 2500: above its caption)
    rgb = np.asarray(crop).astype(np.int16)
    white = rgb.min(axis=2) >= 236
    lab, n = ndimage.label(white)
    edge = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    sizes = ndimage.sum(np.ones_like(lab), lab, index=np.arange(1, n + 1))
    bg = np.zeros_like(white)
    for k in range(1, n + 1):
        if k in edge or sizes[k - 1] > 400:
            bg |= lab == k
    fg = ndimage.binary_opening(~bg, iterations=1)
    fg = ndimage.binary_erosion(fg, iterations=1)
    alpha = Image.fromarray((fg * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    cut = crop.convert('RGBA')
    cut.putalpha(alpha)
    cut = cut.crop(cut.getbbox())
    side = int(max(cut.size) * 1.12)
    canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
    canvas.alpha_composite(cut, ((side - cut.width) // 2, side - cut.height - (side - max(cut.size)) // 4))
    canvas.save(os.path.join(OUT, 'system.png'))
    print('system cut out', cut.size, 'on', canvas.size)


def main():
    os.makedirs(OUT, exist_ok=True)
    psd = sys.argv[1] if len(sys.argv) > 1 else os.path.join(REPO, '人物立绘.psd')
    jpg = sys.argv[2] if len(sys.argv) > 2 else r'E:\reports\人物\原图及素材\人物定稿.jpg'
    keepers(psd)
    chef(jpg)
    system(jpg)
    print('ok ->', os.path.normpath(OUT))


if __name__ == '__main__':
    main()
