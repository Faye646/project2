using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BianHe.EditorTools
{
    /// <summary>
    /// The character samples (2026-11-26): one figure made three ways, in the 初始 shop of Level1 as the game camera
    /// sees it and in Level1's own light. "card": the drawing on a card that always faces the camera, with a round
    /// shadow (纸片人, as the design doc planned and GuestViews' stand-ins do). "flat" and "full": the 3D figure from
    /// WhiteModel/build_character.py, a puffed-up cut-out and one as deep as it is wide, drawn by WatercolorLit with
    /// the drawing as its colour (_UseBaseMap), the ink outline and cast shadows. Each time: four guests at the table
    /// (the far two face the camera, the near two turn their backs to it), one waiting at the door, one walking in.
    /// Pictures &lt;out&gt;/&lt;variant&gt;_&lt;framing&gt;.png, framings 店面 (all of it), 一桌 (the table), 门口 (the two standing).
    /// The art comes from WhiteModel/Characters/&lt;id&gt; (char_prep.py), copied to Assets/Art/Characters/&lt;id&gt;.
    /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.CharacterSample.Run -id shusheng -out dir
    /// </summary>
    public static class CharacterSample
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            string id = Arg("-id", "shusheng");
            string outDir = Arg("-out", "CharacterSample");
            int width = int.Parse(Arg("-width", "2400")), height = int.Parse(Arg("-height", "1600"));
            Directory.CreateDirectory(outDir);
            string artDir = $"Assets/Art/Characters/{id}";
            var meta = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText($"../WhiteModel/Characters/{id}/meta.json"));
            float metresPerPx = (float)meta["metres_per_px"];
            int cropW = (int)meta["crop"][2], bottom = (int)meta["bottom"];
            float cx = (float)meta["cx"];

            // the scene first: opening one unloads what nothing holds, the materials and sprites made below with it
            EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
            AssetDatabase.Refresh();
            // the card: the figure's height in metres, its foot point (between the feet, at the bottom) as the pivot
            var card = LoadSprite($"{artDir}/card.png", 1f / metresPerPx, new Vector2((cx + 0.5f) / cropW, 0f));
            var cardSit = LoadSprite($"{artDir}/card_sit.png", 1f / metresPerPx, new Vector2((cx + 0.5f) / cropW, 0f));
            var template = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Wood.mat");
            var mats = new Dictionary<string, Material>();
            foreach (var depth in new[] { "flat", "mid", "full" })
            {
                var m = new Material(template) { name = $"M_Char_{id}_{depth}" };
                m.SetTexture("_BaseMap", Atlas($"{artDir}/atlas_{depth}.png"));
                m.SetFloat("_UseBaseMap", 1f);
                m.SetFloat("_ShadeDepth", 0.55f);
                foreach (var off in new[] { "_UsePaint", "_Dappled", "_Gloss", "_Vivid", "_VertexTint", "_DetailAmount", "_BumpAmount", "_Highlight", "_Emission" })
                    m.SetFloat(off, 0f);
                m.SetColor("_OutlineColor", new Color(0.16f, 0.12f, 0.1f));
                m.SetFloat("_OutlineWidth", 1.8f);
                mats[depth] = m;
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Models/Characters/SM_Char_{id}.fbx");

            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            var view = Quaternion.Euler(rig ? rig.pitch : 30f, rig ? rig.yaw : -45f, 0f);
            var paper = rig ? rig.GetComponent<Camera>().backgroundColor : new Color(0.957f, 0.925f, 0.851f);
            Transform level = null;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == "Level1") level = root.transform;
                else if (root.GetComponent<Light>() == null) root.SetActive(false);   // the sun stays, with ShadeLight
            }
            Shader.SetGlobalFloat("_PlainToon", 0f);
            var all = level.GetComponentsInChildren<Transform>(true);
            Transform Named(string n) => all.FirstOrDefault(t => t.name == n);
            Bounds Box(Transform t)
            {
                var b = new Bounds(t.position, Vector3.zero);
                bool first = true;
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                {
                    if (first) { b = r.bounds; first = false; }
                    else b.Encapsulate(r.bounds);
                }
                return b;
            }
            var table = Named("D_Table_1");
            var stools = Enumerable.Range(1, 4).Select(k => Named($"D_Stool_1_{k}") ?? Named($"D_Stool_{k}")).Where(t => t).ToList();
            var queue = all.Where(t => t.name.StartsWith("Spot_Queue_")).OrderBy(t => t.name).ToList();
            var tb = Box(table);
            var tableMid = new Vector3(tb.center.x, tb.min.y, tb.center.z);
            float floor = tb.min.y;
            var camFwd = view * Vector3.forward;
            var toCam = new Vector3(-camFwd.x, 0, -camFwd.z).normalized;
            var door = queue.Count > 0 ? queue[0].position : tableMid - toCam * 3f;
            var walkIn = (new Vector3(tableMid.x, 0, tableMid.z) - new Vector3(door.x, 0, door.z)).normalized;
            var walkAt = tableMid - walkIn * 1.35f;
            walkAt.y = floor;
            var waitFace = Quaternion.Euler(0, 30, 0) * toCam;
            Debug.Log($"[CharSample] table {tableMid}, stools {stools.Count}, door {door}, walk at {walkAt}, view {view.eulerAngles}");

            var camGo = new GameObject("SampleCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = paper;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 80f;
            camGo.transform.rotation = view;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;

            foreach (var variant in new[] { "card", "flat", "mid", "full" })
            {
                var holder = new GameObject("Sample_" + variant);
                var people = new List<GameObject>();
                GameObject Put(string pose, Vector3 at, Vector3 face)
                {
                    face.y = 0;
                    face.Normalize();
                    GameObject go;
                    if (variant == "card")
                    {
                        go = new GameObject($"card_{pose}");
                        var sr = go.AddComponent<SpriteRenderer>();
                        sr.sprite = pose == "sit" ? cardSit : card;
                        go.transform.SetPositionAndRotation(at, view);   // faces the camera, as GuestViews' cards
                        var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                        sh.sprite = Blob();
                        sh.color = new Color(0.2f, 0.12f, 0.13f, 0.6f);
                        sh.sortingOrder = -1;
                        sh.transform.SetParent(go.transform, false);
                        sh.transform.SetPositionAndRotation(at + Vector3.up * 0.003f, Quaternion.Euler(90f, view.eulerAngles.y, 0f));
                        sh.transform.localScale = pose == "sit" ? new Vector3(0.36f, 0.24f, 1f) : new Vector3(0.44f, 0.28f, 1f);
                    }
                    else
                    {
                        var inst = UnityEngine.Object.Instantiate(model);
                        var child = inst.GetComponentsInChildren<Transform>(true).First(t => t.name == $"{id}_{variant}_{pose}");
                        var rest = child.rotation;
                        child.SetParent(null, true);
                        UnityEngine.Object.DestroyImmediate(inst);
                        child.SetPositionAndRotation(at, Quaternion.LookRotation(-face) * rest);
                        var r = child.GetComponent<MeshRenderer>();
                        r.sharedMaterial = mats[variant];
                        r.shadowCastingMode = ShadowCastingMode.On;
                        r.receiveShadows = true;
                        go = child.gameObject;
                    }
                    go.transform.SetParent(holder.transform, true);
                    people.Add(go);
                    return go;
                }
                var seated = new List<GameObject>();
                foreach (var s in stools)
                {
                    var b = Box(s);
                    var seat = new Vector3(b.center.x, b.max.y, b.center.z);
                    var face = tableMid - seat;
                    face.y = 0;
                    face.Normalize();
                    seated.Add(Put("sit", variant == "card" ? seat : seat - face * 0.05f, face));
                }
                var waiting = Put("stand", door, waitFace);
                var walking = Put("walk", walkAt, walkIn);

                IEnumerable<Renderer> R(params GameObject[] gs) => gs.SelectMany(g => g.GetComponentsInChildren<Renderer>());
                var tableParts = new[] { table.gameObject }.Concat(stools.Select(s => s.gameObject)).ToArray();
                // at the game's own zooms: 常用 about as the shop opens, 最近 as close as the player can pinch
                // (CameraRig.minSize), and 特写 closer than that, to see the drawing on them
                float closest = rig ? rig.minSize : 2.2f;
                Shoot(cam, rt, view, Path.Combine(outDir, $"{variant}_常用.png"),
                      R(tableParts).Concat(R(people.ToArray())), 4f, width, height);
                Shoot(cam, rt, view, Path.Combine(outDir, $"{variant}_最近.png"),
                      R(tableParts).Concat(R(seated.ToArray())), closest, width, height);
                Shoot(cam, rt, view, Path.Combine(outDir, $"{variant}_特写.png"),
                      R(tableParts).Concat(R(seated.ToArray())), 1.3f, width, height);
                Shoot(cam, rt, view, Path.Combine(outDir, $"{variant}_门口.png"), R(waiting, walking), closest, width, height);

                // 转身: three of it in a row on the floor in front of the table, turned to the camera, to its right and away
                foreach (var p in people) UnityEngine.Object.DestroyImmediate(p);
                people.Clear();
                var right = view * Vector3.right;
                right.y = 0;
                right.Normalize();
                var turned = new[] { toCam, right, -toCam }
                    .Select((face, k) => Put("stand", tableMid + toCam * 1.3f + right * (0.95f * (k - 1)), face)).ToArray();
                Shoot(cam, rt, view, Path.Combine(outDir, $"{variant}_转身.png"), R(turned), 1.3f, width, height);
                UnityEngine.Object.DestroyImmediate(holder);
            }
            cam.targetTexture = null;
            rt.Release();
        }

        /// <summary>Centres the renderers' boxes as the camera sees them, at that orthographic size, and saves a picture.</summary>
        static void Shoot(Camera cam, RenderTexture rt, Quaternion view, string file, IEnumerable<Renderer> frame, float size, int w, int h)
        {
            var inv = Quaternion.Inverse(view);
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var r in frame)
                for (int c = 0; c < 8; c++)
                {
                    var b = r.bounds;
                    var v = inv * new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                    lo = Vector3.Min(lo, v);
                    hi = Vector3.Max(hi, v);
                }
            var t = cam.transform;
            t.position = view * ((lo + hi) / 2) - t.forward * 30f;
            cam.orthographicSize = size;
            // the outline keeps about the same width on screen, as CameraRig does at that zoom
            Shader.SetGlobalFloat("_ToonOutlineScale", Mathf.Clamp(Mathf.Sqrt(8f / cam.orthographicSize) * 0.85f, 0.9f, 1.8f));
            cam.Render();   // twice: the first frame after the figures go in draws every card with one sprite's texture
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log($"[CharSample] {Path.GetFileName(file)} size {cam.orthographicSize:F2}");
        }

        internal static Texture2D Atlas(string path)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 4;
            imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        internal static Sprite LoadSprite(string path, float pixelsPerUnit, Vector2 pivot)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.alphaIsTransparency = false;   // char_prep.py has already run the colours on under the transparent pixels
            imp.mipmapEnabled = true;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.spritePixelsPerUnit = pixelsPerUnit;
            var s = new TextureImporterSettings();
            imp.ReadTextureSettings(s);
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            s.spriteMeshType = SpriteMeshType.FullRect;
            imp.SetTextureSettings(s);
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static Sprite blob;

        /// <summary>GuestViews' round shadow with a soft rim, 1 m across, white for tinting.</summary>
        internal static Sprite Blob()
        {
            if (blob) return blob;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude / (n / 2f);
                    float e = Mathf.Clamp01((r - 0.8f) / 0.2f);
                    px[y * n + x] = new Color(1f, 1f, 1f, 1f - e * e * (3f - 2f * e));
                }
            tex.SetPixels(px);
            tex.Apply();
            return blob = UnityEngine.Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }
    }
}
