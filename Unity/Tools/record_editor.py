"""Records the Unity editor itself playing the first day (GameFlow -firstday), for a video that shows the game played
inside the editor: Level1 opens in plain 三渲二 (-plaintoon: the watercolor off), the Scene view on the shop, Play is
pressed, the first day plays by itself in the Game view with a pointer showing each tap, and Play mode ends.

Only the editor's main window is filmed (Windows Graphics Capture through the windows-capture package: whatever
covers the window or has the focus, and without the real mouse pointer), 30 frames a second of the real clock, into
ffmpeg; the window is set to 2560×1440 first and the video made 1920×1080. Right after Play is pressed the editor
stands still for some seconds while it reloads its scripts; that still stretch (the same picture, frame after frame) is
cut to STILL_KEPT seconds. The editor side is Assets/Editor/EditorVideo.cs; nothing in the project is saved.

    python Unity/Tools/record_editor.py <out.mp4> [--showshop] [--keep-open] [--keep-master]

--showshop: nothing played, the restaurant shown off instead (GameFlow -showshop: no HUD, the camera's tour of it).

Don't use the editor window while it records (about three minutes): keys would go to it.
"""
import ctypes
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from ctypes import wintypes

import imageio_ffmpeg
import numpy as np
from windows_capture import WindowsCapture

UNITY = r'C:\Program Files\Unity\Hub\Editor\6000.5.3f1\Editor\Unity.exe'
PROJECT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..'))
FFMPEG = imageio_ffmpeg.get_ffmpeg_exe()
FPS = 30
WIN_W, WIN_H = 2560, 1440          # the editor window as it is filmed (physical pixels)
OUT_W, OUT_H = 1920, 1080
STILL_KEPT = 1.5                   # seconds of the editor standing still after Play that the video keeps

user32 = ctypes.windll.user32
dwmapi = ctypes.windll.dwmapi
user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))   # per-monitor aware: physical pixels throughout


def wait_for(path, timeout, proc=None):
    t0 = time.time()
    while not os.path.exists(path):
        if proc is not None and proc.poll() is not None:
            sys.exit(f'the editor quit before {os.path.basename(path)}')
        if time.time() - t0 > timeout:
            sys.exit(f'no {os.path.basename(path)} after {timeout} s')
        time.sleep(0.1)


def command(work, cmd):
    tmp = os.path.join(work, 'cmd.tmp')
    with open(tmp, 'w') as f:
        f.write(cmd)
    os.replace(tmp, os.path.join(work, 'cmd.txt'))


def main_window(pid):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def each(hwnd, _):
        p = wintypes.DWORD()
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(p))
        if p.value == pid and user32.IsWindowVisible(hwnd):
            n = user32.GetWindowTextLengthW(hwnd)
            buf = ctypes.create_unicode_buffer(n + 1)
            user32.GetWindowTextW(hwnd, buf, n + 1)
            rc = wintypes.RECT()
            user32.GetWindowRect(hwnd, ctypes.byref(rc))
            if 'Unity' in buf.value:
                found.append(((rc.right - rc.left) * (rc.bottom - rc.top), hwnd, buf.value))
        return True

    user32.EnumWindows(each, 0)
    return max(found)[1:] if found else (None, None)


def visible_rect(hwnd):
    rc = wintypes.RECT()
    dwmapi.DwmGetWindowAttribute(hwnd, 9, ctypes.byref(rc), ctypes.sizeof(rc))   # DWMWA_EXTENDED_FRAME_BOUNDS
    return rc


def place(hwnd):
    """The window restored and set so that what shows of it (the frame's invisible borders aside) is WIN_W × WIN_H at 0, 0."""
    user32.ShowWindow(hwnd, 9)   # SW_RESTORE
    time.sleep(0.5)
    for _ in range(3):
        outer, vis = wintypes.RECT(), visible_rect(hwnd)
        user32.GetWindowRect(hwnd, ctypes.byref(outer))
        l, t = vis.left - outer.left, vis.top - outer.top
        r, b = outer.right - vis.right, outer.bottom - vis.bottom
        user32.SetWindowPos(hwnd, 0, -l, -t, WIN_W + l + r, WIN_H + t + b, 0x0040)   # SWP_SHOWWINDOW
        time.sleep(0.6)
        vis = visible_rect(hwnd)
        if (vis.right - vis.left, vis.bottom - vis.top) == (WIN_W, WIN_H):
            break
    vis = visible_rect(hwnd)
    print('editor window', vis.left, vis.top, vis.right - vis.left, vis.bottom - vis.top, flush=True)
    activate(hwnd)


