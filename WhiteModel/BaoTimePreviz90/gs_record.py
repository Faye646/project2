"""Record the splat player's switch demo, frame by frame, in headless Edge (it waits for each frame's own sort).

  python gs_record.py part n        (part of n)   → gsrec/f####.jpg
  python gs_record.py join          → 展示视频/包子时间_高斯版_切换演示.mp4
"""
import base64
import json
import os
import subprocess
import sys
import tempfile
import time
import urllib.parse
import urllib.request

import websocket

HERE = os.path.dirname(os.path.abspath(__file__))
EDGE = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
PLAYER = r'E:\project2\展示视频\包子时间_可选视角_高斯版\打开我_高斯视角.html'
OUTV = r'E:\project2\展示视频\包子时间_高斯版_切换演示.mp4'
FFMPEG = (r'C:\Users\asus\AppData\Roaming\Python\Python313\site-packages\imageio_ffmpeg\binaries'
          r'\ffmpeg-win-x86_64-v7.1.exe')
FPS, NF = 24, 2160
REC = os.path.join(HERE, 'gsrec')
# when to look through whose eyes; 'orbit' = somebody dragging the free view round the bun
PLAN = [(0, 'film'), (4.3, 'bun'), (9.6, 'film'), (12.1, 'bun'), (16.6, 'chef'), (20.0, 'film'), (22.4, 'chef'), (27.5, 'film'), (31.0, 'chef'),
        (36.6, 'bun'), (41.6, 'film'), (44.6, 'bun'), (50.2, 'free'), (54.1, 'chef'), (56.9, 'orbit', .55, 2.35, .30, 1.55), (59.9, 'film'),
        (63.0, 'bun'), (65.4, 'film'), (69.2, 'bun'), (73.1, 'chef'), (75.8, 'orbit', 3.5, 4.9, .42, 2.5), (79.2, 'bun'), (85.2, 'film')]


def plan_at(t):
    cur = PLAN[0]
    for p in PLAN:
        if t >= p[0]:
            cur = p
    nxt = next((p[0] for p in PLAN if p[0] > cur[0]), 90.0)
    if cur[1] != 'orbit':
        return cur[1], None
    u = (t - cur[0]) / (nxt - cur[0])
    u = u * u * (3 - 2 * u)
    return 'free', dict(yaw=cur[2] + (cur[3] - cur[2]) * u, pitch=cur[4], dist=cur[5])


def record(part, n):
    os.makedirs(REC, exist_ok=True)
    frames = [f for f in range(NF) if f * n // NF == part and not os.path.exists(os.path.join(REC, 'f%04d.jpg' % f))]
    port = 9390 + part
    page = 'file:///' + urllib.parse.quote(PLAYER.replace('\\', '/'), safe=':/') + '#t=0'
    p = subprocess.Popen([EDGE, '--headless=new', '--mute-audio', '--enable-gpu', '--use-angle=d3d11', '--ignore-gpu-blocklist',
                          '--remote-debugging-port=%d' % port, '--remote-allow-origins=*', '--window-size=2000,1420',
                          '--user-data-dir=' + os.path.join(tempfile.gettempdir(), 'bt_gsrec%d' % part), page])
    try:
        for _ in range(60):
            try:
                tab = [x for x in json.load(urllib.request.urlopen('http://127.0.0.1:%d/json' % port)) if x['type'] == 'page'][0]
                break
            except Exception:
                time.sleep(.3)
        w = websocket.create_connection(tab['webSocketDebuggerUrl'], timeout=300)
        k = [0]

        def cmd(m, **a):
            k[0] += 1
            w.send(json.dumps(dict(id=k[0], method=m, params=a)))
            while True:
                r = json.loads(w.recv())
                if r.get('id') == k[0]:
                    if 'error' in r:
                        raise RuntimeError(r['error'])
                    return r.get('result')

        js = lambda e: cmd('Runtime.evaluate', expression=e, returnByValue=True, awaitPromise=True).get('result', {}).get('value')
        t0 = time.time()
        while not js('!!window.GSP') and time.time() - t0 < 120:
            time.sleep(.5)
        js("document.getElementById('go').hidden=true")
        r = js("(()=>{const a=document.getElementById('stage').getBoundingClientRect(),b=document.getElementById('bar').getBoundingClientRect();"
               "return [a.left,a.top,a.width,b.bottom-a.top+10]})()")
        clip = dict(x=r[0], y=r[1], width=r[2], height=r[3] + (r[3] % 2), scale=1)
        # start a little before, so the free camera's smoothing and any transition are settled
        if frames:
            for f in range(max(0, frames[0] - 30), frames[0]):
                v, o = plan_at(f / FPS)
                js('GSP.recFrame(%f,"%s",%s)' % (f / FPS, v, json.dumps(o)))
        for i, f in enumerate(frames):
            v, o = plan_at(f / FPS)
            js('GSP.recFrame(%f,"%s",%s)' % (f / FPS, v, json.dumps(o)))
            data = cmd('Page.captureScreenshot', format='jpeg', quality=93, clip=clip)['data']
            open(os.path.join(REC, 'f%04d.jpg' % f), 'wb').write(base64.b64decode(data))
            if i % 120 == 0:
                print('part', part, 'frame', f, round(time.time() - t0), 's', flush=True)
    finally:
        p.terminate()
    print('part', part, 'done', len(frames), flush=True)


def join():
    subprocess.run([FFMPEG, '-v', 'error', '-y', '-framerate', str(FPS), '-i', os.path.join(REC, 'f%04d.jpg'),
                    '-i', os.path.join(HERE, 'mix.wav'), '-c:v', 'libx264', '-preset', 'slow', '-crf', '19', '-pix_fmt', 'yuv420p',
                    '-vf', 'scale=1920:-2:flags=lanczos', '-c:a', 'aac', '-b:a', '192k', '-shortest', '-movflags', '+faststart', OUTV], check=True)
    print('wrote', OUTV, round(os.path.getsize(OUTV) / 1e6, 1), 'MB')


if __name__ == '__main__':
    if sys.argv[1] == 'join':
        join()
    else:
        record(int(sys.argv[1]), int(sys.argv[2]))
