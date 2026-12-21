"""Pack gs/scene.npz (from b9_gs_export.py) into the web player's data, and draw its sprites and texts.

  python b9_gs_pack.py [out_dir]

Data goes into <out>/data/*.js as base64 (so the page also works when opened straight from disk, where a page may not
fetch files); pictures into <out>/img; the sound into <out>/sound.m4a.
"""
import base64
import json
import os
import subprocess
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, '..', 'BaoTimePreviz')]
import b9_post as BP        # noqa: E402  (its fonts, sprites, prompts)
import bt_post as P         # noqa: E402
import b9_anim as A         # noqa: E402
import b9_timeline as TL    # noqa: E402
from PIL import Image       # noqa: E402

OUT = sys.argv[1] if len(sys.argv) > 1 else r'E:\project2\展示视频\包子时间_可选视角_高斯版'
CHUNK = 6 << 20


def srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= .0031308, 12.92 * c, 1.055 * c ** (1 / 2.4) - .055)


def u8(c):
    return np.round(srgb(c) * 255).astype(np.uint8)


class Buf:
    def __init__(self):
        self.parts, self.n, self.index = [], 0, {}

    def add(self, name, arr):
        b = np.ascontiguousarray(arr).tobytes()
        pad = (-self.n) % 4
        if pad:
            self.parts.append(b'\0' * pad)
            self.n += pad
        self.index[name] = [self.n, len(b), str(arr.dtype), list(arr.shape)]
        self.parts.append(b)
        self.n += len(b)

    def bytes(self):
        return b''.join(self.parts)


