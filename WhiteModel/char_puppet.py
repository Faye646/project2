"""
A character as a paper puppet (纸片关节动, the way the user describes 桃源深处有人家's people moving, 2026-11-26):
the drawing cut into the pieces that move on their own:
  head      turns at the neck
  arm_l/r   each whole arm (sleeve and hand), turning at its shoulder: swaying as it walks, laid on the table
  torso     the body above the hips, whole behind the arms (filled in), so that an arm can turn right away from it
  skirt     the robe below the hips, whole behind the arms and over the feet: Unity bends it as a mesh (dragged by
            the steps as it walks; at the hips and knees when it sits sideways)
  foot_l/r  the shoes, under the hem, stepping forward and back
Every piece is the drawing (card.png, opaque inside the silhouette) where it shows, plus what the pieces in front of it
hide, filled in from its own paint (never from the ink lines), and it overlaps its neighbours by a couple of pixels so
that no seam shows. The cuts and joints are set by hand per figure (PUPPETS), in the pixels of char_prep.py's crop.

Writes WhiteModel/Characters/<id>/puppet/<piece>.png, puppet.json (each piece's box in the drawing, its joint and
drawing order; the hips, the knees and the hem for the skirt's bending) and puppet_check.png (the cuts over the
drawing, and the pieces apart).

PYTHONUTF8=1 python WhiteModel/char_puppet.py shusheng
"""
import json
import os
import sys

import cv2
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

HERE = os.path.dirname(os.path.abspath(__file__))

