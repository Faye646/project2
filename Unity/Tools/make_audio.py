"""The game's sound from the user's own files (2026-12-01): three music loops and the sound effects, cut, levelled
and looped into Unity/Assets/Resources/Audio, with listening copies for the user in 音效试听/ (each loop three times
round, the joins named in the file name; each effect on its own).

    python -P Unity/Tools/make_audio.py              everything
    python -P Unity/Tools/make_audio.py effects      the effects only
    python -P Unity/Tools/make_audio.py haggle       one loop (kitchen, haggle, theme)
    python -P Unity/Tools/make_audio.py find FILE    where a new piece of music could loop (its beat, the best joins)

The sources (in the project's root, as the user put them; the page turn is project1's, from the same user):
  砍价音乐.mp3, 厨房音乐.mp3            the argument's and the shop's music
  音乐视频.mp4                          the market street's: only its sound (music with a crowd in it, kept: the user,
                                        "人声那个吵闹可以放到里面")
  啪咚叮锣.mp3                          啪 (a point lands), 咚 (one's own taken back), 啵 (a bubble), 叮 (灵机一动), 锣 (成交)
  按钮+铜钱.mp3                         the button (made quieter) and the coins (made louder; for paying too)
  客人进店风铃声，不用用完，只用前几秒就好了.mp3   guests coming in: only its first seconds (the file's own name says so)
  做饭声音.mp3                          the knife, 下锅「滋啦」, the 锅铲
  E:/project1/art/audio/SFX_1105/Page_Turn.mp3   a page turning

How a loop is made: on the piece's steady beat grid (AI-made music keeps one tempo), two points a whole number of bars
apart where the music is alike (harmony, timbre, rhythm, beat by beat; `find` lists the best), lined up on their
onsets to the millisecond, and joined with a short crossfade on the beat, so the clip simply loops (Vorbis loops
without a gap). The kitchen piece repeats itself every 16 bars, so it joins all but seamlessly; the argument's goes
A-B-A', so it loops A-B back into A from just before its first note (out of silence), letting B's last moment ring
over it; the street's has no repeat, so it joins over four beats.
"""
import os
import subprocess
import sys
import tempfile

import imageio_ffmpeg
import numpy as np
import soundfile as sf

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
MUSIC = os.path.join(ROOT, 'Unity', 'Assets', 'Resources', 'Audio', 'Music')
SFX = os.path.join(ROOT, 'Unity', 'Assets', 'Resources', 'Audio', 'Sfx')
PREVIEW = os.path.join(ROOT, '音效试听')
FF = imageio_ffmpeg.get_ffmpeg_exe()

SOURCES = {   # name: (file, sample rate to decode at: None keeps its own)
    '砍价音乐': (os.path.join(ROOT, '砍价音乐.mp3'), None),
    '厨房音乐': (os.path.join(ROOT, '厨房音乐.mp3'), None),
    '买菜街': (os.path.join(ROOT, '音乐视频.mp4'), 48000),   # (44.1 kHz in the video; 48 kHz keeps the 5 ms analysis hop exact)
    '啪咚叮锣': (os.path.join(ROOT, '啪咚叮锣.mp3'), None),
    '按钮+铜钱': (os.path.join(ROOT, '按钮+铜钱.mp3'), None),
    '风铃': (os.path.join(ROOT, '客人进店风铃声，不用用完，只用前几秒就好了.mp3'), None),
    '做饭声音': (os.path.join(ROOT, '做饭声音.mp3'), None),
    '翻页': (os.path.join('E:' + os.sep, 'project1', 'art', 'audio', 'SFX_1105', 'Page_Turn.mp3'), None),
}

