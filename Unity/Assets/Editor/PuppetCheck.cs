using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace BianHe.EditorTools
{
    /// <summary>
    /// The paper figures' poses side by side on paper, as the game camera sees them (the runtime PaperPuppet): a walk
    /// cycle in eight steps, the 小二 carrying, sitting and eating; one row per look. To check the arms (the far arm
    /// going under the body as it swings back) without playing the game. &lt;out&gt;/puppet_check.png.
    /// Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.PuppetCheck.Run -ids shusheng,xiaoer -out dir
    /// </summary>
    public static class PuppetCheck
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string name, string fallback)
            {
                int i = Array.IndexOf(args, name);
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
            }
            var ids = Arg("-ids", "shusheng,xiaoer").Split(',');
            string outDir = Arg("-out", "PuppetCheck");
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.Refresh();
            var view = Quaternion.Euler(30f, -45f, 0f);
            var right = view * Vector3.right;
            var up = view * Vector3.up;
            var shadow = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            var dish = Resources.Load<Sprite>("Food3D/D02");
            const int cols = 11;
            float step = 0.9f, rowH = 1.75f;
            for (int r = 0; r < ids.Length; r++)
                for (int c = 0; c < cols; c++)
                {
                    var p = BianHe.PaperPuppet.Make(ids[r], $"{ids[r]}_{c}", null, shadow);
                    var at = right * (c * step) - up * (r * rowH);
                    BianHe.PaperPuppet.Pose q;
                    if (c < 8) q = BianHe.PaperPuppet.Walk(c / 8f * 1.1f);                 // one turn of the cycle (two steps)
                    else if (c == 8) { q = BianHe.PaperPuppet.Carry(0.3f); p.Hold(dish); }
                    else if (c == 9) q = BianHe.PaperPuppet.SitWait(0f, 0f);
                    else q = BianHe.PaperPuppet.Eat(0.3f, 0f);
                    p.Put(at, false, q, at.y, view);
                    p.Shadow.gameObject.SetActive(false);
                }
            var camGo = new GameObject("Cam");
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.96f, 0.93f, 0.86f);
            camGo.transform.rotation = view;
            var mid = right * (step * (cols - 1) / 2f) - up * (rowH * (ids.Length - 1) / 2f - 0.75f);
            camGo.transform.position = mid - camGo.transform.forward * 20f;
            cam.orthographicSize = rowH * ids.Length / 2f + 0.1f;
            int w = 2400, h = Mathf.RoundToInt(w * cam.orthographicSize * 2f / (step * cols + 0.4f));
            cam.orthographicSize = Mathf.Max(cam.orthographicSize, (step * cols + 0.4f) / 2f * h / w);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "puppet_check.png"), tex.EncodeToPNG());
            Debug.Log("[PuppetCheck] done");
        }
    }
}