PUPPETS = {
    "shusheng": dict(
        neck=(330, 494),
        neck_fill=[(284, 436), (388, 436), (398, 508), (276, 508)],     # under the hair locks: collar and neck
        arms=dict(
            arm_l=dict(pivot=(246, 530), poly=[(226, 470), (262, 540), (270, 700), (274, 858), (254, 890),
                                               (200, 894), (110, 912), (52, 892), (0, 874), (0, 470)]),
            arm_r=dict(pivot=(424, 534), poly=[(404, 470), (589, 470), (589, 772), (562, 806), (534, 846),
                                               (494, 868), (452, 860), (437, 820), (430, 700), (416, 560)]),
        ),
        # the body's own outline where the arms hide it: the torso down to the hips, the robe from there to the hem
        torso_outline=[(238, 500), (428, 508), (446, 560), (456, 700), (462, 778), (170, 778), (196, 700), (220, 560)],
        skirt_outline=[(170, 748), (462, 748), (500, 900), (512, 985), (44, 995), (58, 900)],
        feet=dict(
            foot_l=dict(pivot=(287, 1141), ellipse=(287, 1153, 55, 19)),
            foot_r=dict(pivot=(399, 1119), ellipse=(399, 1133, 34, 21)),
        ),
        # the dark under-robe's lower edge: above it the hem is filled in where the shoes were cut out
        hem=[(95, 1040), (485, 1040), (478, 1100), (450, 1118), (420, 1132), (380, 1140), (340, 1146), (300, 1146),
             (240, 1141), (180, 1133), (120, 1125), (100, 1095)],
        hem_row=1146,
        # the hands, found by the skin paint inside these boxes; each turns at its wrist (the top of the skin, under the
        # cuff). The user's ask (11-26): the hand out of the big sleeve, copied (mirrored) for the hidden one
        hands=dict(hand_l=(170, 835, 275, 912), hand_r=(470, 798, 535, 866)),
        hand_copy=dict(hand_r=("hand_l", 0.9)),
    ),
    # the 小二 (第一排第五个): short jacket with puffed cuffs, both hands showing, baggy trousers gathered at the ankles
    "xiaoer": dict(
        neck=(292, 458),
        neck_fill=[(245, 415), (345, 415), (345, 505), (245, 505)],
        arms=dict(
            arm_l=dict(pivot=(222, 512), poly=[(225, 470), (246, 500), (244, 560), (250, 650), (262, 700), (262, 760),
                                               (250, 792), (140, 788), (80, 778), (46, 742), (52, 690), (90, 600),
                                               (150, 520)]),
            arm_r=dict(pivot=(352, 500), poly=[(330, 476), (420, 516), (460, 640), (478, 700), (474, 748), (432, 748),
                                               (405, 736), (390, 690), (375, 640), (362, 560), (345, 500)]),
        ),
        torso_outline=[(205, 495), (345, 478), (400, 515), (410, 640), (415, 740), (175, 740), (180, 640), (190, 540)],
        skirt_outline=[(165, 705), (430, 705), (450, 820), (445, 990), (160, 1000), (150, 820)],
        feet=dict(
            foot_l=dict(pivot=(213, 1052), ellipse=(210, 1080, 49, 30)),
            foot_r=dict(pivot=(325, 1050), ellipse=(345, 1074, 47, 27)),
        ),
        hem=[(150, 990), (430, 990), (428, 1032), (390, 1045), (340, 1050), (300, 1048), (240, 1056), (200, 1052),
             (160, 1045)],
        hem_row=1050,
        hands=dict(hand_l=(140, 780, 215, 872), hand_r=(415, 728, 482, 806)),
    ),
    # ---- the other looks of the PSD (2026-11-26). A piece set to None is left out (an empty picture at its joint): no
    # feet under a robe to the floor, no hand where only a fingertip shows (it stays with its sleeve), no arms where both
    # hold something before the body (the 管事's abacus). head_poly: the head is no more than this (a beard below the
    # shoulders' tops); head_extra: and this too (a hat's wing hanging beside the body)
    "furen": dict(                # 富贵女性: long wide sleeves, a dress to the floor
        neck=(305, 482),
        neck_fill=[(262, 440), (350, 440), (350, 520), (262, 520)],
        arms=dict(
            arm_l=dict(pivot=(218, 520), poly=[(225, 475), (244, 520), (252, 560), (255, 650), (257, 745), (245, 775),
                                               (232, 800), (215, 812), (190, 816), (175, 818), (140, 820), (118, 812),
                                               (105, 792), (98, 770), (0, 770), (0, 475)]),
            arm_r=dict(pivot=(402, 525), poly=[(372, 478), (505, 478), (505, 786), (470, 787), (440, 787), (420, 782),
                                               (404, 772), (398, 700), (392, 611), (380, 540)]),
        ),
        torso_outline=[(225, 490), (395, 495), (420, 560), (430, 700), (440, 790), (180, 790), (195, 700), (210, 560)],
        skirt_outline=[(190, 650), (430, 650), (445, 760), (460, 880), (470, 990), (40, 1000), (90, 880), (130, 780),
                       (160, 700)],
        feet=None, hem=None, hem_row=1045, hands=None,
        reach=0.5,                # eating, the far sleeve only half as far toward the table (a wide sleeve held out flies)
    ),
    "haizi": dict(                # 孩子: both hands out of the sleeves, two little shoes under the robe
        neck=(258, 352),
        neck_fill=[(205, 320), (310, 320), (315, 395), (200, 395)],
        head_poly=[(0, 0), (467, 0), (467, 340), (320, 345), (300, 356), (260, 362), (215, 356), (190, 345), (0, 345)],
        arms=dict(
            arm_l=dict(pivot=(180, 425), poly=[(170, 385), (205, 398), (208, 470), (205, 560), (203, 640), (202, 700),
                                               (195, 711), (140, 725), (85, 702), (44, 673), (0, 668), (0, 385)]),
            arm_r=dict(pivot=(360, 425), poly=[(335, 390), (467, 390), (467, 650), (440, 662), (418, 680), (400, 682),
                                               (390, 600), (370, 500), (352, 440)]),
        ),
        torso_outline=[(185, 390), (350, 395), (375, 480), (400, 600), (410, 700), (110, 700), (135, 560), (160, 450)],
        skirt_outline=[(110, 650), (420, 650), (440, 720), (445, 860), (40, 900), (70, 760)],
        feet=dict(
            foot_l=dict(pivot=(232, 960), ellipse=(232, 972, 31, 21)),
            foot_r=dict(pivot=(340, 942), ellipse=(340, 952, 25, 21)),
        ),
        hem=[(140, 880), (445, 860), (440, 875), (415, 905), (360, 932), (320, 948), (267, 955), (200, 952), (145, 935)],
        hem_row=955,
        hands=dict(hand_l=(135, 695, 200, 766), hand_r=(405, 655, 450, 722)), hand_grow=8,
    ),
    "sushi": dict(                # 苏轼 (and 苏辙, the same figure): 幞头 with a wing hanging at the left, black cuffs
        neck=(290, 495),
        neck_fill=[(250, 460), (335, 460), (340, 530), (245, 530)],
        head_extra=[[(15, 440), (185, 440), (185, 520), (160, 548), (100, 625), (15, 625)],
                    [(400, 470), (480, 470), (480, 560), (445, 562), (412, 548)]],
        arms=dict(
            arm_l=dict(pivot=(198, 578), poly=[(205, 525), (240, 560), (248, 622), (254, 726), (258, 770), (250, 795),
                                               (228, 845), (215, 878), (160, 893), (110, 910), (79, 922), (0, 922),
                                               (0, 520)]),
            arm_r=dict(pivot=(395, 578), poly=[(370, 540), (522, 540), (522, 786), (480, 787), (440, 788), (422, 786),
                                               (418, 740), (405, 650), (390, 590)]),
        ),
        torso_outline=[(215, 530), (375, 540), (405, 620), (420, 700), (425, 790), (150, 790), (175, 700), (195, 600)],
        skirt_outline=[(140, 735), (430, 735), (440, 800), (445, 900), (90, 960), (100, 880), (120, 800)],
        feet=dict(
            foot_l=dict(pivot=(262, 1110), ellipse=(262, 1124, 46, 22)),
            foot_r=dict(pivot=(353, 1083), ellipse=(353, 1093, 44, 16)),
        ),
        hem=[(150, 1040), (470, 1020), (460, 1050), (400, 1072), (355, 1078), (310, 1086), (260, 1100), (210, 1092),
             (170, 1078)],
        hem_row=1100,
        hands=dict(hand_l=(160, 830, 230, 898), hand_r=(420, 780, 488, 854)), hand_grow=8,
    ),
    "guniang": dict(              # the girl: puffed short sleeves, hands out, trousers to the knee, bare shins, shoes
        neck=(265, 470),
        neck_fill=[(215, 420), (310, 420), (310, 500), (215, 500)],
        arms=dict(
            arm_l=dict(pivot=(152, 495), poly=[(205, 440), (205, 470), (200, 500), (185, 560), (165, 625), (160, 642),
                                               (140, 665), (105, 678), (40, 678), (0, 678), (0, 440)]),
            arm_r=dict(pivot=(345, 492), poly=[(330, 445), (464, 445), (464, 690), (420, 688), (390, 680), (375, 650),
                                               (365, 620), (358, 560), (345, 500)]),
        ),
        torso_outline=[(190, 450), (340, 450), (370, 520), (375, 640), (380, 730), (140, 730), (150, 640), (165, 520)],
        skirt_outline=[(130, 690), (390, 690), (400, 800), (400, 860), (125, 860), (130, 800)],
        feet=dict(                # the shins with the shoes, from under the trousers
            foot_l=dict(pivot=(197, 950), poly=[(160, 942), (235, 942), (240, 1008), (262, 1028), (262, 1069), (150, 1069),
                                                (155, 1008)]),
            foot_r=dict(pivot=(322, 950), poly=[(285, 942), (360, 942), (362, 990), (400, 1008), (400, 1052), (280, 1052),
                                                (283, 990)]),
        ),
        hem=[(150, 900), (400, 900), (400, 952), (150, 955)],
        hem_row=952,
        hands=dict(hand_l=(32, 655, 118, 796), hand_r=(372, 665, 428, 796)), hand_grow=8,
    ),
    "guanshi": dict(              # 管事: both arms hold the abacus before the body, so they stay with it; a robe to the floor
        neck=(335, 445),
        neck_fill=[(250, 400), (420, 400), (420, 470), (250, 470)],
        head_poly=[(120, 0), (530, 0), (530, 230), (500, 330), (465, 400), (425, 440), (398, 468), (360, 470), (330, 442),
                   (280, 420), (230, 390), (185, 340), (155, 290), (125, 120)],
        arms=None, hands=None, feet=None, hem=None, hem_row=1078,
        torso_outline=[(100, 440), (530, 440), (530, 840), (60, 840)],
        skirt_outline=[(60, 800), (530, 800), (540, 1080), (30, 1080)],
        pivots=dict(arm_l=(140, 480), arm_r=(470, 480)),
    ),
    "gongren": dict(              # 工人: bare arms with wristbands, the beard over the chest, baggy trousers, boots
        neck=(285, 510),
        neck_fill=[(200, 440), (380, 440), (380, 530), (200, 530)],
        head_poly=[(60, 0), (470, 0), (470, 320), (455, 400), (430, 450), (405, 490), (360, 522), (300, 535), (230, 530),
                   (190, 500), (160, 470), (125, 445), (92, 400), (60, 330)],
        arms=dict(
            arm_l=dict(pivot=(115, 490), poly=[(150, 440), (186, 480), (192, 560), (190, 650), (182, 730), (160, 755),
                                               (140, 768), (138, 800), (128, 822), (60, 824), (0, 824), (0, 440)]),
            arm_r=dict(pivot=(440, 500), poly=[(398, 470), (512, 470), (512, 822), (480, 824), (445, 822), (440, 800),
                                               (440, 760), (410, 752), (404, 650), (404, 560), (398, 500)]),
        ),
        torso_outline=[(140, 470), (420, 480), (440, 560), (445, 700), (445, 830), (120, 830), (125, 700), (130, 560)],
        skirt_outline=[(110, 760), (450, 760), (460, 900), (450, 1040), (120, 1040), (100, 900)],
        feet=dict(
            foot_l=dict(pivot=(195, 1040), poly=[(152, 1024), (234, 1024), (242, 1070), (260, 1092), (262, 1123),
                                                (138, 1123), (145, 1075)]),
            foot_r=dict(pivot=(325, 1040), poly=[(284, 1024), (366, 1024), (374, 1070), (392, 1092), (394, 1123),
                                                (272, 1123), (279, 1075)]),
        ),
        hem=[(110, 960), (460, 960), (440, 1010), (400, 1040), (330, 1045), (290, 1040), (250, 1045), (190, 1046),
             (140, 1030)],
        hem_row=1046,
        hands=dict(hand_l=(38, 805, 128, 886), hand_r=(423, 805, 485, 879)), hand_grow=8,
    ),
    "laofu": dict(                # 老妇: a wide-sleeved jacket over a robe to the floor; only fingertips show
        neck=(370, 445),
        neck_fill=[(320, 380), (420, 380), (420, 480), (320, 480)],
        head_poly=[(40, 0), (540, 0), (540, 300), (470, 400), (420, 440), (385, 470), (330, 440), (262, 424), (225, 440),
                   (180, 466), (120, 470), (40, 420)],
        arms=dict(
            arm_l=dict(pivot=(215, 470), poly=[(252, 415), (255, 470), (252, 560), (250, 612), (245, 700), (240, 790),
                                               (180, 795), (135, 798), (100, 794), (70, 770), (30, 726), (0, 726),
                                               (0, 415)]),
            arm_r=dict(pivot=(425, 480), poly=[(380, 430), (615, 430), (615, 716), (592, 714), (552, 750), (530, 778),
                                               (470, 780), (464, 700), (464, 600), (440, 520), (400, 460)]),
        ),
        torso_outline=[(230, 415), (400, 430), (450, 520), (470, 640), (475, 760), (180, 760), (200, 640), (215, 520)],
        skirt_outline=[(150, 660), (480, 660), (500, 760), (520, 1000), (90, 1010), (110, 780)],
        feet=None, hem=None, hem_row=1040, hands=None,
        reach=0.5,
    ),
}