def pack():
    d = np.load(os.path.join(HERE, 'gs', 'scene.npz'))
    meta = json.load(open(os.path.join(HERE, 'gs', 'meta.json'), encoding='utf-8'))
    NF = meta['nf']
    pos, obj = d['pos'], d['obj'].astype(np.int64)
    nobj = int(obj.max()) + 1
    # each object's own box, positions as 16-bit steps in it
    lo = np.full((nobj, 3), np.inf)
    hi = np.full((nobj, 3), -np.inf)
    np.minimum.at(lo, obj, pos)
    np.maximum.at(hi, obj, pos)
    lo = np.where(np.isfinite(lo), lo, 0) - 1e-4
    hi = np.where(np.isfinite(hi), hi, 1) + 1e-4
    q = np.round((pos - lo[obj]) / (hi - lo)[obj] * 65535).clip(0, 65535).astype(np.uint16)
    order = np.argsort(obj, kind='stable')
    B = Buf()
    B.add('pos', q[order])
    B.add('obj', obj[order].astype(np.uint16))
    B.add('quat', np.round(d['quat'][order] * 127).astype(np.int8))
    B.add('sig', d['sig'][order].astype(np.float16))
    st = obj[order] == 0
    col = u8(d['col'][order])
    jit = np.random.default_rng(2).uniform(.95, 1.05, int((~st).sum()))
    col[~st] = np.stack([np.round(jit * 128)] * 3, 1).astype(np.uint8)        # people etc.: a brightness wobble
    B.add('col', col)
    B.add('mat', d['mat'][order].astype(np.uint8))
    B.add('nrm', np.round(d['nrm'][order] * 127).astype(np.int8))
    # matrices: only the frames where an object changes
    M = d['M']                                  # NF x ndyn x 3 x 4
    nd = M.shape[1]
    keys_f, keys_m, cnt = [], [], []
    for j in range(nd):
        m = M[:, j].reshape(NF, 12)
        ch = np.ones(NF, bool)
        ch[1:] = np.abs(m[1:] - m[:-1]).max(1) > 1e-6
        f = np.flatnonzero(ch)
        keys_f.append(f.astype(np.uint16))
        keys_m.append(m[f])
        cnt.append(len(f))
    B.add('mkeyn', np.array(cnt, np.uint32))
    B.add('mkeyf', np.concatenate(keys_f))
    B.add('mkeym', np.concatenate(keys_m).astype(np.float32))
    # materials: colours a frame (sRGB), lit and shade
    mc = d['mcol']                              # NF x nmat x 2 x 3
    anim = np.flatnonzero(np.abs(mc - mc[:1]).reshape(NF, len(mc[0]), -1).max(axis=(0, 2)) > 1e-4)
    B.add('mat0', u8(mc[0]).reshape(-1))
    B.add('matanim', anim.astype(np.uint16))
    B.add('matcol', u8(mc[:, anim]).reshape(-1))
    # flour, steam, soup
    bl = d['blobs'].copy()
    bl[:, 7:10] = srgb(bl[:, 7:10])
    B.add('boff', d['boff'].astype(np.uint32))
    B.add('blobs', bl.astype(np.float16))
    B.add('cams', d['cams'].astype(np.float32))
    B.add('anch', d['anch'].astype(np.float32))
    B.add('fz', d['fz'].astype(np.float32))
    sweat = np.array([A.chef_pose(f / TL.FPS)['sweat'] for f in range(NF)], np.float32)
    B.add('sweat', sweat)
    raw = B.bytes()
    os.makedirs(os.path.join(OUT, 'data'), exist_ok=True)
    b64 = base64.b64encode(raw).decode()
    files = []
    for k in range(0, len(b64), CHUNK):
        name = 'gs%02d.js' % (k // CHUNK)
        with open(os.path.join(OUT, 'data', name), 'w') as fh:
            fh.write('(window.GS_CHUNKS=window.GS_CHUNKS||[])[%d]="%s";\n' % (k // CHUNK, b64[k:k + CHUNK]))
        files.append(name)
    info = dict(index=B.index, files=files, bytes=len(raw), lo=lo.tolist(), hi=hi.tolist(), n=int(len(pos)),
                nstatic=int(st.sum()), nobj=nobj, ndyn=nd, nblobmax=int(np.diff(d['boff']).max()), **meta)
    with open(os.path.join(OUT, 'data', 'meta.js'), 'w', encoding='utf-8') as fh:
        fh.write('window.GS_META=' + json.dumps(info, ensure_ascii=False) + ';\n')
    print('gaussians', len(pos), 'static', int(st.sum()), 'objects', nd, 'matrix keys', sum(cnt), 'blob rows', len(bl),
          'animated mats', len(anim), 'bytes', len(raw), 'files', len(files))


def sprites():
    out = os.path.join(OUT, 'img')
    os.makedirs(out, exist_ok=True)
    W, H = P.W, P.H

    def save(im, name):
        im = im.convert('RGBA')
        bb = im.getbbox()
        if bb:
            im = im.crop(bb)
        im.save(os.path.join(out, name + '.png'))
        return list(im.size)

    sz = {}
    for g in ('…', '!', '?'):
        sz['g_' + {'…': 'dots', '!': 'bang', '?': 'q'}[g]] = save(P.glyph_sprite(g, P.F_UIB if g == '…' else P.F_EN), 'g_' + {'…': 'dots', '!': 'bang', '?': 'q'}[g])
    sz['heart'] = save(P.glyph_sprite('\u2665', P.F_SYM, fill=(214, 84, 72)), 'heart')
    sz['sweat'] = save(P.sweat_sprite(), 'sweat')
    sz['sparkle'] = save(P.sparkle_sprite(), 'sparkle')
    for k, (en, zh, t0, t1) in enumerate(P.PROMPTS):
        im, _ = P.prompt_image(en, zh, False)
        sz['prompt%d' % k] = save(im, 'prompt%d' % k)
    for name, args in (('opening', ('Opening Day', '（开张第一天）', 96, 200, 1, 72)), ('dots', ('…', '', W / 2, 300, 1, 120, 'ms')),
                       ('chef1', ('Time has stopped for him.', '（对他来说，时间停住了）', W / 2, 200, 1, 64, 'ms')),
                       ('chef2', ('Switch to the bun to see what really happened.', '（切到包子视角，看看发生了什么）', W / 2, 200, .8, 44, 'ms',
                                  (226, 196, 140)))):
        lay = Image.new('RGBA', (W, 400), (0, 0, 0, 0))
        BP.text(lay, *args)
        sz[name] = save(lay, name)
    m = P.title_mask()
    m = m.crop(m.getbbox())
    t = Image.new('RGBA', m.size, (*P.INK, 0))
    t.putalpha(m)
    sz['title'] = list(m.size)
    t.save(os.path.join(out, 'title.png'))
    prompts = [dict(i=k, t0=t0, t1=t1) for k, (en, zh, t0, t1) in enumerate(P.PROMPTS)]
    syms = [dict(g=s[0], t0=s[1], t1=s[2], an=s[3], sm=s[4], dx=s[5], dy=s[6], only=(s[7] if len(s) > 7 else None)) for s in BP.SYMS]
    side = dict(sizes=sz, prompts=prompts, syms=syms, hearts=BP.HEARTS, hits=list(A.HITS), hold=A.HOLD, burst=TL.BURST,
                impact=TL.IMPACT, title=TL.TITLE, clang=TL.CLANG, paper=list(BP.PAPER) if hasattr(BP, 'PAPER') else list(P.PAPER),
                ink=list(P.INK), W=W, H=H, lift=BP.LIFT)
    with open(os.path.join(OUT, 'data', 'side.js'), 'w', encoding='utf-8') as fh:
        fh.write('window.GS_SIDE=' + json.dumps(side, ensure_ascii=False) + ';\n')
    print('sprites', len(sz))


def sound():
    src = os.path.join(HERE, 'mix.wav')
    dst = os.path.join(OUT, 'sound.m4a')
    subprocess.run([P.FFMPEG, '-v', 'error', '-y', '-i', src, '-c:a', 'aac', '-b:a', '160k', dst], check=True)
    print('sound', os.path.getsize(dst))


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    pack()
    sprites()
    sound()
