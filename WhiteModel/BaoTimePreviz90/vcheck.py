"""python vcheck.py video.mp4: length, streams, loudness, black/odd frames, and jumps that are not at a cut."""
import sys, subprocess, re, numpy as np
import b9_post as P, b9_timeline as TL, b9_camera as C
f = sys.argv[1]
r = subprocess.run([P.FFMPEG, '-i', f, '-af', 'volumedetect', '-vn', '-f', 'null', '-'], capture_output=True, text=True, encoding='utf-8', errors='replace').stderr
print(re.findall(r'Duration: \S+|Video: .{0,60}|Audio: .{0,40}|\w+_volume: \S+', r))
raw = subprocess.run([P.FFMPEG, '-v', 'error', '-i', f, '-vf', 'scale=96:54', '-pix_fmt', 'gray', '-f', 'rawvideo', '-'], capture_output=True).stdout
a = np.frombuffer(raw, np.uint8).reshape(-1, 54, 96).astype(float)
d = np.abs(np.diff(a, axis=0)).mean((1, 2))
cuts = {round(s[0] * 24) for s in C.SHOTS}
print('frames', len(a), 'black', [i for i in range(len(a)) if a[i].mean() < 4][:5])
print('jumps not at a cut:', [(round((i + 1) / 24, 2), round(d[i])) for i in range(len(d)) if d[i] > 22 and not {i, i + 1, i + 2} & cuts])
