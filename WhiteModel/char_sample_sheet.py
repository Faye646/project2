"""
The character samples side by side (2026-11-26): the renders of Unity's CharacterSample (one figure four ways in
the 初始 shop, game camera, the scene's light) in one labelled sheet, WhiteModel/StyleTest/人物做法对比_游戏实拍.png.

PYTHONUTF8=1 python WhiteModel/char_sample_sheet.py shusheng 书生
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FID = sys.argv[1] if len(sys.argv) > 1 else "shusheng"
NAME = sys.argv[2] if len(sys.argv) > 2 else "书生"
SRC = os.path.join(HERE, "Characters", FID, "unity")
OUT = os.path.join(HERE, "StyleTest", "人物做法对比_游戏实拍.png")

BG, INK, SOFT, LINE = (246, 239, 226), (74, 51, 34), (120, 96, 76), (214, 200, 180)
F = r"C:\Windows\Fonts\msyh.ttc"
FB = r"C:\Windows\Fonts\msyhbd.ttc"
title_f, sub_f, head_f, row_f, note_f = (ImageFont.truetype(FB, 46), ImageFont.truetype(F, 24), ImageFont.truetype(FB, 28),
                                         ImageFont.truetype(FB, 26), ImageFont.truetype(F, 22))

COLS = [
    ("card", "① 纸片", "设计文档原来的做法"),
    ("flat", "② 扁立体", "前后厚度 = 宽度的 45%"),
    ("mid", "③ 半立体", "前后厚度 = 宽度的 70%"),
    ("full", "④ 圆立体", "前后厚度 = 宽度"),
]
# (framing, caption, crop as fractions of the 2400×1600 render)
ROWS = [
    ("转身", "转身：面朝镜头、朝右、背对镜头（特写）", (0.14, 0.12, 0.86, 0.9)),
    ("最近", "一桌四人：远侧两人面朝镜头，近侧两人背对（游戏里能拉到的最近）", (0.2, 0.08, 0.8, 0.83)),
    ("特写", "同一桌，再拉近看画面（比游戏最近还近）", (0.1, 0.05, 0.9, 0.95)),
    ("门口", "门口排队的站着、走进来的侧着身（游戏最近）", (0.06, 0.0, 0.94, 0.88)),
    ("常用", "开店时的镜头（游戏常用缩放）", (0.16, 0.12, 0.84, 0.88)),
]
NOTES = {
    "card": ["你的画直接用，最省事", "永远正脸朝镜头，转不了身", "近侧的人本该背对镜头，也是正脸", "坐下只能截上半身摆在凳子上"],
    "flat": ["正面就是你的画", "能转身、能坐下，有真的影子", "侧面很薄，像一片厚纸板", "背面是我按正面推的"],
    "mid": ["正面仍是你的画", "侧面有了体积，不再是一片", "转到侧面贴图开始被拉长一点", "背面是我按正面推的"],
    "full": ["最像模型", "侧面贴图被拉长（袖口、竹叶）", "身子圆滚滚，像不倒翁", "要好看得补侧面原画或重画贴图"],
}

CW, CH, GAP, LEFT = 600, 400, 18, 40
W = LEFT * 2 + len(COLS) * CW + (len(COLS) - 1) * GAP


def text_h(font, s):
    b = font.getbbox(s)
    return b[3] - b[1]


rows_h = sum(54 + CH + 26 for _ in ROWS)
H = 150 + 100 + rows_h + 40 + 4 * 34 + 70
sheet = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(sheet)
d.text((LEFT, 34), f"人物做法对比：游戏实拍（{NAME}）", fill=INK, font=title_f)
d.text((LEFT, 100), "同一张原画放进初始店面；游戏镜头（斜 45°、俯 30°），场景同一套水彩光和影子。"
                     "立体的三版只差前后厚度，正面都和原画一样。", fill=SOFT, font=sub_f)
y = 160
for k, (_, name, sub) in enumerate(COLS):
    x = LEFT + k * (CW + GAP)
    d.text((x, y), name, fill=INK, font=head_f)
    d.text((x + d.textlength(name, font=head_f) + 14, y + 6), sub, fill=SOFT, font=sub_f)
y += 70
for framing, caption, (fx0, fy0, fx1, fy1) in ROWS:
    d.line((LEFT, y + 4, W - LEFT, y + 4), fill=LINE, width=2)
    d.text((LEFT, y + 12), caption, fill=INK, font=row_f)
    y += 54
    for k, (key, _, _) in enumerate(COLS):
        im = Image.open(os.path.join(SRC, f"{key}_{framing}.png")).convert("RGB")
        w, h = im.size
        im = im.crop((int(fx0 * w), int(fy0 * h), int(fx1 * w), int(fy1 * h)))
        # cover the cell, centred
        s = max(CW / im.width, CH / im.height)
        im = im.resize((round(im.width * s), round(im.height * s)), Image.LANCZOS)
        ox, oy = (im.width - CW) // 2, (im.height - CH) // 2
        sheet.paste(im.crop((ox, oy, ox + CW, oy + CH)), (LEFT + k * (CW + GAP), y))
    y += CH + 26
d.line((LEFT, y, W - LEFT, y), fill=LINE, width=2)
y += 20
for k, (key, name, _) in enumerate(COLS):
    x = LEFT + k * (CW + GAP)
    for i, line in enumerate(NOTES[key]):
        d.text((x, y + i * 34), "· " + line, fill=INK if i == 0 else SOFT, font=note_f)
y += 4 * 34 + 20
d.text((LEFT, y), "背面（后脑勺全是头发、外袍盖住后背）是按正面推出来的，哪里不对告诉我。", fill=SOFT, font=sub_f)
os.makedirs(os.path.dirname(OUT), exist_ok=True)
sheet.save(OUT)
print(OUT, sheet.size)
