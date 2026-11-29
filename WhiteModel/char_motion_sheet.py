"""
Key frames of the paper-puppet sample (Unity's CharacterMotion) in one labelled sheet,
WhiteModel/StyleTest/人物_纸片关节动_关键帧.png.

PYTHONUTF8=1 python WhiteModel/char_motion_sheet.py shusheng 书生
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
FID = sys.argv[1] if len(sys.argv) > 1 else "shusheng"
NAME = sys.argv[2] if len(sys.argv) > 2 else "书生"
SRC = os.path.join(HERE, "Characters", FID, "motion", "frames")
OUT = os.path.join(HERE, "StyleTest", "人物_纸片关节动_关键帧.png")
FPS = 12

BG, INK, SOFT = (246, 239, 226), (74, 51, 34), (120, 96, 76)
F, FB = r"C:\Windows\Fonts\msyh.ttc", r"C:\Windows\Fonts\msyhbd.ttc"
title_f, sub_f, cap_f = ImageFont.truetype(FB, 44), ImageFont.truetype(F, 24), ImageFont.truetype(F, 23)

SHOTS = [
    (0.5, "门口排队：纸片，轻轻起伏"),
    (2.0, "走路：身子左右晃，两只脚前后交替"),
    (2.5, "手臂一前一后摆（和脚相反），手跟着晃"),
    (3.5, "下摆慢半拍跟着摆，被脚步带着拉"),
    (4.83, "走到近侧凳子边"),
    (5.42, "坐下：胯和膝盖弯，线条弯得圆"),
    (6.67, "侧身坐、脸朝镜头，人物盖在凳子上"),
    (8.33, "吃饭只点头，手搭在桌上不动"),
]
CROP = (250, 80, 1450, 830)
CW, CH, GAP, LEFT, COLS = 600, 375, 18, 40, 4

rows = (len(SHOTS) + COLS - 1) // COLS
W = LEFT * 2 + COLS * CW + (COLS - 1) * GAP
H = 150 + rows * (CH + 60) + 70
sheet = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(sheet)
d.text((LEFT, 30), f"纸片关节动：手单独拆开、摆臂一前一后、侧身坐（{NAME}）", fill=INK, font=title_f)
d.text((LEFT, 96), "游戏镜头，拉到最近；动作每秒换 12 次（一拍二），视频见 人物_纸片关节动_样片.mp4", fill=SOFT, font=sub_f)
for i, (t, cap) in enumerate(SHOTS):
    f = int(round(t * FPS))
    im = Image.open(os.path.join(SRC, f"f_{f:03d}.png")).convert("RGB").crop(CROP).resize((CW, CH), Image.LANCZOS)
    x = LEFT + (i % COLS) * (CW + GAP)
    y = 150 + (i // COLS) * (CH + 60)
    sheet.paste(im, (x, y))
    d.text((x, y + CH + 10), f"{t:.1f} 秒  {cap}", fill=INK, font=cap_f)
d.text((LEFT, H - 50), "右手是左手翻过来复制的（原图里被袖子挡住）；关节、切口是我按你的画定的，哪里不对告诉我。", fill=SOFT, font=sub_f)
sheet.save(OUT)
print(OUT, sheet.size)