# name in the game, source, window (s), a fixed end (else where it dies away), fade in, fade out (s), peak (dBFS),
# the listening copy's name. The peaks set the effects against each other and the music, by ear-loudness (BS.1770,
# 2026-12-01, against the music each is heard over): the button about the music's own loudness (the user: quieter),
# the coins some 12 LU over it (the user: louder), the chime, the page and the kitchen's sounds a few LU over, the
# argument's hits 8-9 LU over, 叮 and 锣 some 10.
EFFECTS = [
    ('pa',       '啪咚叮锣', (0.15, 1.00), None, 0.002, 0.04, -1.0,  '啪_说中'),
    ('dong',     '啪咚叮锣', (1.00, 2.30), None, 0.002, 0.06, -1.5,  '咚_被顶回去'),
    ('pop',      '啪咚叮锣', (2.30, 3.50), None, 0.002, 0.03, -8.0,  '啵_气泡弹出'),
    ('ding',     '啪咚叮锣', (3.50, 5.45), None, 0.002, 0.40, -12.0, '叮_灵机一动'),
    ('gong',     '啪咚叮锣', (5.45, 7.56), None, 0.002, 0.40, -7.0,  '锣_成交'),
    ('button',   '按钮+铜钱', (0.10, 1.20), None, 0.002, 0.02, -12.0, '按钮_小声'),
    ('coins',    '按钮+铜钱', (1.30, 2.33), None, 0.002, 0.08, -2.0,  '铜钱_大声_付钱也用'),
    ('chime',    '风铃',     (0.25, 6.46), 2.65, 0.004, 0.60, -9.0,  '风铃_客人进店_只用前几秒'),
    ('page',     '翻页',     (0.10, 1.40), None, 0.010, 0.05, -6.0,  '翻页_project1给的'),
    ('chop',     '做饭声音', (0.90, 1.25), None, 0.002, 0.03, -2.0,  '切菜_一刀'),
    ('sizzle',   '做饭声音', (2.24, 7.30), 5.80, 0.010, 1.20, -10.0, '下锅_滋啦'),
    ('clink',    '做饭声音', (7.35, 8.06), None, 0.002, 0.05, -6.0,  '锅铲_出锅'),
]

# name in the game, source, a and b on the beat grid (s, from `find`), crossfade (s), how it joins, the listening
# copy's name[, the loop's start instead of a (b moves with it)]
LOOPS = [
    ('kitchen', '厨房音乐', 5.850, 43.496, 0.588, 'pre',  '厨房音乐'),
    ('haggle',  '砍价音乐', 0.211, 28.463, 0.120, 'tail', '砍价音乐', 0.130),   # (in from 0.13 s: its first note, out of silence)
    ('theme',   '买菜街',   0.432, 25.655, 2.802, 'post', '买菜街_音乐视频的声音'),
]

HOP = 0.005   # s: the analysis step


def db(x):
    return 20 * np.log10(max(1e-12, float(x)))


_decoded = {}


def load(name):
    """A source decoded (float, every channel), and its sample rate."""
    if name not in _decoded:
        path, rate = SOURCES[name]
        out = os.path.join(tempfile.gettempdir(), f'bianhe_audio_{abs(hash(path)) % 10 ** 8}.wav')
        cmd = [FF, '-v', 'error', '-y', '-i', path, '-vn'] + (['-ar', str(rate)] if rate else []) + ['-c:a', 'pcm_f32le', out]
        subprocess.run(cmd, check=True)
        a, sr = sf.read(out, dtype='float64', always_2d=True)
        os.remove(out)
        _decoded[name] = (a, sr)
    return _decoded[name]


# ------------------------------------------------------------------ analysis: spectra, onsets, the beat

