using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BianHe.EditorTools
{
    /// <summary>
    /// Where things are in a shop, for laying out who walks where (the stage video, 2026-11-26): the shop as the game
    /// camera sees it, zoomed out, and every named marker and piece of furniture with its place on that picture.
    /// &lt;out&gt;/survey_&lt;shop&gt;.png and survey_&lt;shop&gt;.txt (name, world centre, size, picture x y).
    /// shop 0 is Level1's own model (初始, stage 1_1), 1… Assets/Art/Models/SM_Shop&lt;n&gt;.fbx.
    /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShopSurvey.Run -shops 0,1 -out dir
    /// </summary>
    public static class ShopSurvey
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            var shops = Arg("-shops", "0,1").Split(',').Select(int.Parse).ToArray();
            string outDir = Arg("-out", "ShopSurvey");
            Directory.CreateDirectory(outDir);
            EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            var view = Quaternion.Euler(rig ? rig.pitch : 30f, rig ? rig.yaw : -45f, 0f);
            Transform level = null;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == "Level1") level = root.transform;
                else if (root.GetComponent<Light>() == null) root.SetActive(false);
            }
            Shader.SetGlobalFloat("_PlainToon", 1f);   // plain: the layout reads more easily
            var camGo = new GameObject("SurveyCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.white;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f;
            camGo.transform.rotation = view;
            const int W = 2400, H = 1600;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            foreach (var s in shops)
            {
                GameObject shopGo = null;
                Transform shop = level;
                if (s > 0)
                {
                    level.gameObject.SetActive(false);
                    shopGo = (GameObject)UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Models/SM_Shop{s}.fbx"));
                    shop = shopGo.transform;
                }
                else level.gameObject.SetActive(true);
                var rs = shop.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                var inv = Quaternion.Inverse(view);
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int c = 0; c < 8; c++)
                {
                    var v = inv * new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                    lo = Vector3.Min(lo, v);
                    hi = Vector3.Max(hi, v);
                }
                camGo.transform.position = view * ((lo + hi) / 2) - camGo.transform.forward * 50f;
                cam.orthographicSize = Mathf.Max((hi.y - lo.y) / 2, (hi.x - lo.x) / 2 / ((float)W / H)) * 1.05f;
                Shader.SetGlobalFloat("_ToonOutlineScale", 1f);
                cam.Render();
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, $"survey_{s}.png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                using (var w = new StreamWriter(Path.Combine(outDir, $"survey_{s}.txt")))
                {
                    w.WriteLine($"# camera size {cam.orthographicSize:F3} pos {camGo.transform.position}");
                    foreach (var t in shop.GetComponentsInChildren<Transform>(true))
                    {
                        if (t == shop) continue;
                        var tr = t.GetComponentsInChildren<Renderer>();
                        Vector3 centre = t.position, size = Vector3.zero;
                        if (tr.Length > 0)
                        {
                            var tb = tr[0].bounds;
                            foreach (var r in tr) tb.Encapsulate(r.bounds);
                            centre = tb.center;
                            size = tb.size;
                        }
                        var sp = cam.WorldToScreenPoint(centre);
                        w.WriteLine($"{t.name}\t{centre.x:F2}\t{centre.y:F2}\t{centre.z:F2}\t{size.x:F2}\t{size.y:F2}\t{size.z:F2}\t{sp.x:F0}\t{H - sp.y:F0}");
                    }
                }
                if (shopGo) UnityEngine.Object.DestroyImmediate(shopGo);
                Debug.Log($"[Survey] shop {s}");
            }
            cam.targetTexture = null;
            rt.Release();
        }
    }
}
