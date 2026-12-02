"""
Camera alignment for the museum tour, a prototype (汴河两岸, 2026-11-28).

At the museum the visitor points the phone at the replica of 《清明上河图》. The game has to find which of the tour's
spots is in view and where that spot's frame lies in the camera image: a homography from the painting's pixels to the
photo's, so that the frame, its number and its card can be drawn over the real scroll.

This script tries that offline on synthetic "photos". Each one is a spot cut from the painting (the same public-domain
scan the game's map uses, Resources/Map), seen at a random angle, distance and turn, under warm museum light with a
vignette and sometimes a glare on the glass, blurred, noisy and saved as JPEG. With --copy the painting is first made
into a "hand copy" (its lines bent a little and thickened or thinned), the case of a replica traced by hand rather than
printed from a photograph.

For each photo: features (SIFT or ORB) are matched against every spot's reference features (Lowe's ratio test), a
homography is fitted with RANSAC, and the spot with the most inliers is taken if it has enough of them. The frame's
corners mapped by that homography are compared with where the true warp puts them.

    python museum_align.py [--out DIR] [--trials 40] [--detector sift|orb|both] [--copy] [--seed 7] [--spots FILE]

Writes DIR/align_report[_copy].json (recognition rate, corner error, time per frame) and DIR/align_sheet[_copy].jpg (the
first photo of each spot, the found frame in green and the true one in red).
"""
import argparse
import json
import os
import time

import cv2
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
MAP = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "Map"))

REF_SCALE = 0.5          # reference features from the scan at half its size (the scan is 1800 px tall)
PHOTO = (1280, 720)      # the camera frame the game would work on
MIN_INLIERS = 25         # fewer: "no spot in view"


def load_painting():
    m = json.load(open(os.path.join(MAP, "map.json"), encoding="utf-8"))
    h = m["height"]
    parts = []
    for k, w in enumerate(m["widths"]):
        t = cv2.imread(os.path.join(MAP, f"qm_{k:02d}.jpg"), cv2.IMREAD_COLOR)
        parts.append(t[:h, :w])
    return np.hstack(parts)


def load_spots(path=None):
    j = json.load(open(path or os.path.join(MAP, "museum.json"), encoding="utf-8"))
    return [(s["id"], s["name"]["en"], [int(v) for v in s["box"]]) for s in j["spots"]]


