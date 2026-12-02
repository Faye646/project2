"""Records a demo video from the Windows player (Builds/Windows/BianHe.exe), which plays the demo by itself and quits.

With -video (the default: GameFlow.PlayForVideo, the shop opening, cooking the orders, the table eating, close-ups of the
other dishes in the wok and on the trays) its window is filmed off the screen with ffmpeg (gdigrab, from the
imageio-ffmpeg package) and the splash screen trimmed off the start: that demo keeps to the real clock, so the window
has to stay in front, uncovered.

Any other run (-hallvideo: a business day in the 大堂 alone, GameFlow.PlayHallVideo) saves its own frames instead
(GameFlow.RecordFrames, -record: 30 a second of game time, or as -fps says, only the game's picture, whatever covers its
window or has the focus), and what is heard with them, which ffmpeg then makes into the video, at 1920×1080.

    python Unity/Tools/record_video.py <out.mp4> [player switches, default -video]
    python Unity/Tools/record_video.py 大堂营业.mp4 -hallvideo -stage 2 -own 3 -cash 300
    python Unity/Tools/record_video.py 游戏演示.mp4 -gamedemo -fps 60
    python Unity/Tools/record_video.py 游戏演示.mp4 -gamedemo -fps 60
    python Unity/Tools/record_video.py 游戏演示.mp4 -gamedemo -fps 60
"""
import ctypes
import os
import shutil
import subprocess
import sys
import tempfile
import time
from ctypes import wintypes

import imageio_ffmpeg

OUT = sys.argv[1]
SWITCHES = sys.argv[2:] or ['-video']
EXE = 'E:/project2/Builds/Windows/BianHe.exe'
FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()
FPS = SWITCHES[SWITCHES.index('-fps') + 1] if '-fps' in SWITCHES else '30'
# the frames are full-range BT.601 JPEGs: the video gets the limited range and BT.709 that phones and web players expect
STANDARD_COLOUR = ('scale=in_range=pc:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709:flags=lanczos+accurate_rnd+full_chroma_int,'
                   'format=yuv420p')


def record_frames():
    frames = tempfile.mkdtemp(prefix='bianhe_frames_')
    t0 = time.time()
    try:
        game = subprocess.Popen([EXE, '-screen-width', '1920', '-screen-height', '1080', '-screen-fullscreen', '0',
                                 '-record', frames, *SWITCHES])
        try:
            game.wait(timeout=3600)
        except subprocess.TimeoutExpired:
            game.kill()
            sys.exit('the demo did not finish')
        n = len([f for f in os.listdir(frames) if f.endswith('.jpg')])
        if n == 0:
            sys.exit('no frames recorded')
        # what was heard (GameFlow.RecordFrames: raw float samples, in step with the frames), under the pictures
        sound_in, sound_out = [], []
        pcm, info = os.path.join(frames, 'audio.f32'), os.path.join(frames, 'audio.txt')
        if os.path.exists(pcm) and os.path.getsize(pcm) > 0 and os.path.exists(info):
            rate, channels = open(info).read().split()
            sound_in = ['-f', 'f32le', '-ar', rate, '-ac', channels, '-i', pcm]
            sound_out = ['-c:a', 'aac', '-b:a', '160k', '-shortest']
        subprocess.run([FFMPEG, '-y', '-loglevel', 'error', '-framerate', FPS, '-i', os.path.join(frames, 'frame_%05d.jpg'),
                        *sound_in,
                        '-vf', STANDARD_COLOUR, '-c:v', 'libx264', '-preset', 'medium', '-crf', '20',
                        '-color_range', 'tv', '-colorspace', 'bt709', '-color_primaries', 'bt709', '-color_trc', 'bt709',
                        *sound_out, '-movflags', '+faststart', OUT], check=True)
        print('recorded', n, 'frames,', round(n / float(FPS), 1), 's of video, in', round(time.time() - t0, 1), 's ->', OUT, flush=True)
    finally:
        shutil.rmtree(frames, ignore_errors=True)


def grab_window():
    raw = OUT + '.raw.mp4'
    w0, h0 = 1600, 900
    user32 = ctypes.windll.user32
    user32.SetProcessDPIAware()   # physical pixels, as gdigrab sees the desktop
    game = subprocess.Popen([EXE, '-screen-width', str(w0), '-screen-height', str(h0), '-screen-fullscreen', '0', *SWITCHES])
    hwnd = 0
    for _ in range(200):
        time.sleep(0.1)
        hwnd = user32.FindWindowW(None, '汴河两岸')
        if hwnd:
            break
    if not hwnd:
        game.kill()
        sys.exit('no game window')
    rc = wintypes.RECT()
    for _ in range(300):   # until the player has sized its window
        user32.GetClientRect(hwnd, ctypes.byref(rc))
        if rc.right - rc.left >= w0 * 0.9:
            break
        time.sleep(0.05)
        hwnd = user32.FindWindowW(None, '汴河两岸') or hwnd
    user32.SetForegroundWindow(hwnd)
    time.sleep(0.2)
    user32.GetClientRect(hwnd, ctypes.byref(rc))
    pt = wintypes.POINT(0, 0)
    user32.ClientToScreen(hwnd, ctypes.byref(pt))
    w, h = (rc.right - rc.left) // 2 * 2, (rc.bottom - rc.top) // 2 * 2
    print('window client', pt.x, pt.y, w, h, flush=True)
    ff = subprocess.Popen([FFMPEG, '-y', '-loglevel', 'error', '-f', 'gdigrab', '-framerate', '30',
                           '-draw_mouse', '0', '-offset_x', str(pt.x), '-offset_y', str(pt.y), '-video_size', f'{w}x{h}',
                           '-i', 'desktop', '-c:v', 'libx264', '-preset', 'veryfast', '-crf', '20', '-pix_fmt', 'yuv420p',
                           raw], stdin=subprocess.PIPE)
    t0 = time.time()
    while game.poll() is None and time.time() - t0 < 180:
        time.sleep(0.25)
        user32.SetForegroundWindow(hwnd)
    ff.communicate(b'q')
    if game.poll() is None:
        game.kill()
    # the first seconds are the splash screen: cut, and the rest kept as it is
    subprocess.run([FFMPEG, '-y', '-loglevel', 'error', '-ss', '2.6', '-i', raw, '-c:v', 'libx264',
                    '-preset', 'medium', '-crf', '20', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', OUT], check=True)
    os.remove(raw)
    print('recorded', round(time.time() - t0, 1), 's ->', OUT, flush=True)


if '-video' in SWITCHES:
    grab_window()
else:
    record_frames()