def activate(hwnd):
    """The editor made the active application: minimized and restored (it comes back where it was). In front is not enough:
    an editor that hasn't been activated this way doesn't tick in Edit mode, so it would never see a command."""
    user32.ShowWindow(hwnd, 6)               # SW_MINIMIZE
    time.sleep(0.6)
    user32.keybd_event(0x12, 0, 0, 0)        # a tap of Alt lets this process hand the focus over
    user32.keybd_event(0x12, 0, 2, 0)
    user32.ShowWindow(hwnd, 9)               # SW_RESTORE
    user32.SetForegroundWindow(hwnd)
    time.sleep(0.5)


class Recorder:
    """The window's frames as they come (Windows Graphics Capture), written to ffmpeg FPS times a second of the real clock:
    the latest one each time, so the video keeps time whatever the window's own frame rate."""

    def __init__(self, hwnd, out):
        self.latest = None
        self.lock = threading.Lock()
        self.size = None
        self.stopping = False
        self.frames = 0
        self.fresh_frames = []           # for each frame written: whether the picture changed (more than a spinner)
        self.small = None
        cap = WindowsCapture(cursor_capture=False, draw_border=False, window_hwnd=hwnd)

        @cap.event
        def on_frame_arrived(frame, control):
            if self.stopping:
                control.stop()
                return
            buf = frame.frame_buffer
            with self.lock:
                self.latest = np.ascontiguousarray(buf)   # (its memory is the capture's own only during this call)

        @cap.event
        def on_closed():
            pass

        self.control = cap.start_free_threaded()
        t0 = time.time()
        while self.latest is None:
            if time.time() - t0 > 10:
                sys.exit('no frames from the editor window')
            time.sleep(0.02)
        h, w = self.latest.shape[:2]
        self.size = (w // 2 * 2, h // 2 * 2)
        print('capturing', w, h, flush=True)
        self.ff = subprocess.Popen([FFMPEG, '-y', '-loglevel', 'error', '-f', 'rawvideo', '-pix_fmt', 'bgra',
                                    '-s', f'{self.size[0]}x{self.size[1]}', '-r', str(FPS), '-i', '-',
                                    '-c:v', 'h264_nvenc', '-preset', 'p5', '-rc', 'vbr', '-cq', '17', '-b:v', '0',
                                    '-pix_fmt', 'yuv420p', out], stdin=subprocess.PIPE)
        self.writer = threading.Thread(target=self.write, daemon=True)
        self.writer.start()

    def frame(self):
        with self.lock:
            f = self.latest
        small = f[::8, ::8, 1].astype(np.int16)   # every 8th pixel's green, to tell a still picture from a moving one
        self.fresh_frames.append(self.small is None or np.abs(small - self.small).mean() > 0.05)
        self.small = small
        w, h = self.size
        if f.shape[1] < w or f.shape[0] < h:   # the window shrank: padded back out to the size the video has
            pad = np.zeros((h, w, 4), np.uint8)
            pad[:min(h, f.shape[0]), :min(w, f.shape[1])] = f[:h, :w]
            f = pad
        return np.ascontiguousarray(f[:h, :w])

    def write(self):
        t0 = time.perf_counter()
        while not self.stopping:
            due = t0 + self.frames / FPS
            now = time.perf_counter()
            if now < due:
                time.sleep(min(due - now, 0.004))
                continue
            self.ff.stdin.write(self.frame().data)
            self.frames += 1

    def stop(self):
        self.stopping = True
        self.writer.join()
        self.ff.stdin.close()
        self.ff.wait()
        try:
            self.control.stop()
        except Exception:
            pass
        return self.frames / FPS


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    if not args:
        sys.exit(__doc__)
    out = os.path.abspath(args[0])
    keep_open, keep_master = '--keep-open' in sys.argv, '--keep-master' in sys.argv
    if os.path.exists(os.path.join(PROJECT, 'Temp', 'UnityLockfile')):
        try:
            os.remove(os.path.join(PROJECT, 'Temp', 'UnityLockfile'))
        except OSError:
            sys.exit('the project is open in an editor already: close it first')
    work = tempfile.mkdtemp(prefix='bianhe_editor_video_')
    master = os.path.join(work, 'master.mp4')
    print('work', work, flush=True)
    mode = '-showshop' if '--showshop' in sys.argv else '-firstday'
    editor = subprocess.Popen([UNITY, '-projectPath', PROJECT, '-executeMethod', 'BianHe.EditorTools.EditorVideo.Boot',
                               '-videodir', work, mode, '-plaintoon', '-logFile', os.path.join(work, 'editor.log')])
    wait_for(os.path.join(work, 'ready.txt'), 900, editor)
    hwnd, title = None, None
    for _ in range(100):
        hwnd, title = main_window(editor.pid)
        if hwnd:
            break
        time.sleep(0.2)
    if not hwnd:
        sys.exit('no editor window')
    print('window', title, flush=True)
    place(hwnd)
    time.sleep(1.5)
    command(work, 'arrange')                    # the Scene view framed again at the window's new size
    time.sleep(6.0)                             # (and the editor's own start-up tasks done)

    rec = Recorder(hwnd, master)
    time.sleep(3.5)                             # the editor with the shop in the Scene view
    play_frame = rec.frames
    command(work, 'play')
    wait_for(os.path.join(work, 'playing.txt'), 60, editor)
    print('playing', flush=True)
    wait_for(os.path.join(work, 'done.txt'), 900, editor)   # the game's: the day is over, Play mode ending
    t0 = time.time()
    while not os.path.exists(os.path.join(work, 'stopped.txt')) and time.time() - t0 < 6:
        time.sleep(0.1)
    print('stopped' if os.path.exists(os.path.join(work, 'stopped.txt')) else 'no stopped.txt', flush=True)
    time.sleep(2.5)                             # back in Edit mode a moment
    seconds = rec.stop()
    print('recorded', round(seconds, 1), 's', flush=True)

    if not keep_open:
        command(work, 'quit')
        try:
            editor.wait(timeout=90)
        except subprocess.TimeoutExpired:
            editor.kill()
    # the longest still stretch within the first seconds after Play: cut down to STILL_KEPT seconds, from its middle
    fresh = rec.fresh_frames
    best, run_start = (0, 0), None
    for n in range(play_frame, min(len(fresh), play_frame + 20 * FPS)):
        if not fresh[n]:
            run_start = n if run_start is None else run_start
            if n - run_start + 1 > best[1] - best[0]:
                best = (run_start, n + 1)
        else:
            run_start = None
    vf = f'scale={OUT_W}:{OUT_H}:flags=lanczos'
    cut = (best[1] - best[0]) - int(STILL_KEPT * FPS)
    if cut > FPS // 2:
        a = best[0] + int(STILL_KEPT * FPS) // 2
        b = a + cut - 1
        vf = f"select='not(between(n,{a},{b}))',setpts=N/FRAME_RATE/TB," + vf
        print(f'still after Play: {(best[1] - best[0]) / FPS:.1f} s, cut to {STILL_KEPT} s', flush=True)
    subprocess.run([FFMPEG, '-y', '-loglevel', 'error', '-i', master, '-vf', vf,
                    '-c:v', 'libx264', '-preset', 'slow', '-crf', '18', '-pix_fmt', 'yuv420p', '-movflags', '+faststart',
                    out], check=True)
    print('->', out, flush=True)
    if keep_master:
        shutil.copy(master, os.path.splitext(out)[0] + '_2560x1440.mp4')
    if not keep_open:
        shutil.rmtree(work, ignore_errors=True)


if __name__ == '__main__':
    main()
