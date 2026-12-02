using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// Every word on the screen inside its box (the user, 2026-11-29: "你保证一下每个文本都需要在文字框以内"). Each
    /// screenshot the runs take goes through Capture, and with it every Text that shows is looked at:
    ///   outside    its ink (the glyphs it drew) goes past the picture it sits on (the nearest Image under it: a plaque,
    ///              a button, a window's paper, a bubble, a row);
    ///   frame      its ink is inside that picture but well into its frame (the sliced sprite's border: a plaque's
    ///              curled ends, a window's rim);
    ///   cut        some of its words were not drawn (they did not fit, even at the smallest best-fit size);
    ///   overlap    its ink runs into another Text's on the same picture;
    ///   offscreen  part of its ink is off the screen;
    ///   decoration its ink runs under its window's tassel, corner clouds or hills, or the title's tab.
    /// Words under a page (a full-screen dimmer or picture drawn over them) or under another camera's full picture (the
    /// hall's tags while the stove is open) are not looked at. Between the shots it looks again every half second, and
    /// what it finds that no shot showed gets a shot of its own (audit/audit_NNN.png). All goes into text_audit.jsonl
    /// beside the shots, with where on the screen (pixels from the top left); Unity/Tools/text_audit.py draws them onto
    /// the shots.
    /// </summary>
    public static class TextAudit
    {
        const float Slack = 2f;          // px past the edge allowed (a shadow, rounding)
        const float FrameShare = 0.45f;  // how far into a frame's border the ink may go, as a share of the border

        static string dir;
        static int extra, lastCount;
        static readonly HashSet<string> seen = new HashSet<string>();

        /// <summary>A screenshot to `path` (ScreenCapture.CaptureScreenshot), and the words on it looked at.</summary>
        public static void Capture(string path)
        {
            ScreenCapture.CaptureScreenshot(path);
            try
            {
                string d = Path.GetDirectoryName(path);
                if (dir == null)
                {
                    dir = d;
                    var go = new GameObject("TextAudit");
                    Object.DontDestroyOnLoad(go);
                    go.AddComponent<Watch>();
                }
                Write(d, Path.GetFileNameWithoutExtension(path), Look(), true);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("TextAudit: " + e);
            }
        }

        /// <summary>Looking again between the shots: what is new gets a shot of its own.</summary>
        class Watch : MonoBehaviour
        {
            IEnumerator Start()
            {
                var pause = new WaitForSecondsRealtime(0.5f);
                var end = new WaitForEndOfFrame();
                while (true)
                {
                    yield return pause;
                    yield return end;
                    List<JObject> found = null;
                    try
                    {
                        found = Look();
                        found.RemoveAll(f => seen.Contains(Key(f)));
                    }
                    catch (System.Exception e)
                    {
                        Debug.LogWarning("TextAudit: " + e);
                    }
                    if (found == null || found.Count == 0 || extra >= 150) continue;
                    string name = $"audit_{++extra:000}";
                    Directory.CreateDirectory(Path.Combine(dir, "audit"));
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, "audit", name + ".png"));
                    Write(dir, "audit/" + name, found, false);
                }
            }
        }

        /// <summary>One problem however its numbers run (a timer counting down is the same words).</summary>
        static string Key(JObject f) => (string)f["kind"] + "|" + (string)f["path"] + "|" + Regex.Replace((string)f["text"], @"\d+([.,:]\d+)*", "#");

        static void Write(string d, string shot, List<JObject> found, bool fromShot)
        {
            var lines = new List<string>();
            foreach (var f in found)
            {
                seen.Add(Key(f));
                f["shot"] = shot;
                lines.Add(f.ToString(Newtonsoft.Json.Formatting.None));
            }
            // every shot leaves a line, so a shot with nothing wrong is known to have been looked at
            if (fromShot) lines.Add(new JObject { ["shot"] = shot, ["kind"] = "looked", ["texts"] = lastCount, ["screen"] = new JArray(Screen.width, Screen.height) }.ToString(Newtonsoft.Json.Formatting.None));
            if (lines.Count > 0) File.AppendAllLines(Path.Combine(d, "text_audit.jsonl"), lines);
        }

        struct Seen
        {
            public Text text;
            public Rect ink;      // screen px, y up
            public Image box;
            public Rect boxRect;  // screen px, y up (clipped by a mask the text is in)
            public Camera cam;
        }

        /// <summary>A window's decorations (UIKit.Window): words of that window should keep off them.</summary>
        static readonly string[] Decorations = { "frame_tassel", "frame_cloud_l", "frame_cloud_r", "frame_hills", "frame_tab" };

        /// <summary>What is wrong with the words showing now.</summary>
        static List<JObject> Look()
        {
            var found = new List<JObject>();
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            var covers = Covers(screen);
            var shown = new List<Seen>();
            foreach (var t in Object.FindObjectsByType<Text>(FindObjectsInactive.Exclude))
            {
                if (!Showing(t)) continue;
                if (!CameraFor(t, out Camera cam) || Covered(t, cam, covers)) continue;
                if (!Ink(t, cam, out Rect ink)) continue;
                Rect? clip = MaskOf(t, cam);
                if (clip is Rect c)
                {
                    if (!c.Overlaps(ink)) continue;   // scrolled away
                    ink = Clip(ink, c);
                }
                if (!screen.Overlaps(ink)) continue;  // parked off the screen: not seen
                var box = BoxOf(t, ink, cam);
                Rect boxRect = box != null ? ScreenRect(box.rectTransform, cam, box.rectTransform.rect) : screen;
                if (clip is Rect c2) boxRect = Clip(boxRect, c2);
                shown.Add(new Seen { text = t, ink = ink, box = box, boxRect = boxRect, cam = cam });

                string off = Past(ink, screen);
                if (off != null) found.Add(Issue("offscreen", t, ink, screen, null, off));
                if (box == null) continue;
                string past = Past(ink, boxRect);
                if (past != null)
                {
                    found.Add(Issue("outside", t, ink, boxRect, box, past));
                    continue;
                }
                if (Inner(box, cam, clip) is Rect inner)
                {
                    string into = Past(ink, inner);
                    if (into != null) found.Add(Issue("frame", t, ink, inner, box, into));
                }
            }
            lastCount = shown.Count;

            // words cut short
            foreach (var s in shown)
            {
                var t = s.text;
                int drawn = t.cachedTextGenerator.characterCountVisible;
                string all = t.text.TrimEnd();
                int want = all.Length;
                if (t.supportRichText && all.IndexOf('<') >= 0) want = Regex.Replace(all, "<[^>]*>", "").Length;
                if (drawn < want) found.Add(Issue("cut", t, s.ink, s.boxRect, s.box, $"{want - drawn} of {want} characters not drawn"));
            }

            // words of a window under its decorations (the tassel, the corner clouds and hills, the title's tab)
            var decos = new List<Image>();
            foreach (var img in Object.FindObjectsByType<Image>(FindObjectsInactive.Exclude))
                if (img.isActiveAndEnabled && img.transform.parent != null && System.Array.IndexOf(Decorations, img.name) >= 0) decos.Add(img);
            foreach (var s in shown)
                foreach (var dImg in decos)
                {
                    var tt = s.text.transform;
                    if (s.box == dImg || tt.IsChildOf(dImg.transform) || !tt.IsChildOf(dImg.transform.parent)) continue;
                    var r = ScreenRect(dImg.rectTransform, s.cam, dImg.rectTransform.rect);
                    float w = Mathf.Min(s.ink.xMax, r.xMax) - Mathf.Max(s.ink.xMin, r.xMin);
                    float h = Mathf.Min(s.ink.yMax, r.yMax) - Mathf.Max(s.ink.yMin, r.yMin);
                    if (w > 6 && h > 6) found.Add(Issue("decoration", s.text, s.ink, r, dImg, $"{w:0}x{h:0} px under {dImg.name}"));
                }

            // words running into each other on the same picture
            for (int i = 0; i < shown.Count; i++)
                for (int j = i + 1; j < shown.Count; j++)
                {
                    var a = shown[i];
                    var b = shown[j];
                    if (a.box == null || a.box != b.box) continue;
                    if (a.text.transform.IsChildOf(b.text.transform) || b.text.transform.IsChildOf(a.text.transform)) continue;
                    float w = Mathf.Min(a.ink.xMax, b.ink.xMax) - Mathf.Max(a.ink.xMin, b.ink.xMin);
                    float h = Mathf.Min(a.ink.yMax, b.ink.yMax) - Mathf.Max(a.ink.yMin, b.ink.yMin);
                    if (w <= 3 || h <= 3) continue;
                    if (a.text.text == b.text.text && w * h > 0.8f * Mathf.Min(Area(a.ink), Area(b.ink))) continue;   // (a drawn shadow)
                    var f = Issue("overlap", a.text, a.ink, b.ink, a.box, $"{w:0}x{h:0} px into \"{Short(b.text.text)}\"");
                    f["other"] = PathOf(b.text.transform);
                    found.Add(f);
                }
            return found;
        }

        static float Area(Rect r) => r.width * r.height;

        static string Short(string s)
        {
            s = s.Replace("\n", " / ");
            return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
        }

        static JObject Issue(string kind, Text t, Rect ink, Rect box, Image boxImage, string how) => new JObject
        {
            ["kind"] = kind,
            ["text"] = Short(t.text),
            ["path"] = PathOf(t.transform),
            ["box_path"] = boxImage != null ? PathOf(boxImage.transform) : "(screen)",
            ["ink"] = Px(ink),
            ["box"] = Px(box),
            ["how"] = how,
            ["size"] = t.resizeTextForBestFit ? t.cachedTextGenerator.fontSizeUsedForBestFit : t.fontSize,
        };

        /// <summary>x0, y0, x1, y1 in screen pixels from the top left.</summary>
        static JArray Px(Rect r) => new JArray(Mathf.RoundToInt(r.xMin), Mathf.RoundToInt(Screen.height - r.yMax),
                                               Mathf.RoundToInt(r.xMax), Mathf.RoundToInt(Screen.height - r.yMin));

        static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (var p = t; p != null; p = p.parent) parts.Add(p.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>Which sides `ink` goes past `box` on, and by how much; null when it is inside.</summary>
        static string Past(Rect ink, Rect box)
        {
            var sides = new List<string>();
            if (ink.xMin < box.xMin - Slack) sides.Add($"left {box.xMin - ink.xMin:0}");
            if (ink.xMax > box.xMax + Slack) sides.Add($"right {ink.xMax - box.xMax:0}");
            if (ink.yMax > box.yMax + Slack) sides.Add($"top {ink.yMax - box.yMax:0}");
            if (ink.yMin < box.yMin - Slack) sides.Add($"bottom {box.yMin - ink.yMin:0}");
            return sides.Count == 0 ? null : string.Join(", ", sides) + " px";
        }

        static Rect Clip(Rect a, Rect b) => Rect.MinMaxRect(Mathf.Max(a.xMin, b.xMin), Mathf.Max(a.yMin, b.yMin),
                                                             Mathf.Min(a.xMax, b.xMax), Mathf.Min(a.yMax, b.yMax));

        /// <summary>Drawn: on, with words, not faded out, not clipped away by a mask.</summary>
        static bool Showing(Text t)
        {
            if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.font == null) return false;
            var c = t.canvas;
            if (c == null || !c.enabled) return false;
            if (t.canvasRenderer.cull) return false;
            return t.color.a * t.canvasRenderer.GetAlpha() * GroupAlpha(t.transform) > 0.3f;
        }

        static float GroupAlpha(Transform t)
        {
            float a = 1;
            for (var p = t; p != null; p = p.parent)
            {
                var g = p.GetComponent<CanvasGroup>();
                if (g != null && g.enabled)
                {
                    a *= g.alpha;
                    if (g.ignoreParentGroups) break;
                }
            }
            return a;
        }

        /// <summary>The camera the text is seen through: none for a screen overlay; for a canvas in the world, the last
        /// camera on that sees where it is. False when no camera sees it.</summary>
        static bool CameraFor(Text t, out Camera cam)
        {
            cam = null;
            var root = t.canvas.rootCanvas;
            if (root.renderMode == RenderMode.ScreenSpaceOverlay) return true;
            if (root.renderMode == RenderMode.ScreenSpaceCamera) { cam = root.worldCamera; return cam != null && cam.isActiveAndEnabled; }
            foreach (var c in Camera.allCameras)
            {
                if ((c.cullingMask & (1 << t.gameObject.layer)) == 0) continue;
                var v = c.WorldToViewportPoint(t.transform.position);
                if (v.z <= c.nearClipPlane || v.z >= c.farClipPlane || v.x < -0.1f || v.x > 1.1f || v.y < -0.1f || v.y > 1.1f) continue;
                if (cam == null || c.depth > cam.depth) cam = c;
            }
            return cam != null;
        }

        /// <summary>The glyphs the text drew, on the screen.</summary>
        static bool Ink(Text t, Camera cam, out Rect r)
        {
            r = default;
            var verts = t.cachedTextGenerator.verts;
            float ppu = t.pixelsPerUnit;
            if (verts == null || verts.Count < 4 || ppu <= 0) return false;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i + 3 < verts.Count; i += 4)
            {
                Vector3 a = verts[i].position, c = verts[i + 2].position;
                if (Mathf.Abs(a.x - c.x) < 0.01f || Mathf.Abs(a.y - c.y) < 0.01f) continue;   // a space, the end
                for (int k = 0; k < 4; k++)
                {
                    var p = verts[i + k].position;
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                    y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
            }
            if (x0 > x1) return false;
            r = ScreenRect(t.rectTransform, cam, Rect.MinMaxRect(x0 / ppu, y0 / ppu, x1 / ppu, y1 / ppu));
            return true;
        }

        /// <summary>A rect in `rt`'s own space, on the screen (its corners' bounds).</summary>
        static Rect ScreenRect(RectTransform rt, Camera cam, Rect local)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                var q = new Vector3(k < 2 ? local.xMin : local.xMax, k % 2 == 0 ? local.yMin : local.yMax);
                Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(q));
                x0 = Mathf.Min(x0, s.x); x1 = Mathf.Max(x1, s.x);
                y0 = Mathf.Min(y0, s.y); y1 = Mathf.Max(y1, s.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>The picture the text sits on: of the text's parents, and of what each draws before it, the nearest
        /// Image that shows and is under the middle of its ink.</summary>
        static Image BoxOf(Text t, Rect ink, Camera cam)
        {
            var mid = ink.center;
            for (var node = t.transform; node != null && node.parent != null; node = node.parent)
            {
                var parent = node.parent;
                for (int i = node.GetSiblingIndex() - 1; i >= 0; i--)
                {
                    var sib = parent.GetChild(i);
                    if (!sib.gameObject.activeInHierarchy) continue;
                    var img = sib.GetComponent<Image>();
                    if (!Backing(img)) continue;
                    var r = ScreenRect(img.rectTransform, cam, img.rectTransform.rect);
                    if (r.Contains(mid) && r.height >= 0.6f * ink.height && r.width >= 0.3f * ink.width) return img;
                }
                var own = parent.GetComponent<Image>();
                if (Backing(own)) return own;
                var cv = parent.GetComponent<Canvas>();
                if (cv != null && cv.isRootCanvas) break;
            }
            return null;
        }

        static bool Backing(Image img) =>
            img != null && img.enabled && img.color.a * img.canvasRenderer.GetAlpha() * GroupAlpha(img.transform) > 0.2f &&
            (img.sprite != null || img.color.a > 0.5f);

        /// <summary>The part of a sliced picture inside its frame (the border as the Image draws it), FrameShare of the
        /// border allowed; null for a picture without one, or where the frame is most of it (a round button).</summary>
        static Rect? Inner(Image img, Camera cam, Rect? clip)
        {
            var s = img.sprite;
            if (s == null || !img.hasBorder || (img.type != Image.Type.Sliced && img.type != Image.Type.Tiled)) return null;
            float ppu = img.pixelsPerUnit * Mathf.Max(0.01f, img.pixelsPerUnitMultiplier);
            Vector4 b = s.border / ppu;   // left, bottom, right, top in the image's own units
            var rect = img.rectTransform.rect;
            if (b.x + b.z > rect.width && b.x + b.z > 0) { float k = rect.width / (b.x + b.z); b.x *= k; b.z *= k; }
            if (b.y + b.w > rect.height && b.y + b.w > 0) { float k = rect.height / (b.y + b.w); b.y *= k; b.w *= k; }
            if (b.x + b.z > 0.6f * rect.width) b.x = b.z = 0;
            if (b.y + b.w > 0.6f * rect.height) b.y = b.w = 0;
            if (b == Vector4.zero) return null;
            var inner = Rect.MinMaxRect(rect.xMin + b.x * FrameShare, rect.yMin + b.y * FrameShare,
                                        rect.xMax - b.z * FrameShare, rect.yMax - b.w * FrameShare);
            var r = ScreenRect(img.rectTransform, cam, inner);
            return clip is Rect c ? Clip(r, c) : r;
        }

        /// <summary>The screen rect of the mask (RectMask2D, Mask) the text is shown through, if any.</summary>
        static Rect? MaskOf(Text t, Camera cam)
        {
            for (var p = t.transform.parent; p != null; p = p.parent)
            {
                if (p.GetComponent<RectMask2D>() is { } m2 && m2.enabled) return ScreenRect(m2.rectTransform, cam, m2.rectTransform.rect);
                if (p.GetComponent<Mask>() is { } m && m.enabled) return ScreenRect(m.rectTransform, cam, m.rectTransform.rect);
            }
            return null;
        }

        /// <summary>Full-screen pictures over the screen overlays that hide what is under them (a page's dimmer, a
        /// loading picture): the root canvas each is on and the picture.</summary>
        static List<(Canvas root, Transform at)> Covers(Rect screen)
        {
            var list = new List<(Canvas, Transform)>();
            foreach (var img in Object.FindObjectsByType<Image>(FindObjectsInactive.Exclude))
            {
                if (!img.isActiveAndEnabled || img.canvas == null || img.canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (img.color.a * img.canvasRenderer.GetAlpha() * GroupAlpha(img.transform) < 0.4f) continue;
                var r = ScreenRect(img.rectTransform, null, img.rectTransform.rect);
                if (r.xMin > screen.xMin + 4 || r.yMin > screen.yMin + 4 || r.xMax < screen.xMax - 4 || r.yMax < screen.yMax - 4) continue;
                list.Add((img.canvas.rootCanvas, img.transform));
            }
            return list;
        }

        /// <summary>Hidden: under a full-screen picture drawn after it (on an overlay sorted above, or later on its own),
        /// or, in the world, under any full-screen overlay or a later camera's full picture.</summary>
        static bool Covered(Text t, Camera cam, List<(Canvas root, Transform at)> covers)
        {
            var root = t.canvas.rootCanvas;
            if (cam != null)
            {
                if (covers.Count > 0) return true;
                foreach (var c in Camera.allCameras)
                    if (c != cam && c.depth > cam.depth && c.rect == new Rect(0, 0, 1, 1) &&
                        (c.clearFlags == CameraClearFlags.SolidColor || c.clearFlags == CameraClearFlags.Skybox)) return true;
                return false;
            }
            foreach (var (cRoot, at) in covers)
            {
                if (cRoot != root)
                {
                    if (cRoot.sortingOrder > root.sortingOrder) return true;
                    continue;
                }
                if (t.transform.IsChildOf(at)) continue;
                if (Later(at, t.transform)) return true;
            }
            return false;
        }

        /// <summary>Whether `a` is drawn after `b` on the same canvas (later in the hierarchy, depth first).</summary>
        static bool Later(Transform a, Transform b)
        {
            var pa = Chain(a);
            var pb = Chain(b);
            int n = Mathf.Min(pa.Count, pb.Count);
            for (int i = 0; i < n; i++)
                if (pa[i] != pb[i]) return pa[i] > pb[i];
            return pa.Count > pb.Count;
        }

        static List<int> Chain(Transform t)
        {
            var l = new List<int>();
            for (var p = t; p != null; p = p.parent) l.Add(p.GetSiblingIndex());
            l.Reverse();
            return l;
        }
    }
}
