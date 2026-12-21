"""python tile.py <folder of fNNNN.png> <step> <prefix>: contact sheets with times, 64 a page."""
from PIL import Image, ImageDraw
import glob, sys
d, step, pre = sys.argv[1], int(sys.argv[2]), sys.argv[3]
fs = [f for f in sorted(glob.glob(d + '/f*.png')) if int(f[-8:-4]) % step == 0]
for p in range(0, len(fs), 64):
    s = Image.new('RGB', (8 * 320, 8 * 180))
    for i, f in enumerate(fs[p:p + 64]):
        s.paste(Image.open(f).convert('RGB').resize((320, 180)), (i % 8 * 320, i // 8 * 180))
        ImageDraw.Draw(s).text((i % 8 * 320 + 4, i // 8 * 180 + 2), '%.1f' % (int(f[-8:-4]) / 24), fill=(255, 0, 0), font_size=20)
    s.save('%s%d.png' % (pre, p // 64))