def hand_copy(img, rng):
    """The painting as a careful hand copy: every line slightly displaced (a smooth random field of a few pixels),
    the strokes a little thicker or thinner, the silk's colour a little different."""
    h, w = img.shape[:2]
    out = np.empty_like(img)
    step = 4096
    for x0 in range(0, w, step):
        x1 = min(w, x0 + step + 64)
        part = img[:, x0:x1]
        ph, pw = part.shape[:2]
        # displacement: random values on a coarse grid (every ~60 px), smoothly interpolated, up to ~3 px
        gx = cv2.resize(rng.normal(0, 1.6, (ph // 60 + 2, pw // 60 + 2)).astype(np.float32), (pw, ph), interpolation=cv2.INTER_CUBIC)
        gy = cv2.resize(rng.normal(0, 1.6, (ph // 60 + 2, pw // 60 + 2)).astype(np.float32), (pw, ph), interpolation=cv2.INTER_CUBIC)
        xx, yy = np.meshgrid(np.arange(pw, dtype=np.float32), np.arange(ph, dtype=np.float32))
        moved = cv2.remap(part, xx + gx, yy + gy, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)
        k = np.ones((2, 2), np.uint8)
        moved = cv2.erode(moved, k) if rng.random() < 0.5 else cv2.dilate(moved, k)
        out[:, x0:x1] = moved[:, : x1 - x0]
    tint = np.array([rng.uniform(0.9, 1.05), rng.uniform(0.92, 1.04), rng.uniform(0.95, 1.08)], np.float32)
    return np.clip(out.astype(np.float32) * tint, 0, 255).astype(np.uint8)


def detector(kind):
    if kind == "sift":
        return cv2.SIFT_create(nfeatures=5000), cv2.NORM_L2
    return cv2.ORB_create(nfeatures=8000, scaleFactor=1.2, nlevels=10, fastThreshold=8), cv2.NORM_HAMMING


def references(img, spots, det):
    """Each spot's features in the painting's pixels: its box and a margin round it, at REF_SCALE."""
    refs = {}
    h, w = img.shape[:2]
    for sid, _, (x0, y0, x1, y1) in spots:
        mx = int(0.08 * (x1 - x0))
        a0, a1 = max(0, x0 - mx), min(w, x1 + mx)
        crop = cv2.cvtColor(img[y0:y1, a0:a1], cv2.COLOR_BGR2GRAY)
        small = cv2.resize(crop, None, fx=REF_SCALE, fy=REF_SCALE, interpolation=cv2.INTER_AREA)
        kp, des = det.detectAndCompute(small, None)
        pts = np.float32([k.pt for k in kp]) / REF_SCALE + np.float32([a0, y0])
        refs[sid] = (pts, des)
    return refs


def synthetic_photo(img, box, rng):
    """A phone photo of the spot: where the camera looks, its tilt and turn, the room's light, the camera's faults.
    Returns the photo and the true homography (painting pixels -> photo pixels)."""
    W, H = PHOTO
    x0, y0, x1, y1 = box
    bw, bh = x1 - x0, y1 - y0
    # the part of the painting in view: the box with a margin, at the photo's aspect, a little off centre
    margin = rng.uniform(1.05, 1.35)
    vw = max(bw * margin, bh * margin * W / H)
    vh = vw * H / W
    cx = (x0 + x1) / 2 + rng.uniform(-0.08, 0.08) * bw
    cy = (y0 + y1) / 2 + rng.uniform(-0.08, 0.08) * bh
    src = np.float32([[cx - vw / 2, cy - vh / 2], [cx + vw / 2, cy - vh / 2], [cx + vw / 2, cy + vh / 2], [cx - vw / 2, cy + vh / 2]])
    # the camera not square to the scroll: each corner of the frame moved, and the whole turned a little
    dst = np.float32([[0, 0], [W, 0], [W, H], [0, H]]) + rng.uniform(-0.1, 0.1, (4, 2)).astype(np.float32) * np.float32([W, H])
    ang = np.deg2rad(rng.uniform(-8, 8))
    rot = np.float32([[np.cos(ang), -np.sin(ang)], [np.sin(ang), np.cos(ang)]])
    dst = (dst - [W / 2, H / 2]) @ rot.T + [W / 2, H / 2]
    Htrue = cv2.getPerspectiveTransform(src, dst.astype(np.float32))
    # warp only the part of the painting that can show (plus a margin), the rest is the wall
    a0, b0 = int(max(0, src[:, 0].min() - vw * 0.3)), int(max(0, src[:, 1].min() - vh * 0.3))
    a1, b1 = int(min(img.shape[1], src[:, 0].max() + vw * 0.3)), int(min(img.shape[0], src[:, 1].max() + vh * 0.3))
    part = img[b0:b1, a0:a1]
    shift = np.float64([[1, 0, a0], [0, 1, b0], [0, 0, 1]])
    out = cv2.warpPerspective(part, Htrue @ shift, (W, H), flags=cv2.INTER_AREA, borderMode=cv2.BORDER_CONSTANT, borderValue=(48, 52, 56))
    f = out.astype(np.float32)
    # warm light, exposure, vignette, sometimes a glare on the glass
    f *= np.float32([rng.uniform(0.78, 0.92), rng.uniform(0.9, 1.0), rng.uniform(1.0, 1.1)])
    f = f * rng.uniform(0.7, 1.1) + rng.uniform(-20, 15)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    r2 = ((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2
    f *= (1 - 0.3 * r2 / 2)[..., None]
    if rng.random() < 0.5:
        gx, gy, gs = rng.uniform(0, W), rng.uniform(0, H), rng.uniform(60, 200)
        f += (90 * np.exp(-((xx - gx) ** 2 + (yy - gy) ** 2) / (2 * gs * gs)))[..., None]
    f = np.clip(f, 0, 255).astype(np.uint8)
    f = cv2.GaussianBlur(f, (0, 0), rng.uniform(0.5, 1.6))
    f = np.clip(f.astype(np.float32) + rng.normal(0, rng.uniform(2, 7), f.shape), 0, 255).astype(np.uint8)
    ok, enc = cv2.imencode(".jpg", f, [cv2.IMWRITE_JPEG_QUALITY, int(rng.uniform(55, 85))])
    return cv2.imdecode(enc, cv2.IMREAD_COLOR), Htrue


def align(photo, refs, det, norm):
    """The spot in view and its homography (painting -> photo), or None; and the time it took."""
    t0 = time.perf_counter()
    gray = cv2.cvtColor(photo, cv2.COLOR_BGR2GRAY)
    kp, des = det.detectAndCompute(gray, None)
    best = None
    if des is not None and len(kp) >= MIN_INLIERS:
        matcher = cv2.BFMatcher(norm)
        for sid, (pts, rdes) in refs.items():
            if rdes is None or len(rdes) < 2:
                continue
            good = [m for m, n in (p for p in matcher.knnMatch(des, rdes, k=2) if len(p) == 2) if m.distance < 0.75 * n.distance]
            if len(good) < MIN_INLIERS:
                continue
            src = pts[[m.trainIdx for m in good]].reshape(-1, 1, 2)
            dst = np.float32([kp[m.queryIdx].pt for m in good]).reshape(-1, 1, 2)
            Hm, mask = cv2.findHomography(src, dst, cv2.RANSAC, 5.0, maxIters=4000, confidence=0.995)
            if Hm is None:
                continue
            inl = int(mask.sum())
            if inl >= MIN_INLIERS and (best is None or inl > best[1]):
                best = (sid, inl, Hm)
    return best, time.perf_counter() - t0


def corners(box):
    x0, y0, x1, y1 = box
    return np.float32([[x0, y0], [x1, y0], [x1, y1], [x0, y1]]).reshape(-1, 1, 2)


def run(kind, ref_img, photo_img, spots, trials, seed, sheet, tag):
    """References from ref_img (what the game ships), photos of photo_img (the replica on the wall)."""
    det, norm = detector(kind)
    refs = references(ref_img, spots, det)
    boxes = {sid: box for sid, _, box in spots}
    rng = np.random.default_rng(seed)
    rows, errs, times, right = [], [], [], 0
    for t in range(trials):
        sid, name, box = spots[t % len(spots)]
        photo, Htrue = synthetic_photo(photo_img, box, rng)
        best, dt = align(photo, refs, det, norm)
        times.append(dt)
        true_c = cv2.perspectiveTransform(corners(box), Htrue)
        ok = best is not None and best[0] == sid
        err = None
        if ok:
            right += 1
            err = float(np.linalg.norm(cv2.perspectiveTransform(corners(box), best[2]) - true_c, axis=2).mean())
            errs.append(err)
        rows.append({"spot": sid, "found": best[0] if best else None, "inliers": best[1] if best else 0,
                     "corner_error_px": None if err is None else round(err, 2), "ms": round(dt * 1000, 1)})
        if t < len(spots) and len(sheet) < 10:
            vis = photo.copy()
            cv2.polylines(vis, [np.int32(true_c)], True, (40, 40, 220), 2)
            if best is not None:
                cv2.polylines(vis, [np.int32(cv2.perspectiveTransform(corners(boxes[best[0]]), best[2]))], True, (60, 200, 60), 3)
            label = f"{kind}{tag}: {name} -> {best[0] if best else 'none'} ({best[1] if best else 0} inliers)"
            cv2.rectangle(vis, (0, 0), (len(label) * 11 + 16, 34), (255, 255, 255), -1)
            cv2.putText(vis, label, (8, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (20, 20, 20), 2, cv2.LINE_AA)
            sheet.append(cv2.resize(vis, (640, 360), interpolation=cv2.INTER_AREA))
    e = np.array(errs) if errs else np.array([np.nan])
    return {
        "detector": kind,
        "trials": trials,
        "recognised": right,
        "recognition_rate": round(right / trials, 3),
        "corner_error_px_median": round(float(np.nanmedian(e)), 2),
        "corner_error_px_p90": round(float(np.nanpercentile(e, 90)), 2),
        "ms_per_frame_median": round(float(np.median(times)) * 1000, 1),
        "reference_features": {k: int(len(v[0])) for k, v in refs.items()},
        "rows": rows,
    }


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=os.path.join(HERE, "museum_align_out"))
    ap.add_argument("--trials", type=int, default=40)
    ap.add_argument("--detector", default="both", choices=["sift", "orb", "both"])
    ap.add_argument("--copy", action="store_true", help="photograph a simulated hand copy instead of the scan itself")
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--spots", default=None, help="the spots' file (default Resources/Map/museum.json)")
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    img = load_painting()
    spots = load_spots(a.spots)
    # the references always come from the scan (what the game ships); the photos are of the scan or of a "hand copy"
    shown = hand_copy(img, np.random.default_rng(a.seed + 100)) if a.copy else img
    tag = " (copy)" if a.copy else ""
    report = {"photo_of": "hand copy (simulated)" if a.copy else "print of the scan", "photo_size": PHOTO, "results": []}
    sheet = []
    for kind in (["sift", "orb"] if a.detector == "both" else [a.detector]):
        r = run(kind, img, shown, spots, a.trials, a.seed, sheet, tag)
        report["results"].append(r)
        print(f"{kind}{tag}: {r['recognised']}/{r['trials']} recognised, corner error median {r['corner_error_px_median']} px, "
              f"p90 {r['corner_error_px_p90']} px, {r['ms_per_frame_median']} ms/frame")
    name = "align_report_copy.json" if a.copy else "align_report.json"
    json.dump(report, open(os.path.join(a.out, name), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    if sheet:
        while len(sheet) % 2:
            sheet.append(np.full_like(sheet[0], 255))
        grid = np.vstack([np.hstack(sheet[i:i + 2]) for i in range(0, len(sheet), 2)])
        cv2.imwrite(os.path.join(a.out, "align_sheet_copy.jpg" if a.copy else "align_sheet.jpg"), grid, [cv2.IMWRITE_JPEG_QUALITY, 88])


if __name__ == "__main__":
    main()
