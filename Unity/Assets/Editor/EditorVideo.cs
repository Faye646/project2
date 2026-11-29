using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BianHe.EditorTools
{
    /// <summary>
    /// The editor side of a screen recording of the editor itself playing the first day (Unity/Tools/record_editor.py):
    ///   Unity -projectPath . -executeMethod BianHe.EditorTools.EditorVideo.Boot -videodir &lt;dir&gt; -firstday -plaintoon
    /// Boot opens Level1 in plain 三渲二 (the watercolor off: WatercolorLit's _PlainToon, no material is changed), shows
    /// the first day's shop only (the bigger shops left out of the Hierarchy), the Main Camera's rig in the Inspector, the
    /// Scene view on the shop and the Game view at 16:9, then writes &lt;dir&gt;/ready.txt. From then on a command written to
    /// &lt;dir&gt;/cmd.txt is carried out: play (Play mode, which GameFlow's -firstday plays through and ends), stop, quit;
    /// &lt;dir&gt;/playing.txt and stopped.txt say when Play mode has begun and ended. Nothing is saved.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorVideo
    {
        const string DirKey = "BianHe.EditorVideo.Dir";
        static readonly int PlainToonId = Shader.PropertyToID("_PlainToon");
        static double nextPoll;

        static string Dir => SessionState.GetString(DirKey, "");

        // after every domain reload (entering Play mode is one) the recording session carries on
        static EditorVideo()
        {
            if (Dir != "") Hook();
        }

        public static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int k = Array.IndexOf(args, "-videodir");
            var dir = Path.GetFullPath(k >= 0 && k + 1 < args.Length ? args[k + 1] : "Temp/EditorVideo");
            Directory.CreateDirectory(dir);
            SessionState.SetString(DirKey, dir);
            Hook();
            EditorSceneManager.OpenScene("Assets/Scenes/Level1.unity", OpenSceneMode.Single);
            Look();
            // shaders compiled before they are drawn, never drawn in the cyan stand-in meanwhile (this session only)
            ShaderUtil.allowAsyncCompilation = false;
            // once the windows are up: the views, then ready
            EditorApplication.delayCall += () => EditorApplication.delayCall += Arrange;
        }

        static void Hook()
        {
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        /// <summary>Plain 三渲二, and the first day's shop alone in the Hierarchy.</summary>
        static void Look()
        {
            Shader.SetGlobalFloat(PlainToonId, 1f);
            var flow = UnityEngine.Object.FindAnyObjectByType<GameFlow>();
            if (flow != null && flow.shops != null)
                foreach (var shop in flow.shops.Skip(1))
                    if (shop) shop.gameObject.hideFlags |= HideFlags.HideInHierarchy;
            EditorApplication.RepaintHierarchyWindow();
            SceneView.RepaintAll();
        }

        static void Arrange()
        {
            try
            {
                ClearConsole();
                var cam = GameObject.Find("Main Camera");
                if (cam) Selection.activeGameObject = cam;
                FrameSceneView();
                GameViewAspect("16:9");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EditorVideo] arranging the windows: " + e.Message);
            }
            Mark("ready");
        }

        /// <summary>The Scene view on the first shop, from the game camera's side, a little lower and closer.</summary>
        static void FrameSceneView()
        {
            var sv = SceneView.lastActiveSceneView ?? Resources.FindObjectsOfTypeAll<SceneView>().FirstOrDefault();
            var level = GameObject.Find("Level1");
            if (sv == null || level == null) return;
            var rs = level.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            float yaw = rig ? rig.yaw : 45f;
            sv.orthographic = false;
            sv.LookAt(b.center + Vector3.down * 0.4f, Quaternion.Euler(34f, yaw + 12f, 0f), b.extents.magnitude * 0.7f, false, true);
            sv.Repaint();
        }

        /// <summary>The Game view's aspect set to the first of its sizes whose name has `name` in it (by reflection: the
        /// editor keeps this API to itself).</summary>
        static void GameViewAspect(string name)
        {
            var asm = typeof(EditorWindow).Assembly;
            var gvType = asm.GetType("UnityEditor.GameView");
            var sizesType = asm.GetType("UnityEditor.GameViewSizes");
            var gv = Resources.FindObjectsOfTypeAll(gvType).FirstOrDefault();
            if (gv == null || sizesType == null) return;
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var instance = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
            var group = sizesType.GetProperty("currentGroup", any)?.GetValue(instance);
            if (group == null) { Debug.LogWarning("[EditorVideo] no Game view size group"); return; }
            var texts = (string[])group.GetType().GetMethod("GetDisplayTexts", any).Invoke(group, null);
            int idx = Array.FindIndex(texts, t => t.Contains(name));
            if (idx < 0) { Debug.LogWarning("[EditorVideo] no Game view size " + name + ": " + string.Join(", ", texts)); return; }
            var prop = gvType.GetProperty("selectedSizeIndex", any);
            if (prop != null) prop.SetValue(gv, idx);
            else gvType.GetMethod("SizeSelectionCallback", any)?.Invoke(gv, new object[] { idx, null });
            ((EditorWindow)gv).Repaint();
        }

        static void ClearConsole()
        {
            var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries");
            t?.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextPoll || Dir == "") return;
            nextPoll = EditorApplication.timeSinceStartup + 0.1;
            var path = Path.Combine(Dir, "cmd.txt");
            if (!File.Exists(path)) return;
            string cmd;
            try { cmd = File.ReadAllText(path).Trim(); File.Delete(path); }
            catch (Exception e) { Debug.LogWarning("[EditorVideo] reading the command: " + e.Message); return; }
            switch (cmd)
            {
                case "play":
                    if (EditorApplication.isPlaying) break;
                    ClearConsole();   // (its last line shows in the status bar)
                    EditorApplication.EnterPlaymode();
                    break;
                case "stop": if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode(); break;
                case "arrange": Look(); Arrange(); break;
                case "quit": SessionState.EraseString(DirKey); EditorApplication.Exit(0); break;
                default: Debug.LogWarning("[EditorVideo] unknown command " + cmd); break;
            }
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode) Mark("playing");
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                Look();
                Mark("stopped");
            }
        }

        static void Mark(string name)
        {
            if (Dir == "") return;
            File.WriteAllText(Path.Combine(Dir, name + ".txt"), DateTime.Now.ToString("o"));
        }
    }
}