# the recoloured copies (char_recolor.py) are cut as the layered figure they copy
for _c in ("brown", "green", "purple"):
    PUPPETS[f"shusheng_{_c}"] = PUPPETS["shusheng"]
PUPPETS["suzhe"] = PUPPETS["sushi"]
for _base, _copies in (("furen", ("purple", "cyan", "green")), ("haizi", ("purple", "cyan", "green")),
                       ("guanshi", ("brown",)), ("gongren", ("green", "butcher")), ("laofu", ("teal", "pink"))):
    for _c in _copies:
        PUPPETS[f"{_base}_{_c}"] = PUPPETS[_base]


def poly_mask(shape, pts):
    im = Image.new("L", (shape[1], shape[0]), 0)
    ImageDraw.Draw(im).polygon([tuple(p) for p in pts], fill=255)
    return np.asarray(im) > 127


def ellipse_mask(shape, e):
    cx, cy, rx, ry = e
    yy, xx = np.mgrid[:shape[0], :shape[1]]
    return ((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2 <= 1


def nearest_fill(rgb, solid):
    idx = ndi.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    return rgb[idx[0], idx[1]]


def main(fid):
    cfg = PUPPETS[fid]
    src = os.path.join(HERE, "Characters", fid)
    out = os.path.join(src, "puppet")
    os.makedirs(out, exist_ok=True)
    for f in os.listdir(out):
        os.remove(os.path.join(out, f))
    meta = json.load(open(os.path.join(src, "meta.json"), encoding="utf-8"))
    card = np.asarray(Image.open(os.path.join(src, "card.png")).convert("RGBA")).astype(np.float32) / 255
    H, W = card.shape[:2]
    rgb, alpha = card[..., :3], card[..., 3]
    sil = alpha > 0.5
    ink = np.asarray(Image.open(os.path.join(src, "lines_mask.png")))[:H, :W] > 60
    ink = ndi.binary_dilation(ink, iterations=2)
    yy = np.arange(H)[:, None] * np.ones((1, W))
    head = np.asarray(Image.open(os.path.join(src, "head_mask.png")))[:H] > 127
    # the hair's own ink outline round the edge belongs to the head too (the mask stops inside it)
    head = head | (ndi.binary_dilation(head, iterations=10) & sil & (yy < cfg["neck"][1] + 4))
    head = head | (sil & (yy < cfg["neck"][1] - 6))                 # and all that stands above the neck (ribbons, ties)
    if cfg.get("head_poly"):
        head = head & poly_mask((H, W), cfg["head_poly"])
    extra = cfg.get("head_extra") or []
    for poly in (extra if extra and isinstance(extra[0][0], (list, tuple)) else [extra] if extra else []):
        head = head | (poly_mask((H, W), poly) & sil)
    m = meta["metres_per_px"]
    hip = int(round(meta["bottom"] - meta["joints"]["hip"] / m))
    knee = int(round(meta["bottom"] - meta["joints"]["knee"] / m))

    # the hands: the skin paint in each box with its ink round it, but nothing above the skin's top edge (the cuff's
    # line stays with the sleeve); the wrist is the middle of that edge
    skin = np.asarray(Image.open(os.path.join(src, "skin_mask.png")))[:H, :W] > 76
    hands, wrists, tops = {}, {}, {}
    for k, (bx0, by0, bx1, by1) in (cfg.get("hands") or {}).items():
        box = np.zeros((H, W), bool)
        box[by0:by1, bx0:bx1] = True
        sk = skin & box
        cols = np.nonzero(sk.any(0))[0]
        top = np.full(W, float(H))
        for c in cols:
            top[c] = np.nonzero(sk[:, c])[0].min()
        top = ndi.minimum_filter1d(top, 11)                       # the ink at the hand's sides counts too
        hands[k] = ndi.binary_dilation(sk, iterations=cfg.get("hand_grow", 5)) & sil & box & (yy >= top[None, :] - 1)
        wrists[k] = (float(cols.mean()), float(np.median(top[cols])))
        tops[k] = top
    any_hand = np.any(list(hands.values()), 0) if hands else np.zeros((H, W), bool)
    arms = {k: poly_mask((H, W), v["poly"]) & sil & ~head & ~any_hand for k, v in (cfg.get("arms") or {}).items()}
    any_arm = np.any(list(arms.values()), 0) if arms else np.zeros((H, W), bool)
    cover = any_arm | any_hand                                     # what the body must be whole behind
    feet = {k: (ellipse_mask((H, W), v["ellipse"]) if "ellipse" in v else poly_mask((H, W), v["poly"])) & sil
            for k, v in (cfg.get("feet") or {}).items()}
    any_foot = np.any(list(feet.values()), 0) if feet else np.zeros((H, W), bool)
    body = sil & ~head & ~cover & ~any_foot
    torso_out = poly_mask((H, W), cfg["torso_outline"])
    skirt_out = poly_mask((H, W), cfg["skirt_outline"])
    neck = poly_mask((H, W), cfg["neck_fill"])
    hem = poly_mask((H, W), cfg["hem"]) if cfg.get("hem") else np.zeros((H, W), bool)

    def row_fill(img, solid, hole):
        """Each hole pixel the colour of the nearest solid pixel in its own row (clothes run in vertical panels: a
        trouser leg is filled from the trousers beside it, not from the jacket above), the rest from the nearest in 2D;
        then softened up and down so the rows don't show."""
        out = nearest_fill(img, solid)
        for y in np.nonzero(hole.any(1))[0]:
            xs = np.nonzero(solid[y])[0]
            if len(xs) == 0:
                continue
            hx = np.nonzero(hole[y])[0]
            k = np.clip(np.searchsorted(xs, hx), 1, len(xs) - 1)
            left, right = xs[k - 1], xs[k]
            pick = np.where(np.abs(hx - left) <= np.abs(right - hx), left, right)
            out[y, hx] = img[y, pick]
        soft = ndi.gaussian_filter(out, (5, 1.5, 0))
        return np.where(hole[..., None], soft, out)

    def piece(own, hidden):
        """The drawing on `own`, the `hidden` part filled from own's paint (row by row, never from the ink lines),
        alpha 1 on both; grown 2 px into the silhouette so that it overlaps its neighbours."""
        hole = hidden & ~own
        src = ndi.binary_erosion(own, iterations=5) & (alpha > 0.98) & ~ink
        if src.sum() < 200:
            src = own & (alpha > 0.98) & ~ink
        img = row_fill(rgb, src, hole)
        grown = ndi.binary_dilation(own, iterations=2) & sil
        a = np.where(grown, alpha, 0)
        a = np.maximum(a, hole.astype(np.float32))
        col = np.where((grown & ~hole)[..., None], rgb, img)
        return col, a

    # The far arm (arm_r: the drawings are turned a little to the screen's right, so that arm is the one behind) swings
    # back behind the body (the user, 11-26: "被遮挡的手应该在身体下面被遮挡"): it lies between two layers of the body.
    # Behind it the torso and the skirt whole (filled in under both arms); in front of it the same, filled in only
    # under the near arm, left open where the far arm is drawn over the body: at rest the far arm shows through that
    # opening as drawn, swung back it goes under the body.
    far_cover = arms.get("arm_r", np.zeros((H, W), bool)) | hands.get("hand_r", np.zeros((H, W), bool))
    near_cover = cover & ~far_cover
    over = 8                                                       # torso and skirt overlap across the hip line
    upper, lower = yy < hip + over, yy >= hip - over
    parts = {
        "torso": piece(body & upper, (torso_out & cover & upper) | (neck & head)),
        "skirt": piece(body & lower, (skirt_out & cover & lower) | (any_foot & hem)),
    }
    if "arm_r" in arms:
        parts["torso_front"] = piece(body & upper, (torso_out & near_cover & upper) | (neck & head))
        parts["skirt_front"] = piece(body & lower, (skirt_out & near_cover & lower) | (any_foot & hem))
    for k, mk in arms.items():
        parts[k] = piece(mk, np.zeros_like(mk))
    copies = cfg.get("hand_copy", {})
    for k, mk in hands.items():
        if k in copies:
            continue
        # the wrist runs on up under the cuff, painted as the hand, so that no gap shows when the hand turns
        ext = np.zeros((H, W), bool)
        for c in np.nonzero(mk.any(0))[0]:
            t0 = int(tops[k][c])
            ext[max(t0 - 16, 0):t0, c] = True
        parts[k] = piece(mk, ext & ~mk)
    for k, mk in feet.items():
        parts[k] = piece(mk, np.zeros_like(mk))
    parts["head"] = piece(head, np.zeros_like(head))

    pivots = {"torso": (meta["cx"], hip), "skirt": (meta["cx"], hip), "head": cfg["neck"],
              "torso_front": (meta["cx"], hip), "skirt_front": (meta["cx"], hip),
              **{k: v["pivot"] for k, v in (cfg.get("arms") or {}).items()},
              **{k: v["pivot"] for k, v in (cfg.get("feet") or {}).items()}, **wrists}
    # the pieces left out: an empty picture at a joint of their own (an arm at its shoulder, a hand at the end of its
    # arm, a foot under the hem)
    given = cfg.get("pivots", {})
    for k, at in (("arm_l", (meta["cx"] - 90, cfg["neck"][1] + 40)), ("arm_r", (meta["cx"] + 90, cfg["neck"][1] + 40)),
                  ("foot_l", (meta["cx"] - 45, meta["bottom"] - 20)), ("foot_r", (meta["cx"] + 45, meta["bottom"] - 30))):
        pivots.setdefault(k, given.get(k, at))
    for k, arm in (("hand_l", "arm_l"), ("hand_r", "arm_r")):
        pivots.setdefault(k, given.get(k, (pivots[arm][0], pivots[arm][1] + 250)))
    empty = np.zeros((H, W, 3), np.float32), np.zeros((H, W), np.float32)
    for k in ("arm_l", "arm_r", "hand_l", "hand_r", "foot_l", "foot_r"):
        if k not in parts and k not in cfg.get("hand_copy", {}):
            parts[k] = empty
    # back to front: the whole skirt and torso, the far hand and arm, the torso in front of them, the feet, the skirt in
    # front, the near hand and arm, the head
    order = {"skirt": 3, "torso": 5, "hand_r": 6, "arm_r": 7, "torso_front": 10, "foot_l": 15, "foot_r": 15,
             "skirt_front": 20, "hand_l": 25, "arm_l": 30, "head": 40}
    info = dict(figure=fid, metres_per_px=m, foot=[meta["cx"], meta["bottom"]], hip=hip, knee=knee,
                hem=cfg["hem_row"], size=[W, H], pieces={}, reach=cfg.get("reach", 1.0),
                # an arm whose hand was hidden in the drawing (and copied): it swings forward only, never across the body
                occluded=["arm_" + k[-1] for k in cfg.get("hand_copy", {})], far="arm_r" if "arm_r" in arms else None)
    boxes = {}
    for k, (col, a) in parts.items():
        ys, xs = np.nonzero(a > 0.01)
        if len(xs) == 0:                                           # left out: 2 x 2 clear pixels at its joint
            px, py = (int(round(v)) for v in pivots[k])
            Image.new("RGBA", (2, 2), (0, 0, 0, 0)).save(os.path.join(out, f"{k}.png"))
            boxes[k] = (px - 1, py - 1, px + 1, py + 1)
            info["pieces"][k] = dict(box=[px - 1, py - 1, 2, 2], pivot=[float(pivots[k][0]), float(pivots[k][1])],
                                     order=order[k])
            print(f"  {k}: (none)")
            continue
        x0, y0, x1, y1 = max(xs.min() - 2, 0), max(ys.min() - 2, 0), min(xs.max() + 3, W), min(ys.max() + 3, H)
        if k == "skirt_front":                                     # the same picture box as the skirt: one mesh bends both
            x0, y0, x1, y1 = boxes["skirt"]
        boxes[k] = (x0, y0, x1, y1)
        rgba = np.concatenate([col, a[..., None]], -1)[y0:y1, x0:x1]
        Image.fromarray((np.clip(rgba, 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, f"{k}.png"))
        info["pieces"][k] = dict(box=[int(x0), int(y0), int(x1 - x0), int(y1 - y0)],
                                 pivot=[float(pivots[k][0]), float(pivots[k][1])], order=order[k])
        print(f"  {k}: box {info['pieces'][k]['box']}, joint {pivots[k]}")
    # a hidden hand as a mirrored (and smaller) copy of a drawn one, its wrist on the hidden hand's wrist
    for k, (fromk, scale) in copies.items():
        im = Image.open(os.path.join(out, f"{fromk}.png")).transpose(Image.FLIP_LEFT_RIGHT)
        im = im.resize((max(1, round(im.width * scale)), max(1, round(im.height * scale))), Image.LANCZOS)
        fb = info["pieces"][fromk]["box"]
        px = (fb[0] + fb[2] - wrists[fromk][0]) * scale            # the wrist in the flipped, scaled picture
        py = (wrists[fromk][1] - fb[1]) * scale
        x0, y0 = wrists[k][0] - px, wrists[k][1] - py
        im.save(os.path.join(out, f"{k}.png"))
        info["pieces"][k] = dict(box=[float(x0), float(y0), im.width, im.height], pivot=list(wrists[k]), order=order[k])
        a = np.zeros((H, W), np.float32)
        parts[k] = (np.zeros((H, W, 3), np.float32), a)
        print(f"  {k}: copy of {fromk}, mirrored ×{scale}, wrist {wrists[k]}")
    json.dump(info, open(os.path.join(out, "puppet.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

    # the cuts over the drawing, each piece tinted, joints marked; then the pieces apart
    check = Image.fromarray((np.clip(rgb * alpha[..., None] + (1 - alpha[..., None]), 0, 1) * 255).astype(np.uint8)).convert("RGBA")
    tints = {"torso": (255, 80, 80), "skirt": (255, 170, 0), "arm_l": (40, 120, 255), "arm_r": (0, 190, 120),
             "torso_front": (255, 80, 80), "skirt_front": (255, 170, 0),
             "head": (180, 60, 220), "foot_l": (0, 0, 0), "foot_r": (90, 90, 90), "hand_l": (255, 0, 160),
             "hand_r": (255, 0, 160)}
    for k, (col, a) in parts.items():
        t = np.zeros((H, W, 4), np.uint8)
        t[..., :3] = tints[k]
        t[..., 3] = ((a > 0.5) * 70).astype(np.uint8)
        check.alpha_composite(Image.fromarray(t))
    d = ImageDraw.Draw(check)
    for k, p in pivots.items():
        d.ellipse((p[0] - 6, p[1] - 6, p[0] + 6, p[1] + 6), outline=(0, 0, 0), width=3)
    d.line((0, knee, W, knee), fill=(0, 0, 0, 160), width=2)
    names = [k for k in ("head", "torso", "skirt", "arm_l", "arm_r", "foot_l", "foot_r", "hand_l", "hand_r", "torso_front",
                         "skirt_front") if k in info["pieces"]]
    sheet = Image.new("RGBA", (W * 5 + 50, H), (235, 235, 235, 255))
    sheet.alpha_composite(check, (0, 0))
    slots = {"head": 1, "torso": 1, "skirt": 2, "arm_l": 3, "arm_r": 3, "foot_l": 2, "foot_r": 2, "hand_l": 1, "hand_r": 1,
             "torso_front": 4, "skirt_front": 4}
    for k in names:
        im = Image.open(os.path.join(out, f"{k}.png"))
        bx, by = (int(v) for v in info["pieces"][k]["box"][:2])
        dy = 20 if k.startswith("foot") else 0
        sheet.alpha_composite(im, (slots[k] * (W + 10) + bx, min(by + dy, H - im.height)))
    sheet.convert("RGB").save(os.path.join(src, "puppet_check.png"))
    print("  →", out)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "shusheng")
