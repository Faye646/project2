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
    /// Renders chosen food models like BakeDishIcons (same light, view and outline), but at any size and into any
    /// folder, with each camera's framing beside the image so other renders can line up with it: step 1 of the
    /// showcase pictures (WhiteModel/showcase_layout.py; showcase_clay.py renders the white models in the same frames).
    /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.Run -ids D01,pork -out dir -size 1024
    /// With -plaintoon the colours are the plain 三渲二 the game draws with that switch (WatercolorLit's _PlainToon).
    /// </summary>
    public static class ShowcaseBake
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            var ids = Arg("-ids", "D01").Split(',');
            var outDir = Arg("-out", "ShowcaseBake");
            int size = int.Parse(Arg("-size", "1024"));
            Directory.CreateDirectory(outDir);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
            var toIconLight = new Vector3(-0.3f, 0.52f, -0.8f).normalized;
            lightGo.transform.rotation = Quaternion.LookRotation(-toIconLight);
            Shader.SetGlobalVector("_ShadeLightDir", new Vector4(toIconLight.x, toIconLight.y, toIconLight.z, 1f));
            var camGo = new GameObject("IconCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 10f;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            Shader.SetGlobalFloat("_ToonOutlineScale", 1.9f);
            Shader.SetGlobalFloat("_PlainToon", Array.IndexOf(args, "-plaintoon") >= 0 ? 1f : 0f);
            foreach (var id in ids)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/FoodModels/SM_{id}.fbx");
                if (model == null) { Debug.LogError($"[Showcase] no model {id}"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
                var b = new Bounds(go.transform.position, Vector3.zero);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                float el = 35f * Mathf.Deg2Rad;
                var view = new Vector3(0f, Mathf.Sin(el), -Mathf.Cos(el));
                camGo.transform.position = b.center + view * 2f;
                camGo.transform.LookAt(b.center);
                cam.orthographicSize = Mathf.Max(b.size.x, b.size.y, b.size.z) * 0.6f;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                var px = tex.GetPixels();
                for (int k = 0; k < px.Length; k++)
                {
                    float a = px[k].a;
                    if (a <= 0f || a >= 1f) continue;
                    var c = px[k].linear;
                    px[k] = new Color(Mathf.Min(1f, c.r / a), Mathf.Min(1f, c.g / a), Mathf.Min(1f, c.b / a)).gamma;
                    px[k].a = a;
                }
                tex.SetPixels(px);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, $"{id}.png"), tex.EncodeToPNG());
                File.WriteAllText(Path.Combine(outDir, $"{id}.json"),
                    $"{{\"center\": [{b.center.x:R}, {b.center.y:R}, {b.center.z:R}], \"size\": [{b.size.x:R}, {b.size.y:R}, {b.size.z:R}], " +
                    $"\"ortho\": {cam.orthographicSize:R}, \"px\": {size}}}");
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(go);
                Debug.Log($"[Showcase] {id}");
            }
            cam.targetTexture = null;
            rt.Release();
        }

        /// <summary>
        /// The level's parts on their own (WhiteModel/build_wall_parts.py writes them to a temporary FBX under
        /// Assets/Art/Models, deleted again here), each drawn as the game draws it: with the game's materials, in Level1's
        /// own light (its sun and ShadeLight), from the game camera's angle, on white (with -plaintoon as the editor
        /// recording). One square picture each, &lt;out&gt;/&lt;name&gt;.png.
        /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.Parts -fbx Assets/Art/Models/Temp_WallParts.fbx -names Part_PlasterWall,Part_WindowWall,Part_Lantern -out dir -size 2048 -plaintoon
        /// </summary>
        public static void Parts()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            var fbx = Arg("-fbx", "Assets/Art/Models/Temp_WallParts.fbx");
            var names = Arg("-names", "Part_PlasterWall").Split(',');
            var outDir = Arg("-out", "ShowcaseParts");
            int size = int.Parse(Arg("-size", "2048"));
            Directory.CreateDirectory(outDir);
            try
            {
                // the FBX's materials (M_Timber …) taken over by the game's own
                AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
                var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
                foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art/Materials" }))
                {
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), mat.name), mat);
                }
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                importer.SaveAndReimport();

                EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
                var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
                var rot = Quaternion.Euler(rig ? rig.pitch : 30f, rig ? rig.yaw : -45f, 0f);
                foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                    if (root.GetComponent<Light>() == null) root.SetActive(false);   // the sun alone stays, with ShadeLight
                Shader.SetGlobalFloat("_PlainToon", Array.IndexOf(args, "-plaintoon") >= 0 ? 1f : 0f);
                Shader.SetGlobalFloat("_ToonOutlineScale", 1.4f);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));

                var camGo = new GameObject("PartsCam");
                var cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<UniversalAdditionalCameraData>();
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.white;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 60f;
                camGo.transform.rotation = rot;
                var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
                cam.targetTexture = rt;
                var parts = names.Select(n => model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n)).ToArray();
                for (int k = 0; k < names.Length; k++)
                {
                    if (parts[k] == null) { Debug.LogError($"[Showcase] no part {names[k]}"); continue; }
                    foreach (var p in parts) if (p) p.gameObject.SetActive(p == parts[k]);
                    // framed by its box's corners as the camera sees them, a little room round it
                    var rs = parts[k].GetComponentsInChildren<Renderer>();
                    var inv = Quaternion.Inverse(rot);
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (var r in rs)
                        for (int c = 0; c < 8; c++)
                        {
                            var b = r.bounds;
                            var v = inv * new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                            lo = Vector3.Min(lo, v);
                            hi = Vector3.Max(hi, v);
                        }
                    var mid = rot * ((lo + hi) / 2);
                    camGo.transform.position = mid - camGo.transform.forward * 20f;
                    cam.orthographicSize = Mathf.Max(hi.x - lo.x, hi.y - lo.y) / 2 * 1.16f;
                    cam.Render();
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(outDir, names[k] + ".png"), tex.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tex);
                    Debug.Log($"[Showcase] {names[k]}");
                }
                cam.targetTexture = null;
                rt.Release();
            }
            finally
            {
                AssetDatabase.DeleteAsset(fbx);   // the parts were for these pictures only
            }
        }

        /// <summary>
        /// Pieces of Level1 as they stand in it, each on its own: a group of the scene's objects by name (exact, or a
        /// prefix ending in *), everything else hidden, drawn as the game draws them in Level1's light on white (with
        /// -plaintoon as the editor recording). A group from the hall's shop is seen from the game camera's angle, one
        /// from the cooking screen's set (CookSet) from its camera's side, turned 30° to show its depth. One square
        /// picture each, &lt;out&gt;/&lt;name&gt;.png; nothing is saved.
        /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.SceneParts -groups "灶台=K_ZaoTai;四口灶台=StoveCore*,StoveTop*,Wok*" -out dir -size 2048 -plaintoon
        /// </summary>
        public static void SceneParts()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            var groups = Arg("-groups", "灶台=K_ZaoTai").Split(';').Select(g => g.Split('='))
                .Select(g => (name: g[0].Trim(), pats: g[1].Split(',').Select(p => p.Trim()).ToArray())).ToList();
            var outDir = Arg("-out", "ShowcaseParts");
            int size = int.Parse(Arg("-size", "2048"));
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            var hallView = Quaternion.Euler(rig ? rig.pitch : 30f, rig ? rig.yaw : -45f, 0f);
            var camJson = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Assets/Resources/cook_set.json"))["camera"]["forward"];
            var cookFwd = new Vector3((float)camJson[0], 0f, (float)camJson[2]).normalized;
            var cookView = Quaternion.Euler(30f, Mathf.Atan2(cookFwd.x, cookFwd.z) * Mathf.Rad2Deg + 30f, 0f);
            Transform level = null, cookSet = null;
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == "Level1") level = root.transform;
                else if (root.name == "CookSet") cookSet = root.transform;
                else if (root.GetComponent<Light>() == null) root.SetActive(false);   // the sun stays, with ShadeLight
            }
            Shader.SetGlobalFloat("_PlainToon", Array.IndexOf(args, "-plaintoon") >= 0 ? 1f : 0f);
            Shader.SetGlobalFloat("_ToonOutlineScale", 1.4f);
            var all = level.GetComponentsInChildren<Renderer>().Concat(cookSet.GetComponentsInChildren<Renderer>()).ToList();
            bool Matches(string n, string[] pats) => pats.Any(p => p.EndsWith("*") ? n.StartsWith(p.TrimEnd('*')) : n == p);

            var camGo = new GameObject("PartsCam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.white;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 60f;
            var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            foreach (var (name, pats) in groups)
            {
                var mine = all.Where(r => Matches(r.gameObject.name, pats)).ToList();
                if (mine.Count == 0) { Debug.LogError($"[Showcase] nothing named {string.Join(",", pats)}"); continue; }
                foreach (var r in all) r.enabled = mine.Contains(r);
                var rot = mine.All(r => r.transform.IsChildOf(cookSet)) ? cookView : hallView;
                camGo.transform.rotation = rot;
                var inv = Quaternion.Inverse(rot);
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                foreach (var r in mine)
                    for (int c = 0; c < 8; c++)
                    {
                        var b = r.bounds;
                        var v = inv * new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z);
                        lo = Vector3.Min(lo, v);
                        hi = Vector3.Max(hi, v);
                    }
                camGo.transform.position = rot * ((lo + hi) / 2) - camGo.transform.forward * 20f;
                cam.orthographicSize = Mathf.Max(hi.x - lo.x, hi.y - lo.y) / 2 * 1.14f;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log($"[Showcase] {name}: {mine.Count} parts");
            }
            cam.targetTexture = null;
            rt.Release();
        }
    }
}
