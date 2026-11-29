"""
Titles on the stage video's frames (Unity's StageVideo) and the video itself: each stage's name in a paper box at the
top left for its first seconds, fading out; then H.264 at 24 fps (the poses change 12 times a second).

PYTHONUTF8=1 python WhiteModel/stage_video_titles.py <frames dir> <out.mp4>
"""
import os
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont

FPS = 12
SRC, OUT = sys.argv[1], sys.argv[2]
FFMPEG = os.path.expanduser(r"~\AppData\Roaming\Python\Python313\site-packages\imageio_ffmpeg\binaries\ffmpeg-win-x86_64-v7.1.exe")
PAPER, INK, SOFT = (246, 239, 226), (74, 51, 34), (120, 96, 76)
big = ImageFont.truetype(r"C:\Windows\Fonts\msyhbd.ttc", 44)
small = ImageFont.truetype(r"C:\Windows\Fonts\msyh.ttc", 24)
TABLES = {1: "一张桌", 2: "两张桌", 3: "三张桌"}
SUB = "客人进门坐下 · 小二从后厨端菜 · 有菜就点头吃"

stages = []
for line in open(os.path.join(SRC, "stages.txt"), encoding="utf-8"):
    first, name, tables = line.rstrip("\n").split("\t")
    stages.append((int(first), name, int(tables)))
frames = sorted(f for f in os.listdir(SRC) if f.startswith("f_") and f.endswith(".png"))
out_dir = os.path.join(SRC, "..", "titled")
os.makedirs(out_dir, exist_ok=True)
for f in frames:
    i = int(f[2:-4])
    first, name, tables = max((s for s in stages if s[0] <= i), key=lambda s: s[0])
    t = (i - first) / FPS
    im = Image.open(os.path.join(SRC, f)).convert("RGBA")
    a = 1.0 if t < 2.6 else max(0.0, 1 - (t - 2.6) / 0.5)
    if a > 0:
        layer = Image.new("RGBA", im.size, (0, 0, 0, 0))
        d = ImageDraw.Draw(layer)
        title = f"{name} · {TABLES[tables]}"
        w = max(d.textlength(title, font=big), d.textlength(SUB, font=small)) + 56
        d.rounded_rectangle((30, 28, 30 + w, 28 + 118), 14, fill=PAPER + (int(225 * a),))
        d.text((58, 40), title, fill=INK + (int(255 * a),), font=big)
        d.text((58, 98), SUB, fill=SOFT + (int(255 * a),), font=small)
        im = Image.alpha_composite(im, layer)
    im.convert("RGB").save(os.path.join(out_dir, f))
subprocess.run([FFMPEG, "-hide_banner", "-loglevel", "error", "-y", "-framerate", str(FPS), "-i", os.path.join(out_dir, "f_%04d.png"),
                "-vf", "fps=24,format=yuv420p", "-c:v", "libx264", "-crf", "18", "-movflags", "+faststart", OUT], check=True)
print(OUT, len(frames), "frames")
