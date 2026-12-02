"""Builds the brush hand the argument's lines are said in (the user, 2026-11-30: "中文用毛笔可爱的，英文你选一个合适的"):

  Assets/Resources/Fonts/BianHeBrush-Regular.ttf   马善政毛笔楷书 Ma Shan Zheng (Google Fonts, SIL OFL 1.1), subset as
                                                   build_font.py does (GB2312 level 1 plus every character the game
                                                   uses) and renamed: a subset is a modified version under the OFL
  Assets/Resources/Fonts/CaveatBrush-Regular.ttf   Caveat Brush (Google Fonts, SIL OFL 1.1), for English, as it is

Their licences are OFL_MaShanZheng.txt and OFL_CaveatBrush.txt beside them. Rerun this after adding text that uses
rarer characters.
    curl -L -o MaShanZheng-Regular.ttf "https://github.com/google/fonts/raw/main/ofl/mashanzheng/MaShanZheng-Regular.ttf"
    curl -L -o CaveatBrush-Regular.ttf "https://github.com/google/fonts/raw/main/ofl/caveatbrush/CaveatBrush-Regular.ttf"
    python Unity/Tools/build_brush_font.py MaShanZheng-Regular.ttf CaveatBrush-Regular.ttf
"""
import glob
import os
import shutil
import sys

from fontTools import subset
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
UNITY = os.path.dirname(HERE)
REPO = os.path.dirname(UNITY)
OUT = os.path.join(UNITY, 'Assets', 'Resources', 'Fonts')

chars = {chr(c) for c in range(0x20, 0x7f)}
for hi in list(range(0xA1, 0xAA)) + list(range(0xB0, 0xD8)):  # GB2312 symbols + level-1 hanzi
    for lo in range(0xA1, 0xFF):
        try:
            chars.add(bytes([hi, lo]).decode('gb2312'))
        except UnicodeDecodeError:
            pass
sources = glob.glob(os.path.join(REPO, '*.json'))
sources += glob.glob(os.path.join(UNITY, 'Assets', '**', '*.cs'), recursive=True)
sources += glob.glob(os.path.join(UNITY, 'Assets', 'Resources', '**', '*.json'), recursive=True)
for p in sources:
    chars |= set(open(p, encoding='utf-8').read())
chars |= set('·「」『』…—～！？，。、：；（）《》【】％')
chars = ''.join(sorted(c for c in chars if c.isprintable()))

font = TTFont(sys.argv[1])
have = font.getBestCmap()
print(len(chars), 'characters wanted,', sum(1 for c in chars if ord(c) in have), 'in Ma Shan Zheng')
opt = subset.Options()
opt.layout_features = ['*']
opt.name_IDs = ['*']
opt.notdef_outline = True
s = subset.Subsetter(opt)
s.populate(text=chars)
s.subset(font)
names = {1: 'BianHe Brush', 4: 'BianHe Brush Regular', 6: 'BianHeBrush-Regular', 16: 'BianHe Brush', 17: 'Regular'}
for rec in font['name'].names:
    if rec.nameID in names:
        rec.string = names[rec.nameID]
path = os.path.join(OUT, 'BianHeBrush-Regular.ttf')
font.save(path)
print(path, os.path.getsize(path) // 1024, 'KB')

latin = os.path.join(OUT, 'CaveatBrush-Regular.ttf')
shutil.copyfile(sys.argv[2], latin)
print(latin, os.path.getsize(latin) // 1024, 'KB')
