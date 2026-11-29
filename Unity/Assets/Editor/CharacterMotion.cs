using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BianHe.EditorTools
{
    /// <summary>
    /// The paper-puppet sample (2026-11-26, second round), all paper, moving the way the user describes
    /// 桃源深处有人家's people (纸片的关节动): WhiteModel/char_puppet.py's pieces on joints, facing the camera.
    /// Walking: no hopping; the body sways from side to side, the two feet step forward and back under the hem, the
    /// hem swings after them a moment late, pulled along by each step (a mesh bent every frame), the arms sway a
    /// little. Sitting: sideways, facing the viewer (桃源's way), on whichever side of the table: bent at the hips
    /// and the knees, thighs toward the table, shins hanging, the hand on the table's side laid on it, eating.
    /// Poses change 12 times a second (一拍二), as hand-made paper animation does.
    /// One shot from the game camera at its closest zoom: a guest waits at the door, another walks in and sits down
    /// on a near stool, three more eat at the table. Frames &lt;out&gt;/frames/f_000.png …, at 12 a second.
    /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.CharacterMotion.Run -id shusheng -out dir
    /// </summary>
    public static class CharacterMotion
    {
        const float Fps = 12f;
        const int Cols = 12, Rows = 18;   // the skirt's mesh

        class Puppet
        {
            public Transform Root, Hip, Torso, Head, ArmL, ArmR, HandL, HandR, FootL, FootR, Shadow;
            public Mesh Skirt;
            public Vector2[] SkirtRest;          // drawing pixels from the hip, v down
            public Vector3[] SkirtNow;
            public Vector2 FootLRest, FootRRest; // the ankles, likewise
            public Vector3 HipOffset;            // from the feet to the hip, metres, in the card's plane
        }

        /// <summary>Everything that moves, for one frame.</summary>
        struct Pose
        {
            public float Sway, Bob, Lean, Head, ArmL, ArmR, HandL, HandR, Hem, StepL, StepR, LiftL, LiftR, Sit, Breath;
        }

        static float m, hipX, hipY, kneeD, hemD;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            string id = Arg("-id", "shusheng");
            string outDir = Arg("-out", "CharacterMotion");
            float seconds = float.Parse(Arg("-seconds", "9"));
            // -style now | story (淡彩: WatercolorLit's _Storybook, the figures a touch warmer) | plain (_PlainToon);
            // -still t: only the frame at t seconds, as <out>/still_<style>.png
            string style = Arg("-style", "now");
            float still = float.Parse(Arg("-still", "-1"));
            int width = int.Parse(Arg("-width", "1600")), height = int.Parse(Arg("-height", "900"));
            string frames = Path.Combine(outDir, "frames");
            Directory.CreateDirectory(frames);
            if (Array.IndexOf(args, "-still") < 0)
                foreach (var f in Directory.GetFiles(frames, "*.png")) File.Delete(f);

            EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
            AssetDatabase.Refresh();
            string artDir = $"Assets/Art/Characters/{id}";
            var pj = JObject.Parse(File.ReadAllText($"../WhiteModel/Characters/{id}/puppet/puppet.json"));
            m = (float)pj["metres_per_px"];
            Vector2 Joint(string k) => new Vector2((float)pj["pieces"][k]["pivot"][0], (float)pj["pieces"][k]["pivot"][1]);
            hipX = Joint("torso").x;
            hipY = Joint("torso").y;
            kneeD = (float)pj["knee"] - hipY;
            hemD = (float)pj["hem"] - hipY;
            var foot = new Vector2((float)pj["foot"][0], (float)pj["foot"][1]);
            var sprites = new Dictionary<string, Sprite>();
            foreach (var kv in (JObject)pj["pieces"])
            {
                var box = kv.Value["box"];
                float bx = (float)box[0], by = (float)box[1], bw = (float)box[2], bh = (float)box[3];
                var j = Joint(kv.Key);
                sprites[kv.Key] = CharacterSample.LoadSprite($"{artDir}/puppet/{kv.Key}.png", 1f / m,
                                                             new Vector2((j.x - bx) / bw, 1f - (j.y - by) / bh));
            }
            var skirtMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = sprites["skirt"].texture };
            skirtMat.color = Arg("-style", "now") == "story" ? new Color(1f, 0.965f, 0.92f) : Color.white;
            var skirtBox = pj["pieces"]["skirt"]["box"];

            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            var view = Quaternion.Euler(rig ? rig.pitch : 30f, rig ? rig.yaw : -45f, 0f);
            var paper = rig ? rig.GetComponent<Camera>().backgroundColor : new Color(0.957f, 0.925f, 0.851f);
            Transform level = null;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == "Level1") level = root.transform;
                else if (root.GetComponent<Light>() == null) root.SetActive(false);
            }
            Shader.SetGlobalFloat("_PlainToon", style == "plain" ? 1f : 0f);
            Shader.SetGlobalFloat("_Storybook", style == "story" ? 1f : 0f);
            var figureTint = style == "story" ? new Color(1f, 0.965f, 0.92f) : Color.white;
            var all = level.GetComponentsInChildren<Transform>(true);
            Transform Named(string n) => all.FirstOrDefault(t => t.name == n);
            Bounds Box(Transform t)
            {
                var rs = t.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                return b;
            }
            var tb = Box(Named("D_Table_1"));
            var tableMid = new Vector3(tb.center.x, tb.min.y, tb.center.z);
            float floor = tb.min.y;
            var stools = Enumerable.Range(1, 4).Select(k => Named($"D_Stool_1_{k}") ?? Named($"D_Stool_{k}")).Where(t => t)
                .Select(t => { var b = Box(t); return new Vector3(b.center.x, b.max.y, b.center.z); }).ToList();
            var queue = all.Where(t => t.name.StartsWith("Spot_Queue_")).OrderBy(t => t.name).Select(t => t.position).ToList();
            var camFwd = view * Vector3.forward;
            var toCam = new Vector3(-camFwd.x, 0, -camFwd.z).normalized;
            var right = view * Vector3.right;
            right.y = 0;
            right.Normalize();
            bool Near(Vector3 seat) => Vector3.Dot(seat - tableMid, toCam) > 0;
            var walkerSeat = stools.Where(Near).OrderBy(s => Vector3.Distance(s, queue[0])).First();
            var eatSeats = stools.Where(s => s != walkerSeat).ToList();

            var holder = new GameObject("MotionSample").transform;
            Puppet Make(string name)
            {
                Vector3 Rel(Vector2 a, Vector2 b) => new Vector3((a.x - b.x) * m, (b.y - a.y) * m, 0f);
                var p = new Puppet();
                p.Root = new GameObject(name).transform;
                p.Root.SetParent(holder, false);
                p.Root.gameObject.AddComponent<SortingGroup>();   // its pieces sort among themselves, the figure as one
                p.Hip = new GameObject("hip").transform;
                p.Hip.SetParent(p.Root, false);
                p.HipOffset = Rel(Joint("torso"), foot);
                Transform Piece(string k, Transform under, Vector2 underJoint)
                {
                    var t = new GameObject(k).transform;
                    t.SetParent(under, false);
                    t.localPosition = Rel(Joint(k), underJoint);
                    var sr = t.gameObject.AddComponent<SpriteRenderer>();
                    sr.sprite = sprites[k];
                    sr.sortingOrder = (int)pj["pieces"][k]["order"];
                    return t;
                }
                p.Torso = Piece("torso", p.Hip, Joint("torso"));
                p.Head = Piece("head", p.Torso, Joint("torso"));
                p.ArmL = Piece("arm_l", p.Torso, Joint("torso"));
                p.ArmR = Piece("arm_r", p.Torso, Joint("torso"));
                p.HandL = Piece("hand_l", p.ArmL, Joint("arm_l"));    // behind its sleeve, the cuff over the wrist
                p.HandR = Piece("hand_r", p.ArmR, Joint("arm_r"));
                p.FootL = Piece("foot_l", p.Hip, Joint("torso"));
                p.FootR = Piece("foot_r", p.Hip, Joint("torso"));
                p.FootLRest = Joint("foot_l") - Joint("torso");
                p.FootRRest = Joint("foot_r") - Joint("torso");
                // the skirt: a grid over its picture, bent every frame
                var sk = new GameObject("skirt");
                sk.transform.SetParent(p.Hip, false);
                float bx = (float)skirtBox[0], by = (float)skirtBox[1], bw = (float)skirtBox[2], bh = (float)skirtBox[3];
                p.SkirtRest = new Vector2[(Cols + 1) * (Rows + 1)];
                p.SkirtNow = new Vector3[p.SkirtRest.Length];
                var uv = new Vector2[p.SkirtRest.Length];
                for (int r = 0; r <= Rows; r++)
                    for (int c = 0; c <= Cols; c++)
                    {
                        int i = r * (Cols + 1) + c;
                        float px = bx + bw * c / Cols, py = by + bh * r / Rows;
                        p.SkirtRest[i] = new Vector2(px - hipX, py - hipY);
                        uv[i] = new Vector2((float)c / Cols, 1f - (float)r / Rows);
                    }
                var tris = new List<int>();
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Cols; c++)
                    {
                        int a = r * (Cols + 1) + c, b = a + 1, d = a + Cols + 1, e = d + 1;
                        tris.AddRange(new[] { a, d, b, b, d, e });
                    }
                p.Skirt = new Mesh { name = name + "_skirt" };
                p.Skirt.MarkDynamic();
                p.Skirt.vertices = p.SkirtRest.Select(v => new Vector3(v.x * m, -v.y * m, 0f)).ToArray();
                p.Skirt.uv = uv;
                p.Skirt.triangles = tris.ToArray();
                sk.AddComponent<MeshFilter>().sharedMesh = p.Skirt;
                var mr = sk.AddComponent<MeshRenderer>();
                mr.sharedMaterial = skirtMat;
                mr.sortingOrder = (int)pj["pieces"]["skirt"]["order"];
                mr.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var spr in p.Root.GetComponentsInChildren<SpriteRenderer>()) spr.color = figureTint;
                var sh = new GameObject(name + "_shadow").AddComponent<SpriteRenderer>();
                sh.sprite = CharacterSample.Blob();
                sh.color = new Color(0.2f, 0.12f, 0.13f, 0.6f);
                sh.sortingOrder = -100;
                sh.transform.SetParent(holder, false);
                sh.transform.rotation = Quaternion.Euler(90f, view.eulerAngles.y, 0f);
                p.Shadow = sh.transform;
                return p;
            }

            // a puppet put at its feet, mirrored or not, posed
            // pull: metres toward the camera along its view, which moves nothing on the (orthographic) screen but keeps
            // a seated figure in front of its own stool, where the two would cut into each other
            void Put(Puppet p, Vector3 feet, bool mirror, Pose q, float shadowY, float shadowScale = 1f, float pull = 0f)
            {
                p.Root.SetPositionAndRotation(feet - camFwd * pull, view);
                p.Root.localScale = new Vector3(mirror ? -1f : 1f, 1f, 1f);
                p.Hip.localPosition = p.HipOffset + new Vector3(q.Sway, q.Bob, 0f);
                p.Torso.localRotation = Quaternion.Euler(0, 0, q.Lean);
                p.Torso.localScale = new Vector3(1f, 1f - 0.012f * q.Breath, 1f);
                p.Head.localRotation = Quaternion.Euler(0, 0, q.Head);
                p.ArmL.localRotation = Quaternion.Euler(0, 0, q.ArmL);
                p.ArmR.localRotation = Quaternion.Euler(0, 0, q.ArmR);
                p.HandL.localRotation = Quaternion.Euler(0, 0, q.HandL);
                p.HandR.localRotation = Quaternion.Euler(0, 0, q.HandR);
                for (int i = 0; i < p.SkirtRest.Length; i++)
                {
                    var b = Bend(p.SkirtRest[i], q, p);
                    p.SkirtNow[i] = new Vector3(b.x * m, -b.y * m, 0f);
                }
                p.Skirt.vertices = p.SkirtNow;
                p.Skirt.RecalculateBounds();
                var fl = Bend(p.FootLRest, q, p, true) + new Vector2(q.StepL, -q.LiftL);
                var fr = Bend(p.FootRRest, q, p, true) + new Vector2(q.StepR, -q.LiftR);
                p.FootL.localPosition = new Vector3(fl.x * m, -fl.y * m, 0f);
                p.FootR.localPosition = new Vector3(fr.x * m, -fr.y * m, 0f);
                p.Shadow.position = new Vector3(feet.x, shadowY + 0.003f, feet.z) + right * (q.Sit * kneeD * 0.5f * m * (mirror ? -1 : 1));
                p.Shadow.localScale = new Vector3(0.44f, 0.28f, 1f) * shadowScale;
            }
            Vector3 SeatedFeet(Puppet p, Vector3 seat) => seat + Vector3.up * 0.1f - view * p.HipOffset;
            bool TableOnLeft(Vector3 at) => Vector3.Dot(tableMid - at, right) < 0;

            Pose Idle(float t, float k)
            {
                float b = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * (t + k) / 1.8f);
                return new Pose { Breath = b, Head = 2.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 3.6f), ArmL = 1.2f * b, ArmR = -1.2f * b,
                                  Hem = 2.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 1.8f - 0.8f) };
            }
            const float stepT = 0.55f;
            Pose Walk(float t)
            {
                float ph = 2 * Mathf.PI * t / (2 * stepT);           // one turn: a step with each foot
                float s = Mathf.Sin(ph), c = Mathf.Cos(ph);
                return new Pose
                {
                    Sway = 0.012f * s, Bob = 0.004f * Mathf.Abs(c), Lean = 2f * s, Head = -1.2f * s,
                    // one arm forward, the other back, each against its own foot (the left foot steps out as the right arm
                    // swings forward); the hands a moment behind
                    ArmL = -9f * s, ArmR = 9f * s, HandL = -4f * Mathf.Sin(ph - 0.7f), HandR = 4f * Mathf.Sin(ph - 0.7f),
                    Hem = 14f * Mathf.Sin(ph - 0.9f),                // swings after the body, a moment late
                    StepL = 26f * s, StepR = -26f * s, LiftL = 7f * Mathf.Max(0f, c), LiftR = 7f * Mathf.Max(0f, -c),
                };
            }
            Pose Eat(float t, float k, float sit = 1f)
            {
                float u = (t + k) % 2.0f;
                float nod = u < 0.6f ? Mathf.Sin(u / 0.6f * Mathf.PI) : 0f;      // eating: a nod now and then, the hands still
                float b = 0.5f - 0.5f * Mathf.Cos(2 * Mathf.PI * (t + k) / 1.8f);
                return new Pose
                {
                    Sit = sit, Breath = b, Head = -2f - 7f * nod, ArmR = Mathf.Lerp(0f, 68f, sit), ArmL = Mathf.Lerp(0f, 16f, sit),
                    HandR = Mathf.Lerp(0f, -20f, sit), Hem = 1.5f * Mathf.Sin(2 * Mathf.PI * (t + k) / 1.8f),
                };
            }

            var waiting = Make("waiting");
            var walker = Make("walker");
            var eaters = eatSeats.Select((s, i) => Make("eater" + i)).ToList();
            var waitAt = queue.Count > 1 ? queue[1] : queue[0] + right * 0.6f;
            var walkIn = tableMid - queue[0];
            walkIn.y = 0;
            walkIn.Normalize();
            var path = new List<Vector3> { queue[0], new Vector3((tableMid - walkIn * 1.35f).x, floor, (tableMid - walkIn * 1.35f).z) };
            var awayFromTable = walkerSeat - tableMid;
            awayFromTable.y = 0;
            path.Add(new Vector3(walkerSeat.x, floor, walkerSeat.z) + awayFromTable.normalized * 0.2f);
            var lens = new List<float> { 0f };
            for (int i = 1; i < path.Count; i++) lens.Add(lens[i - 1] + Vector3.Distance(Flat(path[i - 1]), Flat(path[i])));
            const float speed = 0.55f, sitDown = 0.6f;
            float walkEnd = lens[^1] / speed;

            var camGo = new GameObject("MotionCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = paper;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 80f;
            cam.orthographicSize = rig ? rig.minSize : 2.2f;
            var target = Vector3.Lerp(queue[0], tableMid, 0.55f) + Vector3.up * 0.5f;
            camGo.transform.SetPositionAndRotation(target - camFwd * 30f, view);
            Shader.SetGlobalFloat("_ToonOutlineScale", Mathf.Clamp(Mathf.Sqrt(8f / cam.orthographicSize) * 0.85f, 0.9f, 1.8f));
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;

            int n = Mathf.RoundToInt(seconds * Fps);
            if (still >= 0) n = 1;
            for (int f = 0; f < n; f++)
            {
                float t = still >= 0 ? still : f / Fps;
                Put(waiting, waitAt, false, Idle(t, 0f), waitAt.y);
                for (int i = 0; i < eaters.Count; i++)
                {
                    var seat = eatSeats[i];
                    Put(eaters[i], SeatedFeet(eaters[i], seat), TableOnLeft(seat), Eat(t, i * 0.9f), seat.y, 0.75f, Near(seat) ? 0.4f : 0.15f);
                }
                if (t < walkEnd)
                {
                    float d = t * speed;
                    int seg = 1;
                    while (seg < lens.Count - 1 && d > lens[seg]) seg++;
                    float s = Mathf.InverseLerp(lens[seg - 1], lens[seg], d);
                    var at = Vector3.Lerp(path[seg - 1], path[seg], s);
                    if (seg == 1)   // up the steps by the door: on the treads, not sinking into them
                        at.y = Mathf.Lerp(path[0].y, path[1].y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.4f, s)));
                    var dir = Flat(path[seg] - path[seg - 1]);
                    Put(walker, at, Vector3.Dot(dir, right) < 0, Walk(t), at.y);
                }
                else
                {
                    // sitting down: the hip moves onto the seat as the hips and knees bend, then eating
                    float u = Mathf.Clamp01((t - walkEnd) / sitDown);
                    float e = Mathf.SmoothStep(0f, 1f, u);
                    var standFeet = path[^1];
                    var seatFeet = SeatedFeet(walker, walkerSeat);
                    var feet = Vector3.Lerp(standFeet, seatFeet, e) + Vector3.up * 0.04f * Mathf.Sin(e * Mathf.PI);
                    var q = Eat(t, 0.4f, e);
                    Put(walker, feet, TableOnLeft(walkerSeat), q, Mathf.Lerp(floor, walkerSeat.y, e), Mathf.Lerp(1f, 0.75f, e), 0.4f * e);
                }

                if (f == 0) cam.Render();   // the first frame after the figures go in draws sprites with one texture
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(still >= 0 ? Path.Combine(outDir, $"still_{style}.png") : Path.Combine(frames, $"f_{f:000}.png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
            }
            cam.targetTexture = null;
            rt.Release();
            Debug.Log($"[CharMotion] {n} frames, walk {walkEnd:F1}s, eaters {eaters.Count}");
        }

        /// <summary>
        /// Where a point of the skirt (or an ankle) goes, in drawing pixels from the hip (v down). Walking: the hem
        /// swings after the body, the lower the more, and is pulled after each foot as it steps. Sitting (sideways,
        /// knees toward the table, which is the +u side): narrower (a robe seen from the side), bent at the knee in
        /// its own frame first, then at the hip, so that the thighs lie out toward the table and the shins hang.
        /// </summary>
        static Vector2 Bend(Vector2 p, Pose q, Puppet pp, bool ankle = false)
        {
            float u = p.x, d = p.y;
            float wn = Mathf.Clamp01(d / hemD);
            if (!ankle)
            {
                u += q.Hem * Mathf.Pow(wn, 1.5f);
                float Near(Vector2 f) => Mathf.Clamp01(1f - Mathf.Abs(p.x - f.x) / 130f);
                u += (q.StepL * Near(pp.FootLRest) + q.StepR * Near(pp.FootRRest)) * 0.55f * wn * wn;
            }
            if (q.Sit <= 0f) return new Vector2(u, d);
            u *= Mathf.Lerp(1f, 0.55f, q.Sit);
            float th = q.Sit * Mathf.PI / 2f;
            var v = new Vector2(u, d);
            // bent over a long stretch at each joint, so that the robe's lines curve round the knee and the lap
            v = Rot(v, new Vector2(0f, kneeD), th * Smooth(kneeD - 42f, kneeD + 42f, d));   // the knee, in the rest frame
            v = Rot(v, Vector2.zero, -th * Smooth(-12f, 50f, d));                          // then the hip
            return v;
        }

        static Vector2 Rot(Vector2 p, Vector2 c, float a)   // turned about c, in pixels with v down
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

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