def mags(mono, sr, n=2048):
    hop = int(round(sr * HOP))
    w = np.hanning(n)
    pad = np.concatenate([np.zeros(n // 2), mono, np.zeros(n)])
    frames = np.lib.stride_tricks.sliding_window_view(pad, n)[::hop][: len(mono) // hop]
    return np.abs(np.fft.rfft(frames * w, axis=1)).T, np.fft.rfftfreq(n, 1 / sr)


def onset(M, freqs, lo=0, hi=None):
    """Log spectral flux, less its local (0.4 s) mean: how much new sound starts in each 5 ms."""
    band = (freqs >= lo) & (freqs < (hi or freqs[-1] + 1))
    L = np.log1p(1000 * M[band])
    d = np.maximum(0, np.diff(L, axis=1, prepend=L[:, :1])).sum(axis=0)
    d = d - np.convolve(d, np.ones(80) / 80, 'same')
    return np.maximum(0, d)


def onset_curve(mono, sr):
    M, f = mags(mono, sr)
    return onset(M, f)


def beat_period(o, bpm_lo=60, bpm_hi=180):
    """The beat's length (in steps) from the onsets' autocorrelation, leaning a little toward 110 bpm."""
    o = o - o.mean()
    ac = np.correlate(o, o, 'full')[len(o) - 1:]
    lo, hi = int(60 / bpm_hi / HOP), int(60 / bpm_lo / HOP)
    lags = np.arange(lo, hi)
    k = lo + int(np.argmax(ac[lo:hi] * np.exp(-0.5 * np.log2(lags * HOP / (60 / 110)) ** 2)))
    y0, y1, y2 = ac[k - 1], ac[k], ac[k + 1]
    return k + (0.5 * (y0 - y2) / (y0 - 2 * y1 + y2) if (y0 - 2 * y1 + y2) != 0 else 0)


def beat_grid(o, period0, span=0.02, steps=801):
    """The steady grid (period and phase, in steps) whose points land on the most onset."""
    best = (-1, None, None)
    t = np.arange(len(o))
    for P in np.linspace(period0 * (1 - span), period0 * (1 + span), steps):
        bins = np.floor(np.mod(t, P) / P * 64).astype(int) % 64
        fold = np.bincount(bins, weights=o, minlength=64) / np.bincount(bins, minlength=64).clip(1)
        k = int(np.argmax(np.convolve(np.r_[fold[-2:], fold, fold[:2]], np.ones(5) / 5, 'valid')))
        phase = (k + 0.5) / 64 * P
        s = np.interp(np.arange(phase, len(o) - 1, P), t, o).mean()
        if s > best[0]:
            best = (s, P, phase)
    return best[1], best[2]


def find(path, bar=4, min_frac=0.6, end_margin=1.0, top=8):
    """Where a piece could loop: every pair of grid beats a whole number of bars apart, scored by how alike the music
    is over the four beats before (counted half again) and after each."""
    out = os.path.join(tempfile.gettempdir(), 'bianhe_find.wav')
    subprocess.run([FF, '-v', 'error', '-y', '-i', path, '-vn', '-ar', '48000', '-c:a', 'pcm_f32le', out], check=True)
    a, sr = sf.read(out, dtype='float64', always_2d=True)
    os.remove(out)
    mono = a.mean(axis=1)
    M, f = mags(mono, sr)
    o = onset(M, f)
    o = o / (o.std() + 1e-9)
    P, ph = beat_grid(o, beat_period(o))
    dur = len(mono) / sr
    grid = np.arange(ph * HOP, dur, P * HOP)
    valid = (f > 60) & (f < 4000)
    pc = (np.round(12 * np.log2(f[valid] / 440.0)) % 12).astype(int)
    C = np.stack([M[valid][pc == k].sum(axis=0) for k in range(12)])
    edges = np.geomspace(60, f[-1], 21)
    E = np.log1p(np.stack([M[(f >= lo) & (f < hi)].sum(axis=0) for lo, hi in zip(edges[:-1], edges[1:])]))
    feats = []
    for g0, g1 in zip(grid[:-1], grid[1:]):
        i0, i1 = int(g0 / HOP), int(g1 / HOP)
        c = C[:, i0:i1].sum(axis=1)
        feats.append((c / (np.linalg.norm(c) + 1e-9), E[:, i0:i1].mean(axis=1),
                      np.array([s.max() if len(s) else 0 for s in np.array_split(o[i0:i1], 4)])))
    nb = len(feats)

    def dist(x, y):
        return 1 - float(x[0] @ y[0]) + float(np.abs(x[1] - y[1]).mean()) / 2 + float(np.abs(x[2] - y[2]).mean()) / 4
    D = np.array([[dist(feats[i], feats[j]) for j in range(nb)] for i in range(nb)])
    last = int(np.searchsorted(grid, dur - end_margin))
    cands = []
    for a0 in range(nb):
        for b0 in range(a0 + bar, min(nb, last) + 1):
            L = b0 - a0
            if L % bar or L * P * HOP < min_frac * dur:
                continue
            ds = [D[a0 + i, b0 + i] * (1.5 if i < 0 else 1.0) for i in range(-4, 4)
                  if 0 <= a0 + i < nb and 0 <= b0 + i < min(nb, last)]
            if len(ds) >= 4:
                cands.append((float(np.mean(ds)), a0, b0, L))
    cands.sort()
    typical = np.mean([D[i, i + bar] for i in range(nb - bar)])
    print(f'{os.path.basename(path)}: {dur:.2f} s, {60 / (P * HOP):.2f} bpm (beat {P * HOP:.4f} s, first at {ph * HOP:.3f} s); '
          f'beats a bar apart differ by {typical:.3f} on average (lower is more alike)')
    for d, a0, b0, L in cands[:top]:
        print(f'   {d:.3f}: a = {grid[a0]:6.3f} s (beat {a0}), b = {grid[b0] if b0 < nb else dur:6.3f} s (beat {b0}), '
              f'{L} beats = {L * P * HOP:.2f} s')


# ------------------------------------------------------------------ the effects

def env_ms(x, sr):
    win = max(1, sr // 1000)
    n = len(x) // win
    return np.sqrt((x[:n * win].reshape(n, win) ** 2).mean(axis=1))


def trim(a, sr, w0, w1, start_db=-35, end_db=-50):
    """The sound in the window [w0, w1] s: from just before its onset to where it has died away."""
    x = a[int(w0 * sr):int(w1 * sr)]
    e = env_ms(x.mean(axis=1), sr)
    pk = e.max()
    loud = np.where(e > pk * 10 ** (start_db / 20))[0]
    alive = np.where(e > pk * 10 ** (end_db / 20))[0]
    return w0 + max(0.0, loud[0] / 1000 - 0.005), w0 + min(len(x) / sr, alive[-1] / 1000 + 0.010)


def fades(x, sr, fin, fout):
    x = x.copy()
    n_in, n_out = max(1, int(fin * sr)), max(1, int(fout * sr))
    x[:n_in] *= (np.sin(np.linspace(0, np.pi / 2, n_in)) ** 2)[:, None]
    x[-n_out:] *= (np.cos(np.linspace(0, np.pi / 2, n_out)) ** 2)[:, None]
    return x


def make_effects():
    for key, src, (w0, w1), end, fin, fout, peak, label in EFFECTS:
        a, sr = load(src)
        t0, t1 = trim(a, sr, w0, w1)
        if end is not None:
            t1 = end
        x = fades(a[int(t0 * sr):int(t1 * sr)].mean(axis=1, keepdims=True), sr, fin, fout)   # (mono: the sources nearly are)
        g = 10 ** (peak / 20) / np.abs(x).max()
        x *= g
        sf.write(os.path.join(SFX, key + '.wav'), x, sr, subtype='PCM_16')
        pad = np.zeros((int(0.25 * sr), 1))   # (a little silence either side, so a player's start-up keeps the attack)
        sf.write(os.path.join(PREVIEW, '音效_' + label + '.wav'), np.vstack([pad, x, pad]), sr, subtype='PCM_16')
        print(f'  {key:9s} {src} {t0:6.3f}-{t1:6.3f} s ({t1 - t0:4.2f} s), {db(g):+5.1f} dB -> peak {peak} dBFS')


# ------------------------------------------------------------------ the loops

def lowpass(x, sr, fc=300.0):
    X = np.fft.rfft(x)
    X[np.fft.rfftfreq(len(x), 1 / sr) > fc] = 0
    return np.fft.irfft(X, len(x))


def align(mono, sr, a, b, X, side, margin=0.5, search=0.07, window=None):
    """b moved (by up to ±search s) so the music round the join lines up with the music round a: by the onsets over
    the crossfade and half a second either side (5 ms steps), then to the sample by the low end (±3 ms)."""
    o = onset_curve(mono, sr)
    lo, hi = window or ((-X - margin, margin) if side == 'pre' else (-margin, X + margin))
    lo = max(lo, -a + 0.01)
    ia0, n, ib0 = int((a + lo) / HOP), int((hi - lo) / HOP), int((b + lo) / HOP)
    seg_a = o[ia0:ia0 + n]
    best, lag = -1e9, 0
    for k in range(-int(search / HOP), int(search / HOP) + 1):
        seg_b = o[ib0 + k:ib0 + k + n]
        if len(seg_b) == n:
            c = float(np.dot(seg_a - seg_a.mean(), seg_b - seg_b.mean()))
            if c > best:
                best, lag = c, k
    b1 = b + lag * HOP
    w = int(min(X, 0.6) * sr)
    mid = -X / 2 if side == 'pre' else X / 2
    xa = lowpass(mono[int((a + mid) * sr) - w // 2:int((a + mid) * sr) + w // 2], sr)
    best2, lag2 = -1e9, 0
    for k in range(-int(0.003 * sr), int(0.003 * sr) + 1):
        i0 = int((b1 + mid) * sr) - w // 2 + k
        xb = lowpass(mono[i0:i0 + len(xa)], sr)
        if len(xb) == len(xa):
            c = float(np.dot(xa, xb))
            if c > best2:
                best2, lag2 = c, k
    return b1 + lag2 / sr


def onset_peaks(o, t0, lo, hi, thr):
    i0, i1 = int((t0 + lo) / HOP), int((t0 + hi) / HOP)
    seg = o[i0:i1]
    return np.array([(i0 + k) * HOP - t0 for k in range(1, len(seg) - 1)
                     if seg[k] > thr and seg[k] >= seg[k - 1] and seg[k] > seg[k + 1]])


def refine_by_peaks(mono, sr, a, b, lo, hi, rounds=3):
    """b nudged so the onset peaks round it fall where the ones round a do (the median gap of the nearest pairs)."""
    o = onset_curve(mono, sr)
    thr = np.percentile(o, 90)
    for _ in range(rounds):
        pa, pb = onset_peaks(o, a, lo, hi, thr), onset_peaks(o, b, lo, hi, thr)
        d = [pa[np.argmin(np.abs(pa - x))] - x for x in pb if len(pa) and np.abs(pa - x).min() < 0.06]
        if len(d) < 4 or abs(np.median(d)) < 0.002:
            break
        b -= float(np.median(d))
    return b


def law(t, r):
    """Fade-in and fade-out gains over t (0 … 1): equal gain for two alike (r near 1), equal power for two unlike."""
    k = float(np.clip(r, 0, 1))
    return (k * (0.5 - 0.5 * np.cos(np.pi * t)) + (1 - k) * np.sin(0.5 * np.pi * t),
            k * (0.5 + 0.5 * np.cos(np.pi * t)) + (1 - k) * np.cos(0.5 * np.pi * t))


def make_loop(audio, sr, a, b, X, side):
    """The loop [a, b), joined over X s: 'pre' blends what leads into a into its last X s; 'post' blends what follows
    b into its first X s; 'tail' starts at full strength (just before a note out of silence) with what follows b
    ringing on over it and fading."""
    ia, ib, nx = int(round(a * sr)), int(round(b * sr)), int(round(X * sr))
    loop = audio[ia:ib].copy()
    t = np.linspace(0, 1, nx)[:, None]
    if side == 'tail':
        loop[:nx] += audio[ib:ib + nx] * (0.5 + 0.5 * np.cos(np.pi * t))
    elif side == 'post':
        new, old = audio[ia:ia + nx], audio[ib:ib + nx]
        gi, go = law(t, np.corrcoef(new.mean(axis=1), old.mean(axis=1))[0, 1])
        loop[:nx] = new * gi + old * go
    else:
        old, new = audio[ib - nx:ib], audio[ia - nx:ia]
        gi, go = law(t, np.corrcoef(new.mean(axis=1), old.mean(axis=1))[0, 1])
        loop[-nx:] = new * gi + old * go
    return loop


def level(x, target_rms_db=-21.0, ceiling_db=-1.0):
    g = 10 ** (target_rms_db / 20) / np.sqrt((x ** 2).mean())
    pk = np.abs(x).max() * g
    if pk > 10 ** (ceiling_db / 20):
        g *= 10 ** (ceiling_db / 20) / pk
    return x * g


def make_loops(only=None):
    for key, src, a, b, X, side, label, *start in LOOPS:
        if only and key not in only:
            continue
        audio, sr = load(src)
        mono = audio.mean(axis=1)
        if start:
            b -= a - start[0]
            a = start[0]
        b = align(mono, sr, a, b, max(X, 0.4), 'post' if side == 'tail' else side, window=(0.1, 2.5) if side == 'tail' else None)
        b = refine_by_peaks(mono, sr, a, b, *((-X - 1.0, 0.0) if side == 'pre' else (0.1, 3.0)))
        loop = level(make_loop(audio, sr, a, b, X, side))
        L = len(loop) / sr
        wav = os.path.join(tempfile.gettempdir(), f'bianhe_loop_{key}.wav')
        sf.write(wav, loop.astype(np.float32), sr, subtype='FLOAT')
        # (Vorbis by ffmpeg: libsndfile's own Vorbis writer dies on a block this long)
        subprocess.run([FF, '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '7', os.path.join(MUSIC, key + '.ogg')], check=True)
        sf.write(wav, np.vstack([loop, loop, loop]).astype(np.float32), sr, subtype='PCM_16')
        name = f'音乐_{label}_循环三遍_接缝在{int(L // 60)}分{L % 60:04.1f}秒和{int(2 * L // 60)}分{2 * L % 60:04.1f}秒.mp3'
        for old in os.listdir(PREVIEW):
            if old.startswith(f'音乐_{label}_'):
                os.remove(os.path.join(PREVIEW, old))
        subprocess.run([FF, '-v', 'error', '-y', '-i', wav, '-c:a', 'libmp3lame', '-b:a', '192k', os.path.join(PREVIEW, name)], check=True)
        os.remove(wav)
        print(f'  {key}: {src} [{a:.3f}, {b:.4f}) s, {L:.3f} s ({len(loop)} samples at {sr} Hz), joined {side} over {X:.3f} s; '
              f'rms {db(np.sqrt((loop ** 2).mean())):.1f} dBFS, peak {db(np.abs(loop).max()):.1f} dBFS')


if __name__ == '__main__':
    args = sys.argv[1:]
    if args[:1] == ['find']:
        for p in args[1:]:
            find(p)
        sys.exit()
    for d in (MUSIC, SFX, PREVIEW):
        os.makedirs(d, exist_ok=True)
    loops = [w for w in args if w in ('kitchen', 'haggle', 'theme')]
    if not args or 'effects' in args:
        print('effects:')
        make_effects()
    if not args or 'loops' in args or loops:
        print('loops:')
        make_loops(loops or None)
