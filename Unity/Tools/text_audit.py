"""What the game's text check (TextAudit.cs) found, drawn onto its screenshots.

Every screenshot run of the game (-uishots, -shots, -storyshots, ...) writes text_audit.jsonl beside its shots: each word
on the screen that goes past the picture it sits on (outside), into its frame (frame), is cut short (cut), runs into
other words (overlap) or off the screen (offscreen), with where. This draws each onto its shot (the box green, the words
red, orange for frame, blue for overlap), writes the drawn shots and a page listing them into OUT, and prints the
distinct problems, most often seen first.

    python Unity/Tools/text_audit.py OUT RUN_DIR [RUN_DIR ...]
"""
import collections
import html
import json
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

COLOURS = {"outside": (230, 30, 30), "cut": (200, 0, 160), "offscreen": (230, 30, 30), "frame": (245, 140, 0),
           "overlap": (30, 90, 230)}


def font(size):
    for f in ("C:/Windows/Fonts/msyh.ttc", "C:/Windows/Fonts/arial.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def key(f):
    """One problem wherever and whenever it shows: its kind, where it is (numbers of rows taken out), its words."""
    return (f["kind"], re.sub(r"\d+", "#", f["path"]), re.sub(r"\d+([.,:]\d+)*", "#", f["text"]))


def main():
    out, runs = sys.argv[1], sys.argv[2:]
    os.makedirs(out, exist_ok=True)
    seen = collections.OrderedDict()
    looked = 0
    pages = []
    for run in runs:
        name = os.path.basename(os.path.normpath(run))
        p = os.path.join(run, "text_audit.jsonl")
        if not os.path.exists(p):
            print(f"{name}: no text_audit.jsonl")
            continue
        by_shot = collections.OrderedDict()
        for line in open(p, encoding="utf-8"):
            f = json.loads(line)
            if f["kind"] == "looked":
                looked += 1
                continue
            by_shot.setdefault(f["shot"], []).append(f)
            seen.setdefault(key(f), []).append((name, f))
        for shot, found in by_shot.items():
            src = os.path.join(run, shot + ".png")
            if not os.path.exists(src):
                continue
            im = Image.open(src).convert("RGB")
            d = ImageDraw.Draw(im)
            ft = font(18)
            for f in found:
                c = COLOURS.get(f["kind"], (230, 30, 30))
                if f["kind"] != "overlap":
                    d.rectangle(f["box"], outline=(20, 170, 60), width=2)
                d.rectangle(f["ink"], outline=c, width=3)
                x, y = f["ink"][0], max(0, f["ink"][1] - 22)
                d.text((x, y), f"{f['kind']}: {f['how']}", fill=c, font=ft, stroke_width=2, stroke_fill=(255, 255, 255))
            fn = f"{name}__{shot.replace('/', '_')}.png"
            im.save(os.path.join(out, fn))
            pages.append((name, shot, fn, found))
    # the page
    rows = []
    for (kind, path, text), hits in sorted(seen.items(), key=lambda kv: -len(kv[1])):
        name, f = hits[0]
        rows.append(f"<tr><td>{kind}</td><td>{html.escape(text)}</td><td>{html.escape(f['how'])}</td><td>{len(hits)}</td>"
                    f"<td>{html.escape(name)}/{html.escape(f['shot'])}</td><td class=p>{html.escape(path)}</td></tr>")
    shots = "".join(f"<figure><figcaption>{html.escape(n)} / {html.escape(s)}: "
                    f"{', '.join(sorted(set(x['kind'] for x in found)))}</figcaption><a href='{fn}'><img src='{fn}'></a></figure>"
                    for n, s, fn, found in pages)
    page = (f"<!doctype html><meta charset=utf-8><title>Text check</title><style>body{{font-family:sans-serif;margin:20px}}"
            f"td{{border-bottom:1px solid #ddd;padding:3px 8px;font-size:14px}}.p{{color:#888;font-size:12px}}"
            f"img{{width:100%}}figure{{margin:14px 0}}</style><h1>Text check: {len(seen)} problems on {looked} shots looked at</h1>"
            f"<table><tr><th>kind</th><th>words</th><th>how</th><th>times</th><th>first seen</th><th>where</th></tr>{''.join(rows)}</table>{shots}")
    open(os.path.join(out, "index.html"), "w", encoding="utf-8").write(page)
    print(f"{looked} shots looked at, {len(seen)} distinct problems, {len(pages)} shots drawn -> {out}")
    for (kind, path, text), hits in sorted(seen.items(), key=lambda kv: -len(kv[1])):
        name, f = hits[0]
        print(f"{kind:9} x{len(hits):<3} {text[:50]!r:54} {f['how']:28} {name}/{f['shot']}  [{path[-80:]}]")


if __name__ == "__main__":
    main()
