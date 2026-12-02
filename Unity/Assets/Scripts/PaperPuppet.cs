using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BianHe
{
    /// <summary>
    /// One paper figure (纸片关节动, 2026-11-26): the drawing cut into pieces on joints (WhiteModel/char_puppet.py), facing
    /// the camera. The head turns at the neck, each arm at its shoulder and its hand at the wrist; the torso is above the
    /// hips; the skirt (or trousers) below them is a mesh bent every frame; the two feet are under its hem.
    /// Walking: the body sways side to side, the feet step forward and back, the hem swings after them. The arms go one
    /// forward and one back, never across the front of the body: the far arm (the drawing's right) lies between two
    /// layers of the body, the whole torso and skirt behind it and the same in front of it with an opening where it is
    /// drawn, so swung back it goes under the body; the near arm swings back and only a little forward. Sitting:
    /// sideways and facing the viewer, bent at the hips and knees, the thighs toward the table. Poses change 12 times a
    /// second (一拍二).
    /// The pieces are Resources/Characters/&lt;id&gt;/&lt;piece&gt;.png; the joints are Resources/Characters/&lt;id&gt;/puppet.json.
    /// </summary>
    public class PaperPuppet
    {
        public const float Fps = 12f;
        const int Cols = 12, Rows = 18;

        /// <summary>Everything that moves, for one frame (angles in degrees, steps and lifts in drawing pixels).</summary>
        public struct Pose
        {
            public float Sway, Bob, Lean, Head, ArmL, ArmR, HandL, HandR, Hem, StepL, StepR, LiftL, LiftR, Sit, Breath;
            public float ForeL, ForeR;   // the forearms, bent at the elbow (a figure with fore_l / fore_r pieces)
            public bool ForeFront;       // the far forearm and hand over everything (eating: the hand may cover the mouth)
        }

        class Figure
        {
            public JObject J;
            public float M, HipX, HipY, KneeD, HemD, Reach = 1f;
            public Vector2 Foot;
            public readonly Dictionary<string, Sprite> Sprites = new();
            public Texture2D SkirtTex, SkirtFrontTex;
        }

        static readonly Dictionary<string, Figure> Figures = new();

        public Transform Root, Hip, Torso, TorsoFront, Head, ArmL, ArmR, HandL, HandR, FootL, FootR, Shadow, Holding;
        public Transform ForeL, ForeR;   // null: that arm has no elbow
        Figure fig;
        Mesh skirt;
        Vector2[] rest;
        Vector3[] now;
        Vector2 footL, footR;
        Vector3 hipOffset;
        (SpriteRenderer r, int normal, int front)[] frontOrders;   // pieces drawn in front of the body while eating
        bool frontNow;

        static Vector2 Joint(Figure f, string k) => new((float)f.J["pieces"][k]["pivot"][0], (float)f.J["pieces"][k]["pivot"][1]);

        static Figure Load(string id)
        {
            if (Figures.TryGetValue(id, out var f) && f.SkirtTex) return f;
            var text = Resources.Load<TextAsset>($"Characters/{id}/puppet");
            if (text == null) { Debug.LogError($"PaperPuppet: no Resources/Characters/{id}/puppet.json"); return null; }
            f = new Figure { J = JObject.Parse(text.text) };
            f.M = (float)f.J["metres_per_px"];
            var t = Joint(f, "torso");
            f.HipX = t.x;
            f.HipY = t.y;
            f.KneeD = (float)f.J["knee"] - f.HipY;
            f.HemD = (float)f.J["hem"] - f.HipY;
            f.Reach = (float?)f.J["reach"] ?? 1f;                       // how far the far arm goes toward the table, sitting
            f.Foot = new Vector2((float)f.J["foot"][0], (float)f.J["foot"][1]);
            foreach (var kv in (JObject)f.J["pieces"])
            {
                var tex = Resources.Load<Texture2D>($"Characters/{id}/{kv.Key}");
                var box = kv.Value["box"];
                float bx = (float)box[0], by = (float)box[1];
                var j = Joint(f, kv.Key);
                var pivot = new Vector2((j.x - bx) / tex.width, 1f - (j.y - by) / tex.height);
                f.Sprites[kv.Key] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, 1f / f.M, 0, SpriteMeshType.FullRect);
                if (kv.Key == "skirt") f.SkirtTex = tex;
                if (kv.Key == "skirt_front") f.SkirtFrontTex = tex;
            }
            Figures[id] = f;
            return f;
        }

        static Material figureMaterial;
        static bool figureMaterialTried;

        /// <summary>The pieces' material: drawn as sprites are, and casting the sun's shadow of their cut-out shapes
        /// (Resources/Shaders/PaperFigure; the user, 2026-11-30: "人物也要有影子"); null in a copy without the shader, where
        /// the pieces keep the default sprite material and only the round shadow at the feet.</summary>
        static Material FigureMaterial
        {
            get
            {
                if (!figureMaterialTried)
                {
                    figureMaterialTried = true;
                    var sh = Resources.Load<Shader>("Shaders/PaperFigure");
                    if (sh) figureMaterial = new Material(sh) { name = "PaperFigure" };
                }
                return figureMaterial;
            }
        }

        /// <summary>A piece drawn with the figure material, casting the sun's shadow (not taking any).</summary>
        static void Casts(Renderer r, Material m)
        {
            if (!FigureMaterial) return;
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = false;
        }

        /// <summary>A figure of the look `id` under `parent`, its round shadow beside it (not part of the card).</summary>
        public static PaperPuppet Make(string id, string name, Transform parent, Sprite shadow)
        {
            var f = Load(id);
            if (f == null) return null;
            var p = new PaperPuppet { fig = f };
            Vector3 Rel(Vector2 a, Vector2 b) => new((a.x - b.x) * f.M, (b.y - a.y) * f.M, 0f);
            p.Root = new GameObject(name).transform;
            p.Root.SetParent(parent, false);
            p.Root.gameObject.AddComponent<SortingGroup>();   // its pieces sort among themselves; the figure sorts as one, at its feet
            p.Hip = new GameObject("hip").transform;
            p.Hip.SetParent(p.Root, false);
            p.hipOffset = Rel(Joint(f, "torso"), f.Foot);
            Material spriteMat = null;
            var front = new List<(SpriteRenderer, int, int)>();
            Transform Piece(string k, Transform under, Vector2 underJoint)
            {
                var t = new GameObject(k).transform;
                t.SetParent(under, false);
                t.localPosition = Rel(Joint(f, k), underJoint);
                var sr = t.gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = f.Sprites[k];
                sr.sortingOrder = (int)f.J["pieces"][k]["order"];
                if (f.J["pieces"][k]["order_front"] is { } up) front.Add((sr, sr.sortingOrder, (int)up));
                spriteMat ??= FigureMaterial ? FigureMaterial : sr.sharedMaterial;
                Casts(sr, spriteMat);
                return t;
            }
            p.Torso = Piece("torso", p.Hip, Joint(f, "torso"));
            if (f.Sprites.ContainsKey("torso_front")) p.TorsoFront = Piece("torso_front", p.Torso, Joint(f, "torso"));
            p.Head = Piece("head", p.Torso, Joint(f, "torso"));
            p.ArmL = Piece("arm_l", p.Torso, Joint(f, "torso"));
            p.ArmR = Piece("arm_r", p.Torso, Joint(f, "torso"));
            p.HandL = Piece("hand_l", p.ArmL, Joint(f, "arm_l"));    // behind its sleeve, the cuff over the wrist
            if (f.Sprites.ContainsKey("fore_r"))
            {   // the far arm with an elbow (Unity/Tools/puppet_far_hand.py): the forearm on the upper arm, the hand on it
                p.ForeR = Piece("fore_r", p.ArmR, Joint(f, "arm_r"));
                p.HandR = Piece("hand_r", p.ForeR, Joint(f, "fore_r"));
            }
            else p.HandR = Piece("hand_r", p.ArmR, Joint(f, "arm_r"));
            p.FootL = Piece("foot_l", p.Hip, Joint(f, "torso"));
            p.FootR = Piece("foot_r", p.Hip, Joint(f, "torso"));
            p.frontOrders = front.ToArray();
            p.footL = Joint(f, "foot_l") - Joint(f, "torso");
            p.footR = Joint(f, "foot_r") - Joint(f, "torso");
            // the skirt: a grid over its picture, bent every frame
            var sk = new GameObject("skirt");
            sk.transform.SetParent(p.Hip, false);
            var skBox = f.J["pieces"]["skirt"]["box"];
            float sbx = (float)skBox[0], sby = (float)skBox[1], sbw = (float)skBox[2], sbh = (float)skBox[3];
            p.rest = new Vector2[(Cols + 1) * (Rows + 1)];
            p.now = new Vector3[p.rest.Length];
            var uv = new Vector2[p.rest.Length];
            for (int r = 0; r <= Rows; r++)
                for (int c = 0; c <= Cols; c++)
                {
                    int i = r * (Cols + 1) + c;
                    p.rest[i] = new Vector2(sbx + sbw * c / Cols - f.HipX, sby + sbh * r / Rows - f.HipY);
                    uv[i] = new Vector2((float)c / Cols, 1f - (float)r / Rows);
                }
            var tris = new List<int>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int a = r * (Cols + 1) + c, b = a + 1, d = a + Cols + 1, e = d + 1;
                    tris.AddRange(new[] { a, d, b, b, d, e });
                }
            p.skirt = new Mesh { name = name + "_skirt" };
            p.skirt.MarkDynamic();
            p.skirt.vertices = p.rest.Select(v => new Vector3(v.x * f.M, -v.y * f.M, 0f)).ToArray();
            p.skirt.uv = uv;
            p.skirt.triangles = tris.ToArray();
            void SkirtLayer(string key, Texture2D tex)
            {
                var go = key == "skirt" ? sk : new GameObject(key);
                if (go != sk) go.transform.SetParent(p.Hip, false);
                go.AddComponent<MeshFilter>().sharedMesh = p.skirt;   // the front layer bends with the same mesh
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = new Material(spriteMat) { mainTexture = tex };
                mr.sortingOrder = (int)f.J["pieces"][key]["order"];
                mr.receiveShadows = false;
                mr.shadowCastingMode = FigureMaterial ? ShadowCastingMode.On : ShadowCastingMode.Off;   // (the skirt's shape in the figure's shadow)
            }
            SkirtLayer("skirt", f.SkirtTex);
            if (f.SkirtFrontTex) SkirtLayer("skirt_front", f.SkirtFrontTex);
            // what it carries (a dish), by its near hand
            p.Holding = new GameObject("holding").transform;
            p.Holding.SetParent(p.ArmL, false);
            var held = p.Holding.gameObject.AddComponent<SpriteRenderer>();
            held.sortingOrder = 35;
            Casts(held, spriteMat);
            p.Holding.gameObject.SetActive(false);
            var sh = new GameObject(name + "_shadow").AddComponent<SpriteRenderer>();
            sh.sprite = shadow;
            sh.color = new Color(0.3f, 0.18f, 0.14f, 0.45f);   // (soft and warm, as the 淡彩 scene's shade)
            sh.sortingOrder = -100;                                          // under every figure
            sh.transform.SetParent(parent, false);
            p.Shadow = sh.transform;
            return p;
        }

        /// <summary>A dish held in the near hand, `width` metres across; null puts it down.</summary>
        public void Hold(Sprite s, float width = 0.26f)
        {
            var sr = Holding.GetComponent<SpriteRenderer>();
            sr.sprite = s;
            if (s == null) { Holding.gameObject.SetActive(false); return; }
            Holding.localScale = Vector3.one * (width / s.bounds.size.x);
            // at the hand, a little above it and out to the side (the near arm hangs from its shoulder)
            var hand = HandL.localPosition;
            Holding.localPosition = new Vector3(hand.x - 0.02f, hand.y + 0.05f, 0f);
            Holding.gameObject.SetActive(true);
        }

        public void Show(bool on)
        {
            if (Root.gameObject.activeSelf != on) Root.gameObject.SetActive(on);
            if (Shadow.gameObject.activeSelf != on) Shadow.gameObject.SetActive(on);
        }

        public void Destroy()
        {
            if (Root) Object.Destroy(Root.gameObject);
            if (Shadow) Object.Destroy(Shadow.gameObject);
        }

        public Vector3 Position => Root.position;

        /// <summary>The card stands upright, turned to the camera, and is drawn taller by 1 / cos(the camera's pitch), so that
        /// it looks on screen just as one lying in the picture's plane would; but it stands where the figure stands, so
        /// that a figure in front of a wall stays in front of it from its feet to its head (a card lying in the picture's
        /// plane leans back into the scene, 0.75 m at a 1.5 m figure's head, into the wall behind).</summary>
        static (Quaternion turn, float stretch) Upright(Quaternion view) =>
            (Quaternion.Euler(0f, view.eulerAngles.y, 0f), 1f / Mathf.Cos(view.eulerAngles.x * Mathf.Deg2Rad));

        /// <summary>The feet that put its hip on a seat (thighs on the seat's top).</summary>
        public Vector3 SeatedFeet(Vector3 seat, Quaternion view)
        {
            var (turn, stretch) = Upright(view);
            return seat + Vector3.up * 0.1f - turn * new Vector3(hipOffset.x, hipOffset.y * stretch, 0f);
        }

        /// <summary>Puts it at its feet, mirrored or not (the drawing looks to the screen's right), posed, upright. pull: metres
        /// toward the camera for the card alone, so that a seated figure stays in front of its own stool; the figure still
        /// sorts among the others from where it really is.</summary>
        public void Put(Vector3 feet, bool mirror, Pose q, float shadowY, Quaternion view, float shadowScale = 1f, float pull = 0f)
        {
            var (turn, stretch) = Upright(view);
            Root.SetPositionAndRotation(feet, turn);
            Root.localScale = new Vector3(mirror ? -1f : 1f, stretch, 1f);
            Hip.localPosition = hipOffset + new Vector3(q.Sway, q.Bob, -pull);
            Torso.localRotation = Quaternion.Euler(0, 0, q.Lean);
            Torso.localScale = new Vector3(1f, 1f - 0.012f * q.Breath, 1f);
            Head.localRotation = Quaternion.Euler(0, 0, q.Head);
            ArmL.localRotation = Quaternion.Euler(0, 0, q.ArmL);
            float reach = Mathf.Lerp(1f, fig.Reach, Mathf.Clamp01(q.Sit));
            ArmR.localRotation = Quaternion.Euler(0, 0, q.ArmR * reach);
            HandL.localRotation = Quaternion.Euler(0, 0, q.HandL);
            HandR.localRotation = Quaternion.Euler(0, 0, q.HandR * reach);
            if (ForeR) ForeR.localRotation = Quaternion.Euler(0, 0, q.ForeR);
            if (ForeL) ForeL.localRotation = Quaternion.Euler(0, 0, q.ForeL);
            if (q.ForeFront != frontNow && frontOrders != null)
            {   // eating: the far forearm and its hand come round in front of the body (the user, 2026-12-01: "前半截小臂
                // 部分在吃饭的时候可以在身前"), the upper arm staying behind it
                frontNow = q.ForeFront;
                foreach (var (r, normal, up) in frontOrders) r.sortingOrder = frontNow ? up : normal;
            }
            for (int i = 0; i < rest.Length; i++)
            {
                var b = Bend(rest[i], q, false);
                now[i] = new Vector3(b.x * fig.M, -b.y * fig.M, 0f);
            }
            skirt.vertices = now;
            skirt.RecalculateBounds();
            var fl = Bend(footL, q, true) + new Vector2(q.StepL, -q.LiftL);
            var fr = Bend(footR, q, true) + new Vector2(q.StepR, -q.LiftR);
            FootL.localPosition = new Vector3(fl.x * fig.M, -fl.y * fig.M, 0f);
            FootR.localPosition = new Vector3(fr.x * fig.M, -fr.y * fig.M, 0f);
            var right = view * Vector3.right;
            right.y = 0;
            right.Normalize();
            Shadow.SetPositionAndRotation(new Vector3(feet.x, shadowY + 0.003f, feet.z) + right * (q.Sit * fig.KneeD * 0.5f * fig.M * (mirror ? -1 : 1)),
                                          Quaternion.Euler(90f, view.eulerAngles.y, 0f));
            Shadow.localScale = new Vector3(0.44f, 0.28f, 1f) * shadowScale;
        }

        /// <summary>Where a point of the skirt (or an ankle) goes, in drawing pixels from the hip (v down). Walking: the hem
        /// swings after the body, the lower the more, and is pulled after each foot as it steps. Sitting (sideways, knees
        /// to +u): narrower (a robe seen from the side), bent over a long stretch at the knee (in its own frame first) and
        /// then at the hip, so that the thighs lie out toward the table, the shins hang and the lines curve.</summary>
        Vector2 Bend(Vector2 p, Pose q, bool ankle)
        {
            float u = p.x, d = p.y;
            float wn = Mathf.Clamp01(d / fig.HemD);
            if (!ankle)
            {
                u += q.Hem * Mathf.Pow(wn, 1.5f);
                float Near(Vector2 f) => Mathf.Clamp01(1f - Mathf.Abs(p.x - f.x) / 130f);
                u += (q.StepL * Near(footL) + q.StepR * Near(footR)) * 0.55f * wn * wn;
            }
            if (q.Sit <= 0f) return new Vector2(u, d);
            u *= Mathf.Lerp(1f, 0.55f, q.Sit);
            float th = q.Sit * Mathf.PI / 2f;
            float k = fig.KneeD;
            var v = new Vector2(u, d);
            v = Rot(v, new Vector2(0f, k), th * Smooth(k - 42f, k + 42f, d));
            v = Rot(v, Vector2.zero, -th * Smooth(-12f, 50f, d));
            return v;
        }

        static Vector2 Rot(Vector2 p, Vector2 c, float a)
        {
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            var r = p - c;
            return c + new Vector2(r.x * cs - r.y * sn, r.x * sn + r.y * cs);
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // ---------------------------------------------------------------- poses

        /// <summary>Animation time stepped to 12 a second: the poses of hand-made paper animation.</summary>
        public static float Stepped(float t) => Mathf.Floor(t * Fps) / Fps;

        public static Pose Idle(float t, float k)
        {
            t = Stepped(t);
            float b = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * (t + k) / 1.8f);
            return new Pose { Breath = b, Head = 2.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 3.6f), ArmL = -1.2f * b, ArmR = 1.2f * b,
                              Hem = 2.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 1.8f - 0.8f) };
        }

        const float StepT = 0.4f;   // (quicker steps for the quicker walk: strides stay about half a metre)

        /// <summary>A step with each foot per turn; the arms one forward one back, against the feet: the far arm (the
        /// drawing's right) forward, and back under the body; the near arm back, and only a little forward, never across
        /// the front of the body.</summary>
        public static Pose Walk(float t)
        {
            t = Stepped(t);
            float ph = 2 * Mathf.PI * t / (2 * StepT);
            float s = Mathf.Sin(ph), c = Mathf.Cos(ph);
            return new Pose
            {
                Sway = 0.012f * s, Bob = 0.004f * Mathf.Abs(c), Lean = 2f * s, Head = -1.2f * s,
                ArmL = s > 0 ? -9f * s : -2.5f * s, ArmR = s > 0 ? 11f * s : 9f * s,
                HandL = -4f * Mathf.Sin(ph - 0.7f), HandR = 3f * Mathf.Sin(ph - 0.7f),
                Hem = 14f * Mathf.Sin(ph - 0.9f),
                StepL = 26f * s, StepR = -26f * s, LiftL = 7f * Mathf.Max(0f, c), LiftR = 7f * Mathf.Max(0f, -c),
            };
        }

        /// <summary>Walking with a dish in the near hand, held out at the side; the far arm swings forward only.</summary>
        public static Pose Carry(float t)
        {
            var q = Walk(t);
            q.ArmL = -12f;
            q.HandL = 18f;
            q.Lean *= 0.5f;
            return q;
        }

        /// <summary>Sitting (sit 0…1 while sitting down or getting up), waiting for the food: breathing, a look round now and
        /// then; the hand on the table's side resting on its edge.</summary>
        public static Pose SitWait(float t, float k, float sit = 1f)
        {
            t = Stepped(t);
            float b = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * (t + k) / 1.8f);
            return new Pose { Sit = sit, Breath = b, Head = 3f * Mathf.Sin(2 * Mathf.PI * (t + k) / 3.4f),
                              ArmR = Mathf.Lerp(0f, 40f, sit), ArmL = Mathf.Lerp(0f, 5f, sit), HandR = Mathf.Lerp(0f, -10f, sit) };
        }

        /// <summary>Sitting and eating, every second and a half: a nod over the dish and, if the far arm has an elbow, its
        /// hand up to the mouth and down; the arms otherwise down at the sides (the user, 2026-12-01: "吃的时候手不用放在
        /// 上面了，只需要点头就行" (the hand had been up on the table); then, of a worker whose far hand came with a strip
        /// of the trousers on it, a clean copy of the near hand for it, an elbow, rounded, "可以吃饭").</summary>
        public static Pose Eat(float t, float k, float sit = 1f)
        {
            t = Stepped(t);
            float u = (t + k) % 1.5f;
            float nod = u < 0.55f ? Mathf.Sin(u / 0.55f * Mathf.PI) : 0f;
            float b = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * (t + k) / 1.8f);
            float lift = u < 0.8f ? Mathf.Sin(u / 0.8f * Mathf.PI) : 0f;   // the far hand up to the mouth and down
            return new Pose
            {
                Sit = sit, Breath = b, Head = -2f - 10f * nod, ArmR = Mathf.Lerp(0f, 5f, sit), ArmL = Mathf.Lerp(0f, 5f, sit),
                ForeR = -160f * lift * sit, ForeFront = sit > 0.5f, Hem = 1.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 1.8f),
            };
        }

        /// <summary>Putting a dish down on a table (the figure turned so that its near arm, with the dish, is on the table's
        /// side): a little bow, the arm reaching out to the side, never across the body.</summary>
        public static Pose Serve(float t, float u)
        {
            var q = Idle(t, 0f);
            q.Head = -8f * Mathf.Sin(u * Mathf.PI);
            q.ArmL = -12f - 18f * Mathf.Sin(u * Mathf.PI);
            q.HandL = 18f;
            return q;
        }
    }
}
