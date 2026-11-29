"""
The hall in three looks with the paper figures (Unity's CharacterMotion -still … -style now|story|plain), side by side:
WhiteModel/StyleTest/场景画风统一_对比.png. The user (2026-11-26): unify the hall's look and colours with the figures,
the hall is "有点太写实了".

PYTHONUTF8=1 python WhiteModel/char_style_sheet.py shusheng
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FID = sys.argv[1] if len(sys.argv) > 1 else "shusheng"
SRC = os.path.join(HERE, "Characters", FID, "motion")
OUT = os.path.join(HERE, "StyleTest", "场景画风统一_对比.png")

BG, INK, SOFT = (246, 239, 226), (74, 51, 34), (120, 96, 76)
F, FB = r"C:\Windows\Fonts\msyh.ttc", r"C:\Windows\Fonts\msyhbd.ttc"
title_f, sub_f, head_f, note_f = (ImageFont.truetype(FB, 44), ImageFont.truetype(F, 24), ImageFont.truetype(FB, 30),
                                  ImageFont.truetype(F, 22))
COLS = [
    ("now", "① 现在：水彩光影", ["老师定的风格 C", "木纹、光斑、阴影都比较写实"]),
    ("story", "② 淡彩", ["贴图只留大色块，去掉光斑", "阴影变浅，颜色更淡", "描边加深加粗，人物略带暖色"]),
    ("plain", "③ 平涂", ["两色平涂，游戏里已有的开关", "最卡通，颜色最亮"]),
]
WIDE = (250, 60, 1450, 860)        # the door and the table
CLOSE = (720, 130, 1240, 520)      # the table
CW, CH, GAP, LEFT = 780, 520, 18, 40
W = LEFT * 2 + 3 * CW + 2 * GAP
H = 160 + 50 + CH + 20 + CH + 30 + 3 * 32 + 60
sheet = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(sheet)
d.text((LEFT, 30), "场景画风统一：三种对比（人物不变）", fill=INK, font=title_f)
d.text((LEFT, 98), "同一帧，游戏镜头拉到最近；只换场景的渲染，是一个总开关，定了哪种整个游戏都跟着变", fill=SOFT, font=sub_f)
y = 160
for k, (key, name, notes) in enumerate(COLS):
    x = LEFT + k * (CW + GAP)
    d.text((x, y), name, fill=INK, font=head_f)
    im = Image.open(os.path.join(SRC, f"still_{key}.png")).convert("RGB")
    sheet.paste(im.crop(WIDE).resize((CW, CH), Image.LANCZOS), (x, y + 50))
    sheet.paste(im.crop(CLOSE).resize((CW, CH), Image.LANCZOS), (x, y + 50 + CH + 20))
    for i, line in enumerate(notes):
        d.text((x, y + 50 + 2 * CH + 50 + i * 32), "· " + line, fill=INK if i == 0 else SOFT, font=note_f)
sheet.save(OUT)
print(OUT, sheet.size)
