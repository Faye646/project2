using System;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 做饭界面, laid out after the 烹饪 mock-up (eg.jpg): a first-person view of the kitchen counter in
    /// three parts — 放置区 (trays for finished dishes), 食材与调味 (the board), 灶台 (four blocks side by side,
    /// a wok and a fire mouth each, and the 火候 gauge) — with the chosen dish top left and 出锅 bottom right.
    ///
    /// Play: pick a dish → tap what it needs on the board (it lights up; the raw ingredients drop into a wok)
    /// → the wok starts once everything is in, the raw ingredients tossed about in it → tap 出锅 while the
    /// needle is in the gold band: they turn into the finished dish in the wok → 装盘 (the same button, or by
    /// itself with 自动装盘 on) flies it onto a free tray → tap the tray to carry the dish to its table.
    /// The stove's blocks open by 声望 (one at 一级①, one more with each upgrade; a closed one has its lid on and
    /// its fire out). Each wok cooks on its own: a tap on a wok picks it, and the gauge, 出锅 and 装盘 are for the
    /// picked one (a tap on the picked wok does the same as the button, and on any wok whose needle is in the gold or
    /// whose dish is out, at once); what goes in from the board goes into the picked wok, or the next free one if that
    /// is busy. A card over each wok says how it is doing, with a small
    /// 火候 bar while it cooks. The gauge shows CookRules: the needle swings over a gold band; within the time limit
    /// (cook time + 3 s) gold is 完美 and anywhere else 没熟, and after the limit it's 糊了. Stoves keep cooking
    /// while the screen is closed. The room, counter, trays, stove and woks are a 3D set (CookSet.fbx, built by
    /// build_cook_view.py --export in the approved 水彩 style) seen through its own camera; the food on it is 3D
    /// too. The UI is pinned over the set's markers (Resources/cook_set.json) every frame.
    /// </summary>
    public class CookingScreen : MonoBehaviour
    {
        public event Action Closed;
        public bool IsOpen { get; private set; }

        GameSession session;
        Canvas canvas;
        CanvasGroup group;
        Recipe selected;
        int stoveIndex;                          // the picked block of the stove
        readonly List<Burner> burners = new();   // the stove's blocks, left to right

        // views
        Image headerDish;
        Text headerName;
        RectTransform picker;
        readonly List<(Recipe r, Text pending, Text auto, Text info)> pickerCards = new();
        readonly List<BoardItem> items = new();   // what is on the board: the chosen dish's needs
        Recipe boardDish;                          // the dish the board is laid out for
        RectTransform boardLayer;
        readonly List<(Image dish, Text label, Image badge, Text badgeText)> trays = new();
        readonly List<(RectTransform card, Image img, Text text)> orderViews = new();
        readonly Recipe[] orderDish = new Recipe[6];   // the dish each order row stands for (a tap picks it: its recipe up)

        /// <summary>How many times a dish has been picked from the order slip (the tutorial waits for one).</summary>
        public int OrderPicks { get; private set; }
        Text orderNote, gaugeHint, resultText, cookButtonText;
        Image needle, cookButton;
        readonly Image[] gaugeZones = new Image[5];
        Image timeBar;
        Text toast;
        Image toastBg;
        float toastUntil, resultUntil, fade;
        int trayArmed = -1;
        RectTransform headerRt, backRt;                                       // (for the recording's pointer)
        RectTransform stovePlaque, ordersRt;
        readonly List<RectTransform> controls = new();   // the controls and plaques over the set (DemoControls)
        bool noStoveText;
        readonly List<RectTransform> trayRts = new();
        readonly Dictionary<string, RectTransform> pickerRts = new();
        RectTransform pickerPanel;
        float trayArmedUntil;
        RectTransform gaugeRt;

        // the recipe card: what the chosen dish needs, ticked as each goes into its wok (the user, 2026-12-01, after a
        // playtest: "我希望做饭的时候可以看到食材需要啥")
        RectTransform recipeRt, recipeGrid;
        Text recipeTitle, recipeFoot;
        readonly List<(string id, Image icon, Text name, Text tick)> recipeRows = new();
        Recipe recipeFor;

        static readonly Color Gold = UIKit.Hex("#f2b53a");
        static readonly Color Raw = UIKit.Hex("#dfe8c8");
        static readonly Color Burn = UIKit.Hex("#c0462c");
        static readonly Color Green = UIKit.Hex("#6f9a45");
        static readonly Color Immortal = UIKit.Hex("#ffe27a");
        static readonly Color PlaqueWood = UIKit.Hex("#e9c993");

        // the 3D set
        Transform setRoot;
        Camera setCam;
        JObjectLite markers;
        RectTransform pinLayer;
        readonly List<(RectTransform rt, Vector3 world, Vector2 half)> pins = new();
        readonly Dictionary<string, (Vector3 pos, float scale, float rot)> boardSpots = new();
        readonly List<(Vector3 pos, float scale)> traySpots = new();
        Vector3 camHome;   // where the cook camera stands (the video's close-ups move it and bring it back)
        readonly GameObject[] trayModels = new GameObject[GameSession.TrayCount];
        readonly string[] trayModelIds = new string[GameSession.TrayCount];
        readonly float[] trayLandAt = new float[GameSession.TrayCount];
        GameObject flying;
        Vector3 flyFrom, flyTo, flyScale0, flyScale1;
        float flyStart;
        Text autoPlateText;
        Image autoPlateBg;
        const float FlySeconds = 0.55f;

        /// <summary>One thing on the board for the chosen dish: the 3D food (gone when the storeroom has none), and the UI
        /// over it: a tap area, the glow while it is still needed, a tick once it is in the wok, and its name with how many
        /// the storeroom holds.</summary>
        class BoardItem
        {
            public string Id;
            public GameObject Food;
            public RectTransform Cell;
            public Image Ring;
            public Text Check, Name;
            public CanvasGroup Cg;
        }

        /// <summary>
        /// One block of the stove: its wok, fire mouth and lid in the set (Wok&lt;k&gt;, FireMouth&lt;k&gt;, Lid&lt;k&gt;), what is
        /// in its wok (the raw ingredients, Resources/FoodModels/RAW_&lt;id&gt; built by build_raw.py, dropped in and tossed
        /// about while the dish cooks, then the finished dish SM_&lt;dish&gt;_wok from 出锅 until 装盘 flies it to a tray),
        /// the dish being put together in it, the glow of its fire, the steam over it and the card above it.
        /// </summary>
        class Burner
        {
            public int Index;
            public Vector3 Spot;                 // over the wok (cook_set.json woks[k])
            public float Scale = 1f;             // the finished dish's scale there
            public Vector3 Fire;                 // its fire mouth (the middle of the stove's front over it)
            public Vector3 Hearth;               // where its fire burns, on the logs in its firebox (cook_set.json hearths[k])
            public bool InBox;                   // the set has fireboxes (an older one: a painted fire mouth on the front)
            public Renderer[] Flames = new Renderer[0], Embers = new Renderer[0];   // its modelled flames (no particles); its coals
            public Vector3 Axis;                 // the middle of its wok's inside, at the bottom
            public float K = 1f;                 // its wok over the one WokProfile describes
            public Renderer[] Wok = new Renderer[0], Lid = new Renderer[0];
            public Renderer FireCard;
            public readonly List<RawPiece> Raw = new();
            public string RawKey = "";
            public GameObject Done;
            public string DoneId;
            public float DoneSince;
            public Vector3 DoneScale;
            public Recipe PrepDish;              // the dish being put together in it …
            public readonly HashSet<string> Prep = new();   // … and what of it is in already
            public Image Glow, CardBg, Gold, Tick;
            public RectTransform WokRt;          // the tap area on its wok
            public ParticleSystem[] FireFx = new ParticleSystem[0], SmokeFx = new ParticleSystem[0];   // its fire, its 锅气
            public float[] FireRates, SmokeRates;                                                     // their own emission rates
            public RectTransform NameTag;        // its dish's name, for the video
            public Text NameText;
            public Outline CardEdge;
            public RectTransform Bar;
            public Text CardText;
            public readonly List<Image> Steam = new();
            public string Result;                // 完美！ and the like, for a moment after 出锅
            public Color ResultColor;
            public float ResultUntil;
        }

        // made in Build: in the editor a Unity object can't be made in a field initializer (it throws there, and every
        // field after it is left null; a built player lets it pass)
        MaterialPropertyBlock mpb;
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int FlickerId = Shader.PropertyToID("_Flicker");
        static readonly int HighlightId = Shader.PropertyToID("_Highlight");

        public void Build(GameSession s, Transform cookSet)
        {
            session = s;
            setRoot = cookSet;
            mpb = new MaterialPropertyBlock();
            LoadSet();
            // the blue towel over the counter's left end: taken out (the user, 2026-11-29; build_cook_view.py no longer makes it).
            // In CookSet.fbx it is the object "Towel" (its material M_Card_Towel)
            foreach (var t in cookSet ? cookSet.GetComponentsInChildren<Transform>(true) : new Transform[0])
                if (t.name.StartsWith("Towel") || t.name.StartsWith("Card_Towel")) t.gameObject.SetActive(false);
            canvas = UIKit.Canvas("CookingScreen", 10);
            canvas.transform.SetParent(transform, false);
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            var root = canvas.transform;

            // the 3D set shows through; UI for things on it is pinned to their markers
            pinLayer = UIKit.Rect(root, "Pins", Vector2.zero, Vector2.one);
            var art = UIKit.Rect(root, "Art", Vector2.zero, Vector2.one);
            var fit = art.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = 16f / 9f;
            BuildTrays(pinLayer);
            BuildBoard(pinLayer);
            BuildStove(art, root);
            BuildTop(root);
            BuildRecipeCard(root);
            BuildPicker(root);

            var toastRt = UIKit.Rect(root, "Toast", new Vector2(0.3f, 0.62f), new Vector2(0.7f, 0.62f), new Vector2(0, -50), new Vector2(0, 50));
            toastBg = UIKit.Panel(toastRt, UIKit.Ink, false);
            toastBg.raycastTarget = false;
            toast = UIKit.Label(toastRt, "", 36, Color.white);
            toastRt.gameObject.SetActive(false);

            session.Plated += OnPlated;
            canvas.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ the 3D set

        void LoadSet()
        {
            markers = new JObjectLite(Resources.Load<TextAsset>("cook_set").text);
            var o = setRoot.position;
            foreach (var m in markers.List("board"))
                boardSpots[m.Str("id")] = (o + m.Vec("pos"), m.Num("scale"), m.Num("rot"));
            foreach (var m in markers.List("trays"))
                traySpots.Add((o + m.Vec("pos"), m.Num("scale")));
            // the stove's blocks, left to right: over each wok, and its fire mouth (an older set has one of each)
            var woks = markers.Has("woks") ? markers.List("woks").ToList() : new List<JObjectLite> { markers.Obj("wok") };
            for (int k = 0; k < Mathf.Min(woks.Count, session.Stoves.Count); k++)
                burners.Add(new Burner { Index = k, Spot = o + woks[k].Vec("pos"), Scale = woks[k].Num("scale") });
            markers.Offset = o;
            var fires = markers.Has("fires") ? markers.Vecs("fires").ToList() : new List<Vector3> { markers.Vec("fire") };
            foreach (var b in burners) b.Fire = fires[Mathf.Min(b.Index, fires.Count - 1)];
            if (markers.Has("hearths"))
            {
                var hearths = markers.Vecs("hearths").ToList();
                foreach (var b in burners)
                {
                    b.Hearth = hearths[Mathf.Min(b.Index, hearths.Count - 1)];
                    b.InBox = true;
                }
            }

            var cam = markers.Obj("camera");
            var go = new GameObject("CookCamera");
            go.transform.SetParent(transform, false);
            setCam = go.AddComponent<Camera>();
            go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            go.transform.SetPositionAndRotation(o + cam.Vec("pos"), Quaternion.LookRotation(cam.Vec("forward"), cam.Vec("up")));
            camHome = go.transform.position;
            MeasureSet();
            BuildFx(cam.Vec("forward"));
            setCam.usePhysicalProperties = true;
            setCam.focalLength = cam.Num("focal");
            setCam.sensorSize = new Vector2(cam.Num("sensor"), cam.Num("sensor") * 9f / 16f);
            setCam.gateFit = Camera.GateFitMode.Overscan;   // never crop the set on narrow or wide screens
            setCam.clearFlags = CameraClearFlags.SolidColor;
            setCam.backgroundColor = UIKit.Hex("#3b2a1c");
            setCam.nearClipPlane = 0.05f;
            setCam.farClipPlane = 9f;   // the set is within a few metres: the shadow map spans only that, sharp
            setCam.depth = 5;
            setCam.enabled = false;
            SetUpSun();
            if (markers.Has("window")) BuildShaft(markers.Vecs("window").ToList());
        }

        /// <summary>The sunbeam seen in the air (Resources/Shaders/LightShaft): the four sides of the beam from the window's
        /// opening (cook_set.json window: its corners low and high) along the kitchen's sun down to the stove top's height,
        /// a faint warm glow; where the beam meets the counter and the stove, the light on them is the sun's own (its
        /// shadows: the window's bars, the curtain, the woks).</summary>
        void BuildShaft(List<Vector3> window)
        {
            var shader = Resources.Load<Shader>("Shaders/LightShaft");
            if (!shader || window.Count < 2) return;
            var d = kitchenSun * Vector3.forward;   // the sun's way
            if (d.y > -0.05f) return;
            Vector3 lo = window[0], hi = window[1];
            var a = new[] { new Vector3(lo.x, lo.y, lo.z), new Vector3(hi.x, lo.y, lo.z), new Vector3(hi.x, hi.y, lo.z), new Vector3(lo.x, hi.y, lo.z) };
            float footY = setRoot.position.y + 0.96f;   // the stove top
            Vector3 Foot(Vector3 p) => p + d * ((p.y - footY) / -d.y);
            var vs = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            for (int k = 0; k < 4; k++)
            {
                Vector3 p = a[k], q = a[(k + 1) % 4];
                int o = vs.Count;
                vs.AddRange(new[] { p, q, Foot(q), Foot(p) });
                uv.AddRange(new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
                tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            }
            var mesh = new Mesh { name = "SunShaft" };
            mesh.SetVertices(vs);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("SunShaft") { layer = setRoot.gameObject.layer };   // (its corners are in the world)
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(shader) { name = "SunShaft" };
            mr.sharedMaterial.SetColor("_Color", new Color(1f, 0.86f, 0.62f, 0.17f));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // ------------------------------------------------------------------ the kitchen's light

        // The sun is set for the hall: it casts from high above, so that each shadow falls under what casts it (ShadeLight).
        // Seen through the kitchen's camera, which looks at a wall, that hid every shadow behind its thing (the user,
        // 2026-11-30: "给厨房那些都要做影子，符合物理引擎的阴影"). So while the kitchen's camera draws, the sun comes from where
        // the painted light comes from (the upper left, on the camera's side), lower: each thing casts its shadow back onto
        // the wall, the shelf, the counter or the stove top behind it, to the right and down, as the light on it says.
        // 2026-11-30, the user: "灶台哪里的阳光呢" — the kitchen's sun now shines in at its window, from behind and the left,
        // low: a beam of sunlight across the counter's end and the stove's top, the window's bars and curtain in it, what
        // stands in it casting its shadow out toward the room; the rest of the room in the wall's shade, lit by the day
        // (the painted light)
        static readonly Vector3 KitchenSunAlong = new Vector3(0.8f, 0f, -0.6f);   // in through the window, onto the stove top
        const float KitchenSunElevation = 35f;   // (high enough that the counter and the stove top face it fully)
        const float HallCastDepth = 1f, HallSunWarm = 0.35f, KitchenCastDepth = 0.65f, KitchenSunWarm = 1f;   // (the room in a light shade, the beam warm in it)
        static readonly int CastDepthId = Shader.PropertyToID("_CastDepth"), SunWarmId = Shader.PropertyToID("_SunWarm");
        Light sun;
        Quaternion hallSun, kitchenSun;

        void SetUpSun()
        {
            sun = RenderSettings.sun;
            if (!sun) sun = FindObjectsByType<Light>(FindObjectsInactive.Exclude).FirstOrDefault(l => l.type == LightType.Directional);
            if (!sun) return;
            hallSun = sun.transform.rotation;
            kitchenSun = ShadeLight.ShadowSun(KitchenSunAlong, KitchenSunElevation);
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        /// <summary>The sun turned for the camera about to draw: the kitchen's or the hall's.</summary>
        void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam)
        {
            bool kitchen = cam == setCam;
            if (sun) sun.transform.rotation = kitchen ? kitchenSun : hallSun;
            Shader.SetGlobalFloat(CastDepthId, kitchen ? KitchenCastDepth : HallCastDepth);
            Shader.SetGlobalFloat(SunWarmId, kitchen ? KitchenSunWarm : HallSunWarm);
        }

        void OnDestroy()
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            if (sun) sun.transform.rotation = hallSun;
            Shader.SetGlobalVectorArray(FireLightsId, new Vector4[4]);
        }

        // the firelight in each firebox (WatercolorLit's _FireLights: where, how bright), on its sooty walls, its floor, the
        // hearth stone and the floor in front of the stove; out while the screen is closed
        static readonly int FireLightsId = Shader.PropertyToID("_FireLights");
        static readonly int FireLightColorId = Shader.PropertyToID("_FireLightColor");
        readonly Vector4[] fireLights = new Vector4[4];

        void SetFireLights(bool on)
        {
            if (!on) System.Array.Clear(fireLights, 0, fireLights.Length);
            Shader.SetGlobalColor(FireLightColorId, new Color(1f, 0.56f, 0.24f));
            Shader.SetGlobalVectorArray(FireLightsId, fireLights);
        }

        void Pin(RectTransform rt, Vector3 world, Vector2 halfMetres)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            pins.Add((rt, world, halfMetres));
        }

        /// <summary>Keeps every pinned rect over its 3D spot, sized to what that spot covers on screen.</summary>
        void UpdatePins()
        {
            foreach (var (rt, world, half) in pins)
            {
                var parent = (RectTransform)rt.parent;
                Vector2 Local(Vector3 w)
                {
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, setCam.WorldToScreenPoint(w), null, out var lp);
                    return lp;
                }
                var c = Local(world);
                var r = Local(world + setCam.transform.right * half.x);
                var u = Local(world + setCam.transform.up * half.y);
                rt.anchoredPosition = c;
                rt.sizeDelta = new Vector2(Mathf.Abs(r.x - c.x) * 2, Mathf.Abs(u.y - c.y) * 2);
            }
        }

        GameObject SpawnFood(string id, Vector3 pos, float scale, float rotRad)
        {
            var prefab = Resources.Load<GameObject>("FoodModels/SM_" + id);
            if (prefab == null) return null;
            var go = Instantiate(prefab, pos, Quaternion.Euler(0, -rotRad * Mathf.Rad2Deg, 0) * prefab.transform.rotation, setRoot);
            go.transform.localScale = prefab.transform.localScale * scale;
            go.name = "Food_" + id;
            return go;
        }

        // ------------------------------------------------------------------ layout

        static RectTransform Plaque(Transform parent, string text, float x0, float x1, float y0 = 0.205f, float y1 = 0.25f)
        {
            var rt = UIKit.Rect(parent, "Plaque_" + text, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            UIKit.Panel(rt, PlaqueWood).raycastTarget = false;
            UIKit.Label(rt, text, 28, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12).Between(0.6f);   // (between its curled ends)
            return rt;
        }

        void BuildTrays(RectTransform art)
        {
            var mid = (traySpots[0].pos + traySpots[traySpots.Count - 1].pos) / 2;
            var trayPlaque = Plaque(art, Loc.T("放置区"), 0, 0);
            controls.Add(trayPlaque);
            Pin(trayPlaque, mid + new Vector3(0, -0.2f, -0.42f), new Vector2(0.4f, 0.045f));
            for (int i = 0; i < GameSession.TrayCount; i++)
            {
                int idx = i;
                var t = UIKit.Rect(art, "Tray" + i, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                Pin(t, traySpots[i].pos + new Vector3(0, 0.02f, 0), new Vector2(0.27f, 0.13f));
                trayRts.Add(t);
                var hit = t.gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                var b = t.gameObject.AddComponent<Button>();
                b.transition = Selectable.Transition.None;
                b.Clicks().onClick.AddListener(() => TapTray(idx));
                var dish = UIKit.Img(t, "Dish", null, Color.white, new Vector2(0.02f, 0.05f), new Vector2(0.98f, 1.35f), preserveAspect: true);
                var lab = UIKit.Rect(t, "Label", new Vector2(-0.05f, -0.34f), new Vector2(1.05f, -0.04f));
                var labBg = UIKit.Panel(lab, new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.75f), false);
                labBg.raycastTarget = false;
                var label = UIKit.Label(lab, "", 20, Color.white).Fit(12);
                var badgeRt = UIKit.Rect(t, "Badge", new Vector2(0.5f, 1.05f), new Vector2(1.05f, 1.35f));
                var badge = UIKit.Panel(badgeRt, Green, false);
                badge.raycastTarget = false;
                var bt = UIKit.Label(badgeRt, "", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
                trays.Add((dish, label, badge, bt));
            }
        }

        void BuildBoard(RectTransform art)
        {
            var c = boardSpots.Values.Aggregate(Vector3.zero, (a, b) => a + b.pos) / Mathf.Max(1, boardSpots.Count);
            var boardPlaque = Plaque(art, Loc.T("食材与调味"), 0, 0);
            controls.Add(boardPlaque);
            Pin(boardPlaque, c + new Vector3(0, -0.2f, -0.52f), new Vector2(0.45f, 0.045f));
            boardLayer = art;   // the board itself is laid out for each dish chosen (LayOutBoard)
        }

        /// <summary>
        /// The board laid out for a dish: what it needs, its main ingredients along the back and its seasonings along the
        /// front, each in its own place across the board and as big as that place holds (the 3D food, Resources/FoodModels),
        /// with its UI over it. What was out for another dish is put away.
        /// </summary>
        void LayOutBoard(Recipe r)
        {
            if (r == boardDish) return;
            boardDish = r;
            foreach (var it in items)
            {
                DestroyFood(it.Food);
                pins.RemoveAll(pn => pn.rt == it.Cell);
                Destroy(it.Cell.gameObject);
            }
            items.Clear();
            if (r == null || boardRoom.size.x <= 0) return;
            float mid = boardRoom.min.z + boardRoom.size.z * 0.45f;   // the back row gets a little more depth
            void Row(List<string> ids, float z0, float z1)
            {
                float w = boardRoom.size.x / Mathf.Max(1, ids.Count);
                for (int k = 0; k < ids.Count; k++)
                {
                    var cell = new Bounds(new Vector3(boardRoom.min.x + (k + 0.5f) * w, boardRoom.min.y + 0.25f, (z0 + z1) / 2),
                                          new Vector3(w * 0.92f, 0.5f, (z1 - z0) * 0.92f));
                    var spot = boardSpots.TryGetValue(ids[k], out var m) ? m : (cell.center, 2f, 0.25f);
                    var go = SpawnFood(ids[k], cell.center, spot.Item2, spot.Item3);
                    if (go) FoodFit.FitIn(go, cell, grow: 1.4f);
                    var it = AddItem(boardLayer, ids[k]);
                    it.Food = go;
                    Pin(it.Cell, new Vector3(cell.center.x, boardRoom.min.y + 0.1f, cell.center.z), new Vector2(Mathf.Min(0.16f, w * 0.46f), 0.14f));
                }
            }
            Row(r.Ingredients.Keys.ToList(), mid, boardRoom.max.z);
            Row(r.Seasonings.Keys.ToList(), boardRoom.min.z, mid);
        }

        BoardItem AddItem(RectTransform zone, string id)
        {
            var it = new BoardItem { Id = id };
            it.Cell = UIKit.Rect(zone, "Item_" + id, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            it.Cg = it.Cell.gameObject.AddComponent<CanvasGroup>();
            var hit = it.Cell.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var btn = it.Cell.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => TapItem(id));
            it.Ring = UIKit.Img(it.Cell, "Glow", UIKit.Circle, new Color(1f, 0.86f, 0.45f, 0.3f), new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.98f), preserveAspect: true);
            var nameRt = UIKit.Rect(it.Cell, "Name", new Vector2(0.1f, -0.02f), new Vector2(0.9f, 0.16f));
            UIKit.Panel(nameRt, new Color(1f, 0.97f, 0.9f, 0.85f), false).raycastTarget = false;
            it.Name = UIKit.Label(nameRt, session.Data.IngredientName(id), 18, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(8).Between(0.45f);
            var nameBox = (RectTransform)it.Name.transform;              // the pill's width (LineRoom gives it a line's height)
            nameBox.offsetMin = new Vector2(2, nameBox.offsetMin.y);
            nameBox.offsetMax = new Vector2(-2, nameBox.offsetMax.y);
            var chk = UIKit.Rect(it.Cell, "Check", new Vector2(0.62f, 0.62f), new Vector2(1f, 1f));
            it.Check = UIKit.Label(chk, "✓", 40, Green, TextAnchor.MiddleCenter, FontStyle.Bold);
            it.Check.gameObject.AddComponent<Outline>().effectColor = Color.white;
            items.Add(it);
            return it;
        }

        static int NeedOf(Recipe r, string id) =>
            r == null ? 0 : r.Ingredients.TryGetValue(id, out var n) ? n : r.Seasonings.TryGetValue(id, out var m) ? m : 0;

        void BuildStove(RectTransform art, Transform root)
        {
            stovePlaque = Plaque(art, Loc.T("灶台"), 0, 0);
            Pin(stovePlaque, markers.Vec("fire") + new Vector3(0, 0.4f, -0.02f), new Vector2(0.2f, 0.045f));
            foreach (var bl in burners) BuildBurner(art, bl);

            // 火候 gauge above the stove: stacked half rings, each filled from the left up to its end, so
            // the gold band (and the 仙味 core for 高等菜) sits in the middle: raw | gold | core | gold | raw
            var gauge = gaugeRt = UIKit.Rect(art, "Gauge", new Vector2(0.745f, 0.64f), new Vector2(0.945f, 0.855f));
            controls.Add(gauge);
            // a solid face, so the shelf jars and the chili string behind the dial don't show through the ring
            UIKit.Img(gauge, "Face", UIKit.HalfDisc, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.95f), new Vector2(-0.03f, -0.03f), new Vector2(1.03f, 1.06f));
            UIKit.Img(gauge, "Back", UIKit.HalfRing, new Color(0.98f, 0.95f, 0.88f, 0.95f), new Vector2(-0.03f, -0.03f), new Vector2(1.03f, 1.06f));
            Color[] zoneColors = { Raw, Gold, Immortal, Gold, Raw };
            for (int i = 0; i < gaugeZones.Length; i++)
            {
                var z = UIKit.Img(gauge, "Zone" + i, UIKit.HalfRing, zoneColors[i], Vector2.zero, Vector2.one);
                z.type = Image.Type.Filled;
                z.fillMethod = Image.FillMethod.Radial180;
                z.fillOrigin = (int)Image.Origin180.Bottom;
                z.fillClockwise = true;
                gaugeZones[i] = z;
            }
            var pivot = UIKit.Rect(gauge, "NeedlePivot", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            pivot.sizeDelta = Vector2.zero;
            var n = UIKit.Rect(pivot, "Needle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            n.pivot = new Vector2(0.5f, 0f);
            n.sizeDelta = new Vector2(8, 190);
            needle = n.gameObject.AddComponent<Image>();
            needle.color = UIKit.Ink;
            needle.raycastTarget = false;
            UIKit.Img(pivot, "Hub", UIKit.Circle, UIKit.Ink, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f)).rectTransform.sizeDelta = new Vector2(28, 28);
            var hint = UIKit.Rect(art, "GaugeHint", new Vector2(Loc.English ? 0.68f : 0.72f, 0.585f), new Vector2(0.97f, 0.63f));   // (the English is longer)
            controls.Add(hint);
            UIKit.Panel(hint, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.92f), false);
            gaugeHint = UIKit.Label(hint, "", 22, UIKit.Ink).Fit(14).Between(0.6f);
            var bar = UIKit.Rect(hint, "TimeLeft", new Vector2(0, 0), new Vector2(1, 0), new Vector2(8, 3), new Vector2(-8, 9));
            timeBar = UIKit.Panel(bar, Green, false);
            timeBar.type = Image.Type.Filled;
            timeBar.fillMethod = Image.FillMethod.Horizontal;
            var res = UIKit.Rect(art, "Result", new Vector2(0.765f, 0.665f), new Vector2(0.925f, 0.755f));   // inside the arc
            controls.Add(res);
            resultText = UIKit.Label(res, "", 56, UIKit.Hex("#d9861c"), TextAnchor.MiddleCenter, FontStyle.Bold);
            resultText.gameObject.AddComponent<Outline>().effectColor = new Color(1, 1, 1, 0.85f);

            // 出锅 (then 装盘) sticks to the screen corner so a wide phone never crops it; 自动装盘 switch above it
            var btn = UIKit.Rect(root, "CookButton", new Vector2(0.79f, 0.03f), new Vector2(0.975f, 0.135f));
            controls.Add(btn);
            var b = UIKit.Button(btn, Loc.T("出锅"), 52, Green, Color.white, TapCook);
            cookButton = (Image)b.targetGraphic;
            cookButtonText = btn.GetComponentInChildren<Text>();
            var auto = UIKit.Rect(root, "AutoPlate", new Vector2(0.645f, 0.045f), new Vector2(0.775f, 0.115f));
            controls.Add(auto);
            var ab = UIKit.Button(auto, Loc.T("自动装盘"), 26, PlaqueWood, UIKit.Ink, () => session.AutoPlate = !session.AutoPlate);
            autoPlateBg = (Image)ab.targetGraphic;
            autoPlateText = auto.GetComponentInChildren<Text>();
        }

        /// <summary>
        /// One block's UI: the glow of its fire, the steam over its wok (the food in it is 3D), a tap area on the wok,
        /// and the card above it (what it is doing; a small 火候 bar while it cooks). A tap on the wok or its card picks
        /// it; on the picked one it does what 出锅 / 装盘 does.
        /// </summary>
        void BuildBurner(RectTransform art, Burner b)
        {
            int k = b.Index;
            b.Glow = UIKit.Img(pinLayer, "FireGlow" + k, UIKit.Circle, UIKit.Fire, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            Pin(b.Glow.rectTransform, b.Fire, new Vector2(0.25f, 0.2f));
            b.Glow.transform.SetAsFirstSibling();   // under the trays' and the board's pins

            var wok = UIKit.Rect(art, "Wok" + k, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            Pin(wok, b.Spot + new Vector3(0, 0.05f, 0), new Vector2(0.27f, 0.15f));
            b.WokRt = wok;
            var hit = wok.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var btn = wok.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.Clicks().onClick.AddListener(() => TapBurner(k));
            for (int i = 0; i < 3; i++)
                b.Steam.Add(UIKit.Img(wok, "Steam" + i, UIKit.Circle, new Color(1, 1, 1, 0), new Vector2(0.22f + i * 0.2f, 0.5f), new Vector2(0.38f + i * 0.2f, 0.95f), preserveAspect: true));

            // on the front edge of its block, under the wok (above the woks is where the gauge's hint runs)
            var card = UIKit.Rect(art, "Card" + k, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            Pin(card, b.Spot + new Vector3(-0.015f, -0.1f, -0.52f), new Vector2(0.205f, 0.07f));
            b.CardBg = UIKit.Panel(card, UIKit.Paper, false);
            b.CardBg.raycastTarget = true;
            var cardBtn = card.gameObject.AddComponent<Button>();
            cardBtn.transition = Selectable.Transition.None;
            cardBtn.Clicks().onClick.AddListener(() => TapBurner(k));
            b.CardEdge = card.gameObject.AddComponent<Outline>();
            // (between the plaque's curled ends; best fit alone: one smaller line rather than two cut short)
            b.CardText = UIKit.Label(UIKit.Rect(card, "Text", new Vector2(UIKit.HasKit ? 0.13f : 0.04f, 0), new Vector2(UIKit.HasKit ? 0.87f : 0.96f, 1)), "", 22, UIKit.Ink,
                                     TextAnchor.MiddleCenter, FontStyle.Bold).Fit(7);
            // the 火候 bar: the needle's way across, the gold band in its middle, a tick where the needle is
            b.Bar = UIKit.Rect(card, "Bar", new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.36f));
            UIKit.Img(b.Bar, "Raw", null, Raw, Vector2.zero, Vector2.one);
            b.Gold = UIKit.Img(b.Bar, "Gold", null, Gold, new Vector2(0.4f, 0), new Vector2(0.6f, 1));
            b.Tick = UIKit.Img(b.Bar, "Tick", null, UIKit.Ink, new Vector2(0.5f, -0.35f), new Vector2(0.5f, 1.35f));
            b.Tick.rectTransform.sizeDelta = new Vector2(5, 0);

            // the dish's name just under the wok (the video's run of the other dishes, close up, DemoQuiet)
            b.NameTag = UIKit.Rect(art, "NameTag" + k, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            Pin(b.NameTag, b.Spot + new Vector3(0, -0.05f, -0.28f), new Vector2(0.21f, 0.042f));
            UIKit.Panel(b.NameTag, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.9f), false).raycastTarget = false;
            b.NameText = UIKit.Label(b.NameTag, "", 24, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(9).Between(0.4f);
            b.NameTag.gameObject.SetActive(false);
        }

        void BuildTop(Transform root)
        {
            // header: 烹饪 | the chosen dish (tap to change)
            var head = headerRt = UIKit.Rect(root, "Header", new Vector2(0.015f, 0.875f), new Vector2(0.235f, 0.975f));
            controls.Add(head);
            UIKit.Button(head, null, 0, UIKit.Hex("#5a3d27"), Color.white, () => ShowPicker(true));
            UIKit.Label(UIKit.Rect(head, "Title", Vector2.zero, new Vector2(0.36f, 1)), Loc.T("烹饪"), 36, UIKit.Hex("#f4e2ae"), TextAnchor.MiddleCenter, FontStyle.Bold).Fit(18);
            var chip = UIKit.Rect(head, "Chip", new Vector2(0.38f, 0.12f), new Vector2(0.97f, 0.88f));
            UIKit.Panel(chip, UIKit.Paper, false).raycastTarget = false;
            headerDish = UIKit.Img(chip, "Pic", null, Color.white, new Vector2(0.02f, 0.02f), new Vector2(0.3f, 0.98f), preserveAspect: true);
            headerDish.enabled = false;   // (no white square before a dish is picked)
            headerName = UIKit.Label(UIKit.Rect(chip, "Name", new Vector2(0.28f, 0), Vector2.one), Loc.T("选菜 ▾"), 30, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(16);
            headerName.resizeTextForBestFit = true;   // the longer names smaller, on two lines
            headerName.resizeTextMinSize = 16;
            headerName.resizeTextMaxSize = 30;
            headerName.verticalOverflow = VerticalWrapMode.Truncate;
            headerName.gameObject.AddComponent<OneLine>().Least = 0.55f;   // ("Hu Flatbread ▾" on one line, smaller, not on two)
            if (UIKit.HasKit) headerName.rectTransform.offsetMax = new Vector2(-30, headerName.rectTransform.offsetMax.y);   // (off the chip's curl)

            // orders: a paper slip under the header
            var left = ordersRt = UIKit.Rect(root, "Orders", new Vector2(0.015f, 0.56f), new Vector2(0.2f, 0.86f));
            UIKit.Panel(left, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.9f));
            for (int i = 0; i < 6; i++)
            {
                int row = i;
                var card = UIKit.Rect(left, "Order" + i, new Vector2(0, 1 - (i + 1) / 6.6f), new Vector2(1, 1 - i / 6.6f), new Vector2(10, 2), new Vector2(-10, -2));
                var img = UIKit.Panel(card, UIKit.Paper, false);
                var txt = UIKit.Label(card, "", 22, UIKit.Ink, TextAnchor.MiddleLeft).Fit(14).Between();
                txt.raycastTarget = false;
                // a dish someone ordered, tapped: it is the one cooked now, its recipe up (the user, 2026-12-01: "我要求点一点
                // 别人点的菜，我就要看到菜谱")
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                b.onClick.AddListener(() =>
                {
                    if (orderDish[row] is not { } dish) return;
                    Sound.Click();
                    Select(dish);
                    ShowPicker(false);
                    OrderPicks++;
                });
                orderViews.Add((card, img, txt));
            }
            orderNote = UIKit.Label(UIKit.Rect(left, "Note", Vector2.zero, new Vector2(1, 0.1f), new Vector2(UIKit.HasKit ? 22 : 8, UIKit.HasKit ? 18 : 2), new Vector2(UIKit.HasKit ? -22 : -8, 0)),
                                    "", 18, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(12);   // (inside the frame's rim)

            var back = backRt = UIKit.Rect(root, "Back", new Vector2(0.85f, 0.895f), new Vector2(0.985f, 0.975f));
            controls.Add(back);
            UIKit.Button(back, Loc.T("返回前堂"), 30, UIKit.Accent, Color.white, Close);
        }

        /// <summary>The recipe card, on the wall beside the order slip: the chosen dish's ingredients and seasonings, each
        /// with its picture, how many, and a tick once it is in the wok (缺 in red when the storeroom is short of it); under
        /// them how far along the putting in is.</summary>
        void BuildRecipeCard(Transform root)
        {
            var card = recipeRt = UIKit.Rect(root, "Recipe", new Vector2(0.207f, 0.56f), new Vector2(0.372f, 0.86f));
            controls.Add(card);
            UIKit.Panel(card, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.94f));
            float rim = UIKit.HasKit ? 22 : 10;   // (inside the frame's rim)
            recipeTitle = UIKit.Label(UIKit.Rect(card, "Title", new Vector2(0, 0.83f), new Vector2(1, 1), new Vector2(rim, 0), new Vector2(-rim, -rim * 0.6f)),
                                      "", 25, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(14);
            recipeGrid = UIKit.Rect(card, "Grid", new Vector2(0, 0.15f), new Vector2(1, 0.83f), new Vector2(rim, 0), new Vector2(-rim, 0));
            recipeFoot = UIKit.Label(UIKit.Rect(card, "Foot", new Vector2(0, 0), new Vector2(1, 0.15f), new Vector2(rim, rim * 0.6f), new Vector2(-rim, 0)),
                                     "", 19, UIKit.InkSoft, TextAnchor.MiddleCenter).Fit(11);
        }

        /// <summary>The recipe card's rows for a dish: in two columns when it needs more than four things.</summary>
        void LayOutRecipe(Recipe r)
        {
            recipeFor = r;
            foreach (Transform c in recipeGrid) Destroy(c.gameObject);
            recipeRows.Clear();
            if (r == null) return;
            var ids = Needs(r).ToList();
            int cols = ids.Count > 4 ? 2 : 1, rows = Mathf.Max(3, (ids.Count + cols - 1) / cols);
            for (int k = 0; k < ids.Count; k++)
            {
                int row = k / cols, col = k % cols;
                var cell = UIKit.Rect(recipeGrid, "Need_" + ids[k], new Vector2(col / (float)cols, 1 - (row + 1) / (float)rows),
                                      new Vector2((col + 1) / (float)cols, 1 - row / (float)rows), new Vector2(2, 2), new Vector2(-2, -2));
                var icon = UIKit.Img(cell, "Icon", DishSprite(ids[k]), Color.white, new Vector2(0, 0.02f), new Vector2(cols == 1 ? 0.2f : 0.34f, 0.98f), preserveAspect: true);
                icon.raycastTarget = false;
                int n = NeedOf(r, ids[k]);
                var name = UIKit.Label(UIKit.Rect(cell, "Name", new Vector2(cols == 1 ? 0.22f : 0.36f, 0), new Vector2(0.84f, 1)),
                                       session.Data.IngredientName(ids[k]) + (n > 1 ? (Loc.English ? " x" : " ×") + n : ""),
                                       cols == 1 ? 24 : 20, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(11);
                var tick = UIKit.Label(UIKit.Rect(cell, "Tick", new Vector2(0.8f, 0), new Vector2(1, 1)), "", 28, Green, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
                tick.gameObject.AddComponent<Outline>().effectColor = Color.white;
                recipeRows.Add((ids[k], icon, name, tick));
            }
        }

        /// <summary>The recipe card this frame: ticks for what is in the wok (`inWok`), 缺 for what the storeroom lacks.</summary>
        void UpdateRecipe(HashSet<string> inWok, long now)
        {
            recipeRt.gameObject.SetActive(!DemoQuiet);
            if (selected != recipeFor) LayOutRecipe(selected);
            if (selected == null)
            {
                recipeTitle.text = Loc.T("要用的食材");
                recipeFoot.text = Loc.T("先点左上角选菜");
                return;
            }
            foreach (var (id, icon, name, tick) in recipeRows)
            {
                bool added = inWok.Contains(id);
                bool gone = !added && session.Pantry.Count(id) < NeedOf(selected, id);
                tick.text = added ? "✓" : gone ? Loc.T("缺料") : "";
                tick.color = added ? Green : Burn;
                name.color = gone ? Burn : added ? UIKit.InkSoft : UIKit.Ink;
                icon.color = added ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
            }
            recipeTitle.text = Loc.F("{0}要用", selected.Name);
            var s = ActiveStove;
            bool thisCooking = s.Dish == selected && s.State(now) is StoveState.Cooking or StoveState.Burning;
            recipeFoot.text = thisCooking ? Loc.T("下锅了：指针进金色就点「出锅」")
                                          : Loc.F("放进锅里 {0}/{1}·放齐自动开火", recipeRows.Count(rr => inWok.Contains(rr.id)), recipeRows.Count);
        }

        // ------------------------------------------------------------------ the keyboard

        /// <summary>The keyboard (GameFlow.HandleKeys; not in the lesson's steps, which take their own): E or Enter puts the
        /// next thing the dish needs into the wok, Space 出锅 / 装盘, 1–4 a wok, Q 选菜 (then a number for the dish), F serves
        /// the first tray someone is waiting for (or throws out a burnt one), A 自动装盘, Esc back to the hall.</summary>
        public void Keys()
        {
            if (!IsOpen) return;
            if (PickerOpen)
            {
                int d = KeyInput.Number();
                if (d >= 0 && d < pickerCards.Count) { Sound.Click(); Select(pickerCards[d].r); ShowPicker(false); }
                else if (KeyInput.Back || KeyInput.Down(UnityEngine.InputSystem.Key.Q)) ShowPicker(false);
                return;
            }
            int w = KeyInput.Number();
            if (w >= 0) { if (w < burners.Count) TapBurner(w); return; }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.Space)) { TapCook(); return; }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.E) || KeyInput.Down(UnityEngine.InputSystem.Key.Enter) || KeyInput.Down(UnityEngine.InputSystem.Key.NumpadEnter))
            {
                var next = StillNeeded().FirstOrDefault();
                if (next != null) TapItem(next);
                else if (selected == null) ShowPicker(true);
                else Toast(Loc.T("锅都占着，先出锅或装盘"), UIKit.Ink);
                return;
            }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.Q)) { ShowPicker(true); return; }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.F))
            {
                for (int i = 0; i < trays.Count; i++)
                    if (session.Trays[i] is { } t && (t.q == Quality.Burnt || session.PendingCount(t.dish) > 0)) { TapTray(i); return; }
                Toast(Loc.T("放置区没有要端的菜"), UIKit.Ink);
                return;
            }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.A)) { session.AutoPlate = !session.AutoPlate; Sound.Click(); return; }
            if (KeyInput.Back) Close();
        }

        // ------------------------------------------------------------------ for the tutorial (Tutorial)

        /// <summary>Open and faded in.</summary>
        public bool Ready => IsOpen && fade >= 1f;
        public Recipe Selected => selected;
        public bool PickerOpen => picker && picker.gameObject.activeSelf;
        public int PickedStove => stoveIndex;
        public RectTransform OrdersRect => ordersRt;
        public RectTransform BackRect => backRt;
        public RectTransform RecipeRect => recipeRt;
        public RectTransform HeaderRect => headerRt;
        public RectTransform GaugeRect => gaugeRt;
        public RectTransform CookButtonRect => cookButton ? cookButton.rectTransform : null;
        public RectTransform ItemRect(string id) => items.FirstOrDefault(it => it.Id == id)?.Cell;
        public RectTransform TrayRect(int i) => i >= 0 && i < trayRts.Count ? trayRts[i] : null;
        public RectTransform PickerCardRect(string id) => id != null && pickerRts.TryGetValue(id, out var r) ? r : null;

        /// <summary>What the chosen dish still needs in the wok it would go into (in the board's order), none while every
        /// wok is busy.</summary>
        public IEnumerable<string> StillNeeded()
        {
            if (selected == null) return Enumerable.Empty<string>();
            var into = Target();
            if (into == null) return Enumerable.Empty<string>();
            var inWok = into.PrepDish == selected ? into.Prep : new HashSet<string>();
            return Needs(selected).Where(id => !inWok.Contains(id)).ToList();
        }

        void BuildPicker(Transform root)
        {
            picker = UIKit.Rect(root, "Picker", Vector2.zero, Vector2.one);
            var dim = picker.gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, 0.35f);
            picker.gameObject.AddComponent<Button>().onClick.AddListener(() => ShowPicker(false));
            FillPicker();
            picker.gameObject.SetActive(false);
        }

        /// <summary>A card for each dish on the menu; laid out again when the menu has grown (Open).</summary>
        void FillPicker()
        {
            if (pickerPanel) Destroy(pickerPanel.gameObject);
            pickerCards.Clear();
            pickerRts.Clear();
            var panel = pickerPanel = UIKit.Rect(picker, "Panel", new Vector2(0.2f, 0.18f), new Vector2(0.8f, 0.86f));
            UIKit.Panel(panel, UIKit.Paper).raycastTarget = true;
            UIKit.Label(UIKit.Rect(panel, "Title", new Vector2(0, 0.86f), Vector2.one), Loc.T("今天做什么菜"), 40, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var recipes = session.OpenRecipes().ToList();
            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                float w = 1f / Mathf.Max(3, recipes.Count);
                var card = pickerRts[r.Id] = UIKit.Rect(panel, "Card_" + r.Id, new Vector2(i * w, 0.04f), new Vector2((i + 1) * w, 0.86f), new Vector2(16, 0), new Vector2(-16, 0));
                UIKit.Button(card, null, 0, UIKit.Card, UIKit.Ink, () => { Select(r); ShowPicker(false); });
                UIKit.Img(card, "Pic", DishSprite(r.Id), Color.white, new Vector2(0.06f, 0.45f), new Vector2(0.94f, 0.97f), preserveAspect: true);
                UIKit.Label(UIKit.Rect(card, "Name", new Vector2(0, 0.34f), new Vector2(1, 0.46f)), r.Name, 36, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(18);
                var needs = r.Ingredients.Keys.Concat(r.Seasonings.Keys).Select(session.Data.IngredientName);
                UIKit.Label(UIKit.Rect(card, "Needs", new Vector2(0, 0.22f), new Vector2(1, 0.34f)), string.Join("·", needs), 22, UIKit.InkSoft).Fit(12);
                var info = UIKit.Label(UIKit.Rect(card, "Info", new Vector2(0, 0.12f), new Vector2(1, 0.22f)), "", 22, UIKit.InkSoft).Fit(12);
                var pending = UIKit.Label(UIKit.Rect(card, "Pending", new Vector2(0, 0.01f), new Vector2(0.5f, 0.12f)), "", 22, Burn, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
                var auto = UIKit.Label(UIKit.Rect(card, "Auto", new Vector2(0.5f, 0.01f), new Vector2(1, 0.12f)), "", 20, UIKit.InkSoft).Fit(12);
                pickerCards.Add((r, pending, auto, info));
            }
        }

        /// <summary>Dish, ingredient or seasoning as a 三渲二 render of its 3D model (Resources/Food3D), else the flat art.</summary>
        static Sprite DishSprite(string id)
        {
            var s = Resources.Load<Sprite>("Food3D/" + id);
            return s != null ? s : Resources.Load<Sprite>("Food/" + id);
        }

        // ------------------------------------------------------------------ open / close

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            if (session.OpenRecipes().Count() != pickerCards.Count) FillPicker();   // new dishes opened with 声望
            setCam.enabled = true;
            canvas.gameObject.SetActive(true);
            fade = 0;
            group.alpha = 0;
            if (!session.Stoves[stoveIndex].Unlocked) stoveIndex = 0;
            // start on the dish the oldest order is waiting for, else keep the last choice
            var next = session.Service.Pending().FirstOrDefault();
            if (next.plate != null && (selected == null || session.PendingCount(selected) == 0)) Select(next.plate.Dish);
            else if (selected == null) ShowPicker(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            setCam.enabled = false;
            SetFireLights(false);
            ShowPicker(false);
            canvas.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        void ShowPicker(bool on) => picker.gameObject.SetActive(on);

        // ------------------------------------------------------------------ actions

        Stove ActiveStove => session.Stoves[stoveIndex];
        Burner Picked => burners[stoveIndex];

        void Select(Recipe r)
        {
            selected = r;
            headerDish.sprite = DishSprite(r.Id);
            headerDish.enabled = headerDish.sprite != null;
            headerName.text = r.Name + " ▾";
            LayOutBoard(r);
        }

        IEnumerable<string> Needs(Recipe r) => r.Ingredients.Keys.Concat(r.Seasonings.Keys);

        /// <summary>A block whose wok can take a dish now: open, not cooking, nothing waiting in it for 装盘, not 自动做菜's.</summary>
        bool Free(Burner b) => session.Stoves[b.Index].State(GameSession.NowMs) == StoveState.Idle && session.InWok[b.Index] == null &&
                               !session.AutoStove[b.Index];

        /// <summary>
        /// The wok the chosen dish's next ingredient goes into: the picked one if it is free (and holds nothing of another
        /// dish), else a free one already holding some of this dish, else an empty one, else whichever is free (what of
        /// another dish was in it is taken back out). Null when every open wok is busy.
        /// </summary>
        Burner Target()
        {
            var free = burners.Where(Free).ToList();
            if (free.Count == 0) return null;
            bool Mine(Burner b) => b.PrepDish == selected && b.Prep.Count > 0;
            var picked = free.FirstOrDefault(b => b.Index == stoveIndex);
            if (picked != null && (Mine(picked) || picked.Prep.Count == 0)) return picked;
            return free.FirstOrDefault(Mine) ?? free.FirstOrDefault(b => b.Prep.Count == 0) ?? picked ?? free[0];
        }

        /// <summary>A tap on something on the board: into the wok it goes to (Target, then picked); once everything the
        /// dish needs is in, that wok starts.</summary>
        void TapItem(string id)
        {
            if (selected == null) { ShowPicker(true); return; }
            if (!Needs(selected).Contains(id)) { Toast(Loc.F("{0}不用{1}", selected.Name, session.Data.IngredientName(id)), UIKit.Ink); return; }
            if (session.Pantry.Count(id) < NeedOf(selected, id)) { Toast(Loc.F("{0}没了，开门前去集市买", session.Data.IngredientName(id)), UIKit.Ink); return; }
            var b = Target();
            if (b == null) { Toast(Loc.T("锅都占着，先出锅或装盘"), UIKit.Ink); return; }
            stoveIndex = b.Index;
            if (b.PrepDish != selected) { b.Prep.Clear(); b.PrepDish = selected; }
            b.Prep.Add(id);
            Sound.Play("chop");
            session.Preparing[b.Index] = true;   // 自动做菜 leaves this wok alone
            if (Needs(selected).All(b.Prep.Contains))
            {
                // the storeroom gives the whole dish's worth now, or nothing
                var res = session.StartDish(b.Index, selected, out var shortOf);
                if (res == Stove.StartResult.TierTooLow) Toast(Loc.F("{0}要{1}", selected.Name, CookRules.Name(selected.StoveTier)), UIKit.Ink);
                else if (res == Stove.StartResult.Short)
                    Toast(string.Join(Loc.T("、"), shortOf.Select(session.Data.IngredientName)) + Loc.T("不够了"), UIKit.Ink);
                b.Prep.Clear();
                b.PrepDish = null;
                session.Preparing[b.Index] = false;
            }
        }

        /// <summary>
        /// A tap on a wok or its card: picks it (showing the dish being put together in it, if any); on the picked one,
        /// 出锅 while it cooks and 装盘 once it is out, as the button does. A wok whose needle is in the gold comes out at
        /// once and a finished dish goes onto a tray even before it is picked (with several woks going, a second tap
        /// would miss the gold). A closed block says when it opens.
        /// </summary>
        void TapBurner(int k)
        {
            var b = burners[k];
            var stove = session.Stoves[k];
            long now = GameSession.NowMs;
            if (!stove.Unlocked) { Toast(Loc.F("升到「{0}」开这口灶", OpensAt(k)), UIKit.Ink); return; }
            var st = stove.State(now);
            bool ready = session.InWok[k] != null || st == StoveState.Cooking && CookRules.InGold(stove.Dish.Difficulty, stove.Needle(now));
            if (session.AutoStove[k])
            {   // 自动做菜's: it comes out by itself and goes onto a tray
                stoveIndex = k;
                Toast(Loc.F("这口锅在自动做{0}，到点自己出锅、装盘", stove.Dish?.Name ?? session.InWok[k]?.dish.Name), UIKit.Good);
                return;
            }
            if (k != stoveIndex)
            {
                stoveIndex = k;
                if (ready) TapCook();
                else if (b.PrepDish != null && b.Prep.Count > 0) Select(b.PrepDish);
                return;
            }
            if (ready || st is StoveState.Cooking or StoveState.Burning) TapCook();
            else if (selected == null) ShowPicker(true);
        }

        /// <summary>The 声望 stage that opens block k (its short name: 一级②, 二级 …).</summary>
        string OpensAt(int k)
        {
            var stages = session.Data.Stages;
            var s = stages.FirstOrDefault(x => CookRules.StovesOpen(stages.IndexOf(x)) > k);
            return s == null ? "" : Loc.Stage(s.Id, s.Name);
        }

        /// <summary>The button under the wok: 出锅 while it cooks (judged by the needle; the dish stays in the wok,
        /// finished), then 装盘 (onto a free tray).</summary>
        void TapCook()
        {
            if (session.AutoStove[stoveIndex]) { Toast(Loc.T("这口锅在自动做，到点自己出锅、装盘"), UIKit.Good); return; }
            if (session.InWok[stoveIndex] != null)
            {
                if (!session.Plate(stoveIndex)) Toast(Loc.T("放置区满了，先把菜端出去"), UIKit.Ink);
                else Sound.Play("clink", 0.6f, 1.15f);
                return;
            }
            var s = ActiveStove;
            long now = GameSession.NowMs;
            var st = s.State(now);
            if (st == StoveState.Idle || st == StoveState.Locked)
            {
                bool other = burners.Any(b => b.Index != stoveIndex && (session.InWok[b.Index] != null ||
                                              session.Stoves[b.Index].State(now) is StoveState.Cooking or StoveState.Burning));
                Toast(other ? Loc.T("先点那口锅，再出锅") : selected == null ? Loc.T("先选一道菜") : Loc.T("先把亮起来的食材和调味放进锅里"), UIKit.Ink);
                return;
            }
            var r = session.TakeOut(s);
            if (r.spoiled)
            {   // a bad portion that got past inspection: found now, the dish is lost
                resultText.text = Picked.Result = Loc.T("坏料");
                resultText.color = Picked.ResultColor = Burn;
                resultUntil = Picked.ResultUntil = Time.time + 1.6f;
                Toast(Loc.F("{0}里有验货漏掉的坏料，这份倒掉重做", r.dish.Name), Burn);
                return;
            }
            resultText.text = CookRules.Name(r.q) + (r.q == Quality.Perfect || r.q == Quality.Immortal ? Loc.T("！") : "");
            resultText.color = r.q switch
            {
                Quality.Immortal => UIKit.Hex("#e0a100"),
                Quality.Perfect => UIKit.Hex("#d9861c"),
                Quality.Good => Green,
                Quality.Burnt => Burn,
                _ => UIKit.InkSoft,
            };
            resultUntil = Time.time + 1.6f;
            Picked.Result = resultText.text;
            Picked.ResultColor = resultText.color;
            Picked.ResultUntil = resultUntil;
            if (r.achievement != null) Toast(Loc.F("成就「{0}」", Loc.T(r.achievement)), UIKit.Good);
            if (r.autoUnlocked) Toast(Loc.T("这道菜你已经做熟了。以后点这道菜会自动做，同时最多占两口灶。"), UIKit.Good);
        }

        void TapTray(int i)
        {
            bool discard = trayArmed == i && Time.time < trayArmedUntil;
            var (msg, kept, served) = session.ServeTray(i, discard);
            if (msg == null) return;
            trayArmed = kept ? i : -1;
            trayArmedUntil = Time.time + 1.8f;
            Toast(msg, kept ? UIKit.Ink : served ? UIKit.Good : UIKit.InkSoft);
        }

        void Toast(string msg, Color bg)
        {
            toast.text = msg;
            toastBg.color = new Color(bg.r, bg.g, bg.b, 0.93f);
            var box = (RectTransform)toast.transform.parent;
            box.gameObject.SetActive(true);
            // as tall as its words need (a long English one runs to three lines: it went over its box, 2026-12-01), and up
            // long enough to be read
            float half = Mathf.Max(50f, (toast.preferredHeight + 12f + 24f) / 2f);
            box.offsetMin = new Vector2(box.offsetMin.x, -half);
            box.offsetMax = new Vector2(box.offsetMax.x, half);
            bool cjk = msg.Any(c => c >= 0x3400 && c <= 0x9fff);
            toastUntil = Time.time + Mathf.Clamp(msg.Length * (cjk ? 0.09f : 0.045f), 1.8f, 4.5f);
        }

        // ------------------------------------------------------------------ for the screenshot run

        /// <summary>Choose the oldest ordered dish and put everything it needs into the wok.</summary>
        public bool DemoCookPending()
        {
            var next = session.Service.Pending().FirstOrDefault(x => !session.Trays.Any(t => t?.dish == x.plate.Dish));
            if (next.plate == null) return false;
            Select(next.plate.Dish);
            foreach (var id in Needs(selected).ToList()) TapItem(id);
            return true;
        }

        /// <summary>For the video: choose the oldest ordered dish not already on a tray; null when there is none.</summary>
        public Recipe DemoSelectPending()
        {
            var next = session.Service.Pending().FirstOrDefault(x => !session.Trays.Any(t => t?.dish == x.plate.Dish));
            if (next.plate == null) return null;
            Select(next.plate.Dish);
            return selected;
        }

        /// <summary>For the video: what the chosen dish needs from the board, in order.</summary>
        public List<string> DemoNeeds() => selected == null ? new List<string>() : Needs(selected).ToList();

        /// <summary>For the video: tap one thing on the board (it drops into the wok).</summary>
        public void DemoTap(string id) => TapItem(id);

        /// <summary>For the video: cook any dish at once, its raw ingredients straight into the wok (most dishes'
        /// ingredients have no place on this level's board), on a stove good enough for it.</summary>
        public void DemoShowcase(string dishId)
        {
            var r = session.Data.Recipes.FirstOrDefault(x => x.Id == dishId);
            if (r == null) return;
            Select(r);
            ShowPicker(false);   // as a card picked from it would
            Picked.Prep.Clear();
            Picked.PrepDish = null;
            session.Preparing[stoveIndex] = false;
            ActiveStove.Tier = StoveTier.Advanced;
            ActiveStove.Start(r, GameSession.NowMs);
        }

        /// <summary>For the screenshots: pick block k (as a tap on its wok would) and, given a dish, cook it there at once.</summary>
        public void DemoCookOn(int k, string dishId = null)
        {
            if (k < 0 || k >= burners.Count || !session.Stoves[k].Unlocked) return;
            stoveIndex = k;
            if (dishId != null) DemoShowcase(dishId);
        }

        /// <summary>For the screenshots: choose a dish, as a card picked from the dish list would.</summary>
        public void DemoChoose(string dishId)
        {
            var r = session.Data.Recipes.FirstOrDefault(x => x.Id == dishId);
            if (r == null) return;
            Select(r);
            ShowPicker(false);
        }

        /// <summary>For the screenshots: how many blocks the set has.</summary>
        public int DemoBlocks => burners.Count;

        public bool DemoTraysFull() => session.FreeTray() < 0;

        /// <summary>For the video's run of the other dishes: no order slip, the dishes' names under the woks and the trays in place
        /// of the cards, no badges, no glow or names on the board.</summary>
        public bool DemoQuiet;

        /// <summary>For the video: the wok, and the middle of the trays, on the counter set.</summary>
        public Vector3 DemoWok => Picked.Axis;
        public Vector3 DemoTrays => (traySpots[0].pos + traySpots[traySpots.Count - 1].pos) / 2;
        /// <summary>Where the camera looks for all four woks, a little above the middle of the picture (the shelf out of it).</summary>
        public Vector3 DemoStove => (burners[0].Axis + burners[burners.Count - 1].Axis) / 2 - setCam.transform.up * 0.12f;

        /// <summary>The controls and plaques over the set shown, or left out (only the set and the food on the screen).</summary>
        public void DemoControls(bool on)
        {
            foreach (var rt in controls) rt.gameObject.SetActive(on);
        }

        /// <summary>For the video: the cook camera eased to `dist` metres from `target` along its own view (a close-up),
        /// or back where it stands (dist ≤ 0), over `seconds`.</summary>
        public System.Collections.IEnumerator DemoCloseUp(Vector3 target, float dist, float seconds)
        {
            var tr = setCam.transform;
            Vector3 a = tr.position, b = dist <= 0 ? camHome : target - tr.forward * dist;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                tr.position = Vector3.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t / seconds));
                yield return null;
            }
            tr.position = b;
        }

        /// <summary>For the video: clear the trays quietly (the showcase dishes have nobody to go to).</summary>
        public void DemoClearTrays()
        {
            for (int i = 0; i < GameSession.TrayCount; i++) session.Trays[i] = null;
        }

        public void DemoTakeOut() => TapCook();

        /// <summary>装盘 what is in the wok (the same button, once the dish is out).</summary>
        public void DemoPlate() => TapCook();

        public void DemoServeAll()
        {
            for (int i = 0; i < GameSession.TrayCount; i++) TapTray(i);
        }

        // for the editor recording (GameFlow.PlayFirstDay): what is tapped, and where it is on the screen for its pointer

        /// <summary>The dish of the oldest ordered plate that no dish waiting on a tray is for yet (not chosen); null when
        /// every plate has one. Each tray covers one plate: two 胡饼 ordered and one on a tray leaves one to cook.</summary>
        public Recipe DemoNextPending()
        {
            var onTrays = session.Trays.Where(t => t != null).Select(t => t.Value.dish).ToList();
            foreach (var (_, plate) in session.Service.Pending())
                if (!onTrays.Remove(plate.Dish)) return plate.Dish;
            return null;
        }
        public Recipe DemoSelected => selected;

        /// <summary>For the editor recording: no words on the stove, its 灶台 plaque and the card on each block's front
        /// (a closed one says which stage opens it) left out; the gauge says how the picked wok is doing.</summary>
        public bool DemoNoStoveText
        {
            get => noStoveText;
            set
            {
                noStoveText = value;
                if (stovePlaque) stovePlaque.gameObject.SetActive(!value);
            }
        }
        public void DemoOpenPicker() => ShowPicker(true);
        public void DemoServe(int tray) => TapTray(tray);
        /// <summary>The first tray with a dish on it, or -1.</summary>
        public int DemoFullTray() => System.Array.FindIndex(session.Trays, t => t != null);
        public Vector2 DemoItemPoint(string id) => DemoPointer.Of(items.First(it => it.Id == id).Cell, 0.5f, 0.6f);
        public Vector2 DemoCookButtonPoint() => DemoPointer.Of(cookButton.rectTransform, 0.48f, 0.45f);
        public Vector2 DemoHeaderPoint() => DemoPointer.Of(headerRt, 0.68f, 0.5f);
        public Vector2 DemoCardPoint(string id) => DemoPointer.Of(pickerRts[id], 0.5f, 0.62f);
        public Vector2 DemoTrayPoint(int i) => DemoPointer.Of(trayRts[i], 0.5f, 0.55f);
        public Vector2 DemoBackPoint() => DemoPointer.Of(backRt, 0.5f, 0.45f);

        // for the game demo (GameFlow.PlayGameDemo): several woks at once

        /// <summary>Where a wok is on the screen, and a tap on it (picks it; 出锅 in the gold, 装盘 once the dish is out).</summary>
        public Vector2 DemoWokPoint(int k) => DemoPointer.Of(burners[k].WokRt);
        public void DemoTapWok(int k) => TapBurner(k);

        /// <summary>Is the needle of wok k in the gold band, or in the 仙味 core of it?</summary>
        public bool DemoInGold(int k, bool core = false)
        {
            var s = session.Stoves[k];
            if (s.Dish == null) return false;
            double p = s.Needle(GameSession.NowMs);
            return core ? System.Math.Abs(p - 0.5) <= CookRules.ImmortalHalfWidth : CookRules.InGold(s.Dish.Difficulty, p);
        }

        /// <summary>Is the needle of the picked wok well away from the gold band?</summary>
        public bool DemoNeedleFarOff() => ActiveStove.Dish != null && System.Math.Abs(ActiveStove.Needle(GameSession.NowMs) - 0.5) > 0.3;

        /// <summary>The 自动装盘 switch: where it is, and a tap on it.</summary>
        public Vector2 DemoAutoPlatePoint() => DemoPointer.Of(autoPlateBg.rectTransform);
        public void DemoToggleAutoPlate() => session.AutoPlate = !session.AutoPlate;

        /// <summary>Is a wok free for the next thing tapped on the board?</summary>
        public bool DemoHasFreeWok => Target() != null;

        /// <summary>One showcase dish off its tray, to make room for the next.</summary>
        public void DemoClearTray(int i) => session.Trays[i] = null;

        // ------------------------------------------------------------------ per frame

        void LateUpdate()
        {
            if (IsOpen) UpdatePins();
        }

        void Update()
        {
            if (!IsOpen) return;
            float t = Time.time;
            if (fade < 1) { fade = Mathf.Min(1, fade + Time.deltaTime / 0.18f); group.alpha = fade; }
            if (toast.transform.parent.gameObject.activeSelf && t > toastUntil) toast.transform.parent.gameObject.SetActive(false);
            long now = GameSession.NowMs;

            UpdateOrders(now);
            foreach (var (r, pending, auto, info) in pickerCards)
            {
                int n = session.PendingCount(r);
                pending.text = n > 0 ? Loc.F("待做 {0}", n) : "";
                auto.text = Loc.T("自动做 ") + session.Book.Progress(r);
                int can = session.Pantry.Portions(r);   // what the storeroom holds of it
                info.text = can > 0 ? Loc.F("{0:0.#}秒·{1}文·够做 {2} 份", r.CookMs / 1000f, r.Price / 100, can)
                                    : Loc.T("缺") + string.Join(Loc.T("、"), session.Pantry.Short(r).Select(session.Data.IngredientName));
                info.color = can > 0 ? UIKit.InkSoft : Burn;
            }

            // board: what the chosen dish needs lights up while a wok is free for it; what is in that wok is ticked
            var into = selected != null ? Target() : null;
            var needs = into != null ? Needs(selected).ToHashSet() : new HashSet<string>();
            var inWok = into != null && into.PrepDish == selected ? into.Prep : new HashSet<string>();
            UpdateRecipe(inWok, now);
            foreach (var it in items)
            {
                int have = session.Pantry.Count(it.Id);
                bool need = needs.Contains(it.Id), added = inWok.Contains(it.Id), gone = !added && have < NeedOf(selected, it.Id);
                if (it.Food) it.Food.SetActive(have > 0 || added);   // none left: its place stands empty
                it.Ring.enabled = need && !added && !gone && !DemoQuiet;
                it.Ring.transform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(t * 5f));
                it.Check.enabled = added;
                it.Cg.alpha = gone ? 0.75f : need ? (added ? 0.55f : 1f) : 0.55f;
                it.Name.transform.parent.gameObject.SetActive(!DemoQuiet);
                it.Name.text = $"{session.Data.IngredientName(it.Id)} {have}";
                it.Name.color = gone ? Burn : UIKit.Ink;
            }

            // trays: the 3D dish on each (burnt dishes stay as they were, darkened by the UI badge)
            for (int i = 0; i < trays.Count; i++)   // (not while the dish is still flying there from the wok)
            {
                var want = t < trayLandAt[i] ? null : session.Trays[i]?.dish.Id;
                if (want == trayModelIds[i]) continue;
                DestroyFood(trayModels[i]);
                trayModels[i] = want == null ? null : SpawnOnTray(want, i);
                trayModelIds[i] = want;
            }
            for (int i = 0; i < trays.Count; i++)
            {
                var (dish, label, badge, badgeText) = trays[i];
                var tray = session.Trays[i];
                dish.enabled = tray != null;
                badge.enabled = badgeText.enabled = tray != null && !DemoQuiet;
                label.transform.parent.gameObject.SetActive(tray != null);
                if (tray == null) continue;
                var (rec, q, _) = tray.Value;
                dish.sprite = DishSprite(rec.Id);
                dish.enabled = false;   // the 3D dish sits on the tray instead
                dish.color = q == Quality.Burnt ? new Color(0.35f, 0.3f, 0.28f) : Color.white;
                badgeText.text = CookRules.Name(q);
                badge.color = q switch { Quality.Burnt => Burn, Quality.Underdone => UIKit.InkSoft, _ => Green };
                var target = session.Service.Pending().FirstOrDefault(x => x.plate.Dish.Id == rec.Id);
                label.text = DemoQuiet ? rec.Name : q == Quality.Burnt ? Loc.T("点击倒掉") : target.plate != null ? Loc.F("端给 {0} 号桌", target.party.Table + 1) : Loc.T("没人点");
                var labelRt = (RectTransform)label.transform.parent;
                labelRt.anchorMin = new Vector2(DemoQuiet ? 0.14f : -0.05f, -0.34f);
                labelRt.anchorMax = new Vector2(DemoQuiet ? 0.86f : 1.05f, -0.04f);
                label.fontSize = DemoQuiet ? Mathf.RoundToInt(Mathf.Clamp(labelRt.rect.height * 0.45f, 18f, 34f)) : 20;
            }

            // every block: what is in its wok, its fire and lid, the steam, its card
            foreach (var b in burners) UpdateBurner(b, now, t);
            SetFireLights(true);
            UpdateFlight();

            // the picked block: the gauge and the button
            var s = ActiveStove;
            var st = s.State(now);
            bool cooking = st is StoveState.Cooking or StoveState.Burning;
            var done = session.InWok[stoveIndex];
            UpdateGauge(s, st, now);
            resultText.enabled = t < resultUntil;

            cookButton.color = done != null ? Gold : cooking ? Green : UIKit.Locked;
            cookButtonText.text = done != null ? Loc.T("装盘") : Loc.T("出锅");
            autoPlateText.text = session.AutoPlate ? Loc.T("自动装盘 ✓") : Loc.T("自动装盘");
            autoPlateBg.color = session.AutoPlate ? UIKit.Hex("#cfe3a8") : PlaqueWood;
        }

        /// <summary>
        /// One block of the stove this frame: the lid on and the fire out while it is closed, the fire burning higher while
        /// it cooks, the picked wok glowing a little; in its wok (3D) the raw ingredients as they are tapped in, tossed
        /// about while the dish cooks, and from 出锅 the finished dish until 装盘 flies it to a tray; the glow of its fire,
        /// the steam over it, and its card.
        /// </summary>
        void UpdateBurner(Burner b, long now, float t)
        {
            var stove = session.Stoves[b.Index];
            var st = stove.State(now);
            bool open = stove.Unlocked, cooking = st is StoveState.Cooking or StoveState.Burning;
            var done = session.InWok[b.Index];
            foreach (var r in b.Lid) r.enabled = !open;
            if (b.FireCard)
            {
                // with the particle flames the painted fire is the dark mouth behind them, its logs glowing dimly
                float lit = b.FireFx.Length > 0 ? (!open ? 0.2f : cooking ? 0.5f : 0.4f) : !open ? 0.32f : cooking ? 1f : 0.78f;
                b.FireCard.GetPropertyBlock(mpb);
                mpb.SetColor(TintId, new Color(lit, lit, lit, 1f));
                mpb.SetFloat(FlickerId, cooking ? 1f : open ? 0.35f : 0f);
                b.FireCard.SetPropertyBlock(mpb);
            }
            float glow = open && b.Index == stoveIndex && burners.Count(x => session.Stoves[x.Index].Unlocked) > 1
                ? 0.14f + 0.08f * Mathf.Sin(t * 4f) : 0f;
            foreach (var r in b.Wok)
            {
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(HighlightId, glow);
                r.SetPropertyBlock(mpb);
            }

            var raw = cooking ? stove.Dish.Ingredients.Keys.ToList()
                : st == StoveState.Idle && done == null && b.PrepDish != null
                    ? b.PrepDish.Ingredients.Keys.Where(b.Prep.Contains).ToList() : new List<string>();
            UpdateRaw(b, raw, cooking, st == StoveState.Burning, t);
            UpdateDone(b, done, t);

            // the firebox: the coals glow while the block is open, the modelled flames burn only without the particle fire,
            // and the firelight wavers in it, low while the block only stands open, high while it cooks
            foreach (var r in b.Flames) r.enabled = open && b.FireFx.Length == 0;
            foreach (var r in b.Embers) r.enabled = open;
            if (b.InBox && b.Index < fireLights.Length)
            {
                float heat = !open ? 0f : cooking ? 1f : 0.5f;
                heat *= 0.75f + 0.25f * Mathf.PerlinNoise(t * 7f, b.Index * 3.7f);
                var at = b.Hearth + Vector3.up * 0.1f;
                fireLights[b.Index] = new Vector4(at.x, at.y, at.z, heat * 1.6f);
            }
            b.Glow.color = new Color(1f, 0.62f, 0.2f, cooking && b.FireFx.Length == 0 && !b.InBox ? 0.14f + 0.06f * Mathf.Sin(t * 9f + b.Index) : 0f);   // (the flat glow only on a painted mouth without the particle fire)
            b.Glow.transform.localScale = Vector3.one * (cooking ? 1.1f + 0.08f * Mathf.Sin(t * 13f + b.Index) : 1f);
            bool puff = done != null && t - b.DoneSince < 0.8f;   // a burst of steam as the dish comes out
            // the particles: the fire low while the block only stands open, high while it cooks; the 锅气 while it cooks,
            // thick and dark as it burns, a burst at 出锅
            Rate(b.FireFx, b.FireRates, !open ? 0f : cooking ? 1f : 0.35f);
            Rate(b.SmokeFx, b.SmokeRates, st == StoveState.Burning ? 1.7f : puff ? 1.4f : cooking ? 0.85f : done != null ? 0.25f : 0f);
            foreach (var ps in b.SmokeFx)
            {
                var m = ps.main;
                m.startColor = st == StoveState.Burning ? new Color(0.3f, 0.28f, 0.27f, 0.9f) : new Color(1f, 0.98f, 0.95f, 0.75f);
            }
            for (int i = 0; i < b.Steam.Count && b.SmokeFx.Length > 0; i++) b.Steam[i].color = Color.clear;   // (the 2D steam, kept for a copy without the FX)
            for (int i = 0; i < b.Steam.Count && b.SmokeFx.Length == 0; i++)
            {
                float ph = (t * (puff ? 1.4f : 0.6f) + i / 3f + b.Index * 0.29f) % 1f;
                float a = puff ? 0.6f : done != null ? 0.18f : !cooking ? 0 : st == StoveState.Burning ? 0.55f : 0.35f;
                b.Steam[i].color = st == StoveState.Burning ? new Color(0.35f, 0.33f, 0.32f, a * (1 - ph)) : new Color(1, 1, 1, a * (1 - ph));
                b.Steam[i].rectTransform.anchoredPosition = new Vector2(Mathf.Sin(t * 2 + i) * 5f, ph * 50f);
            }
            UpdateCard(b, stove, st, done, now, t);
            string dishName = DemoQuiet ? stove.Dish?.Name ?? done?.dish.Name : null;
            b.NameTag.gameObject.SetActive(dishName != null);
            if (dishName != null)
            {   // for a moment after 出锅, how it came out
                bool result = t < b.ResultUntil;
                b.NameText.text = result ? b.Result : dishName;
                b.NameText.color = result ? b.ResultColor : UIKit.Ink;
            }
        }

        /// <summary>
        /// The card over a wok: closed (and the stage that opens it), empty, the dish going in (how much of it is in),
        /// cooking (its name over a small 火候 bar, the card turning gold while the needle is in the band), burnt, or out
        /// and waiting for 装盘; for a moment after 出锅 the result. The picked block's card is edged in gold.
        /// </summary>
        void UpdateCard(Burner b, Stove stove, StoveState st, (Recipe dish, Quality q, long atMs, bool premium)? done, long now, float t)
        {
            b.CardBg.gameObject.SetActive(!noStoveText);
            if (noStoveText) return;
            string text;
            Color bg = UIKit.Paper, fg = UIKit.Ink;
            bool bar = false;
            bool auto = session.AutoStove[b.Index];
            if (!stove.Unlocked) { text = Loc.F("「{0}」开", Loc.English ? OpensAt(b.Index).Replace("Level ", "Lv ") : OpensAt(b.Index)); bg = UIKit.Locked; fg = UIKit.InkSoft; }   // ("From Lv 1-2" on the small card)
            else if (auto && done is { } ad) { text = Loc.F("自动·{0}·等托盘", ad.dish.Name); bg = UIKit.Hex("#dbe8c3"); }
            else if (auto && st == StoveState.Cooking)
            {
                text = Loc.F("自动·{0}", stove.Dish.Name);
                bg = UIKit.Hex("#dbe8c3");
                bar = true;
                long left = stove.ReadyMs - now, all = stove.Dish.CookMs;
                b.Gold.rectTransform.anchorMin = new Vector2(0.94f, 0);      // auto-cook's bar fills up to its time
                b.Gold.rectTransform.anchorMax = new Vector2(1f, 1);
                float k = Mathf.Clamp01(1f - left / (float)Mathf.Max(1, all));
                b.Tick.rectTransform.anchorMin = new Vector2(k, -0.35f);
                b.Tick.rectTransform.anchorMax = new Vector2(k, 1.35f);
            }
            else if (t < b.ResultUntil) { text = b.Result; bg = b.ResultColor; fg = Color.white; }
            else if (done is { } d) { text = Loc.F("{0}·装盘", d.dish.Name); bg = Gold; }
            else if (st == StoveState.Burning) { text = Loc.T("糊了！"); bg = Burn; fg = Color.white; }
            else if (st == StoveState.Cooking)
            {
                text = stove.Dish.Name;
                bar = true;
                double p = stove.Needle(now);
                float w = (float)CookRules.GoldHalfWidth(stove.Dish.Difficulty);
                b.Gold.rectTransform.anchorMin = new Vector2(0.5f - w, 0);
                b.Gold.rectTransform.anchorMax = new Vector2(0.5f + w, 1);
                b.Tick.rectTransform.anchorMin = new Vector2((float)p, -0.35f);
                b.Tick.rectTransform.anchorMax = new Vector2((float)p, 1.35f);
                if (CookRules.InGold(stove.Dish.Difficulty, p)) bg = UIKit.Hex("#f7dc94");
            }
            else if (b.PrepDish != null && b.Prep.Count > 0) text = $"{b.PrepDish.Name} {b.Prep.Count}/{Needs(b.PrepDish).Count()}";
            else { text = Loc.T("空着"); fg = UIKit.InkSoft; }
            b.CardText.text = text;
            b.CardText.color = fg;
            b.CardBg.color = bg;
            var tr = b.CardText.rectTransform;
            tr.anchorMin = new Vector2(tr.anchorMin.x, bar ? 0.36f : 0f);
            b.Bar.gameObject.SetActive(bar);
            bool picked = b.Index == stoveIndex && stove.Unlocked;
            b.CardEdge.effectColor = picked ? UIKit.Hex("#d9861c") : new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.45f);
            b.CardEdge.effectDistance = picked ? new Vector2(3, -3) : new Vector2(1.5f, -1.5f);
        }

        // ------------------------------------------------------------------ the wok

        /// <summary>The wok's inside as build_cook_view.py turns it, (distance from its axis, height over its bottom), in
        /// metres for a wok 0.36 m across its outside radius; each block's wok is measured against it (MeasureSet).</summary>
        static readonly Vector2[] WokProfile = { new(0f, 0f), new(0.16f, 0.02f), new(0.31f, 0.11f), new(0.345f, 0.155f) };
        const int MaxRawPieces = 9;   // pieces in a wok at once
        readonly List<Bounds> trayRooms = new();   // the inside of each tray, its floor at the bottom
        Bounds boardRoom;
        JObject rawPieces;            // Resources/raw_pieces.json (build_raw.py): per ingredient, its pieces

        /// <summary>
        /// The fire in each block's fire mouth and the 锅气 over its wok, as particles (the user's ask, 2026-11-28): the calm
        /// fire and the bright smoke of Real Fire &amp; Smoke, an Asset Store package licensed for project1, copied into
        /// Resources/FX and kept out of the public repository (.git/info/exclude). A copy without it keeps the painted fire
        /// cards and the 2D steam it had before.
        /// </summary>
        void BuildFx(Vector3 camForward)
        {
            var fire = Resources.Load<GameObject>("FX/FireCalm");
            var smoke = Resources.Load<GameObject>("FX/SmokeBright");
            if (!fire && !smoke) return;
            var into = Vector3.ProjectOnPlane(camForward, Vector3.up).normalized;   // into the stove, away from the camera
            foreach (var b in burners)
            {
                // on the logs in its firebox (an older set: in the painted mouth, in front of its painted fire); no halo, smoke
                // or sparks, which would show through the bricks and the stove top
                if (fire)
                    b.FireFx = Place(fire, $"Fire{b.Index}", b.InBox ? b.Hearth : b.Fire - into * 0.04f - Vector3.up * 0.1f,
                                     (b.InBox ? BoxFireScale : FireScale) * b.K, out b.FireRates, "Glow", "Smoke", "SimpleEmbers");
                if (smoke)
                {
                    b.SmokeFx = Place(smoke, $"WokSmoke{b.Index}", b.Axis + Vector3.up * 0.2f * b.K, SmokeScale * b.K, out b.SmokeRates);
                    foreach (var r in b.SmokeFx.Select(ps => ps.GetComponent<ParticleSystemRenderer>()).Where(r => r))
                    {
                        // the 锅气 whiter than the package's grey wisps (a copy of its material, shared by the four woks)
                        if (!steamMat)
                        {
                            steamMat = new Material(r.sharedMaterial) { name = "WokSteam" };
                            if (steamMat.HasProperty("_BaseColor")) steamMat.SetColor("_BaseColor", new Color(1.7f, 1.68f, 1.64f, 1f));
                        }
                        r.sharedMaterial = steamMat;
                    }
                }
            }
        }

        const float FireScale = 0.65f, SmokeScale = 0.38f;   // the effects' size against the stove (FireCalm is a campfire)
        const float BoxFireScale = 0.8f;                      // in a firebox: as wide as its opening lets show
        Material steamMat;

        /// <summary>An effect put in the set (scaled with it, in its layer), all its emitters' rates noted, none emitting yet;
        /// the parts named in `drop` left out.</summary>
        ParticleSystem[] Place(GameObject prefab, string name, Vector3 at, float scale, out float[] rates, params string[] drop)
        {
            var go = Instantiate(prefab, setRoot);
            go.name = name;
            foreach (var part in go.GetComponentsInChildren<Transform>(true).Where(t => t != go.transform && drop.Contains(t.name)).ToList())
                DestroyImmediate(part.gameObject);
            go.transform.position = at;
            go.transform.rotation = prefab.transform.localRotation;   // as made: both lie on their backs (-90° about x), emitting up their z
            go.transform.localScale = Vector3.one * scale / Mathf.Max(1e-4f, setRoot.lossyScale.x);
            foreach (var tr in go.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = setRoot.gameObject.layer;
            var ps = go.GetComponentsInChildren<ParticleSystem>(true);
            rates = new float[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                var main = ps[i].main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;   // the whole effect at the set's size
                main.playOnAwake = true;
                rates[i] = ps[i].emission.rateOverTimeMultiplier;
                var em = ps[i].emission;
                em.rateOverTimeMultiplier = 0f;
            }
            return ps;
        }

        /// <summary>The effect's emitters at k times their own rate (0: none new; those in the air go on and fade).</summary>
        static void Rate(ParticleSystem[] ps, float[] rates, float k)
        {
            for (int i = 0; i < ps.Length; i++)
            {
                if (!ps[i]) continue;
                var em = ps[i].emission;
                em.rateOverTimeMultiplier = rates[i] * k;
                if (k > 0 && !ps[i].isPlaying) ps[i].Play();
            }
        }

        /// <summary>The woks and the trays measured from the set itself, so that the food is fitted into them; each block's
        /// wok, lid and fire mouth found by name.</summary>
        void MeasureSet()
        {
            var rends = setRoot.GetComponentsInChildren<Renderer>(true);
            Renderer Find(string n) => rends.FirstOrDefault(r => r.name == n);
            foreach (var bl in burners)
            {
                int k = bl.Index;
                var wok = Find("Wok" + k) ?? (k == 0 ? Find("Wok") : null);
                if (wok)
                {
                    var b = wok.bounds;
                    bl.K = b.extents.x / 0.36f;
                    bl.Axis = new Vector3(b.center.x, b.min.y + 0.02f * bl.K, b.center.z);
                }
                else bl.Axis = bl.Spot - Vector3.up * 0.04f;
                bl.Wok = rends.Where(r => r == wok || r.name.StartsWith($"WokHandle{k}_")).ToArray();
                bl.Lid = rends.Where(r => r.name == "Lid" + k).ToArray();
                bl.FireCard = Find("FireMouth" + k) ?? (k == 0 ? Find("FireMouth") : null);
                bl.Flames = rends.Where(r => r.name.StartsWith($"Flame{k}_")).ToArray();
                bl.Embers = rends.Where(r => r.name.StartsWith($"Ember{k}_") || r.name == "Coals" + k).ToArray();
                // a plate over its opening, only in the sun's shadow map: the kitchen's sun comes from the front and would
                // light the firebox to its back; in its shade it is dark, lit by its own fire
                var shade = Find("FireboxShade" + k);
                if (shade) shade.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            var view = Find("Sky");   // (the painted view out of the window: the sun shines in through it)
            if (view) view.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < GameSession.TrayCount; i++)
            {
                var tr = Find("Tray" + i);
                trayRooms.Add(tr ? Room(tr.bounds, 0.04f) : new Bounds(traySpots[i].pos + Vector3.up * 0.25f, new Vector3(0.46f, 0.5f, 0.33f)));
            }
            var bd = Find("Board");
            boardRoom = bd ? Room(bd.bounds, 0.035f) : new Bounds(Vector3.zero, Vector3.zero);
            var json = Resources.Load<TextAsset>("raw_pieces");
            rawPieces = json ? JObject.Parse(json.text) : new JObject();
        }

        /// <summary>The room inside a tray (its rims `rim` wide), its floor the tray's top.</summary>
        static Bounds Room(Bounds tray, float rim) =>
            new(new Vector3(tray.center.x, tray.max.y + 0.25f, tray.center.z),
                new Vector3(tray.size.x - 2 * rim, 0.5f, tray.size.z - 2 * rim));

        /// <summary>How high a wok's inside is this far from its axis, over its bottom.</summary>
        static float WokHeight(Burner bl, float r)
        {
            r = Mathf.Abs(r) / bl.K;
            for (int i = 1; i < WokProfile.Length; i++)
                if (r <= WokProfile[i].x)
                {
                    var a = WokProfile[i - 1];
                    var b = WokProfile[i];
                    return Mathf.Lerp(a.y, b.y, (r - a.x) / (b.x - a.x)) * bl.K;
                }
            return WokProfile[WokProfile.Length - 1].y * bl.K;
        }

        /// <summary>How many pieces of an ingredient go into the wok, and whether it goes in whole (a fish, a crab);
        /// none for what has no piece of its own (the seasonings, cooked into the dish unseen).</summary>
        (int count, bool whole) RawCount(string id)
        {
            var e = rawPieces[id];
            if (e == null) return (Resources.Load<GameObject>("FoodModels/RAW_" + id) ? 3 : 0, false);
            int n = e["count"] != null ? (int)e["count"] : 3;
            float size = e["size"] != null ? (float)e["size"] : 0.05f;
            return (Mathf.Max(1, n), n == 1 && size >= 0.15f);
        }

        /// <summary>A raw piece for the wok (Resources/FoodModels/RAW_&lt;id&gt;: one closed, solid piece, true to
        /// size, its pivot at its foot), as big as it is.</summary>
        GameObject SpawnRaw(Burner bl, string id)
        {
            var prefab = Resources.Load<GameObject>("FoodModels/RAW_" + id);
            if (prefab == null) return null;
            var go = Instantiate(prefab, bl.Axis, prefab.transform.rotation, setRoot);
            go.name = "Raw_" + id;
            return go;
        }

        /// <summary>One raw piece in the wok: which it is, how big it is made, where it rests (on the wok's inside,
        /// leaning with it), how high it stands (it turns about its middle in the air), the level axis it turns over
        /// about and how far it swings out from it, and its seed (its hops are out of step with the others').</summary>
        class RawPiece
        {
            public GameObject go;
            public string id;
            public int j;              // which of its ingredient's pieces
            public bool whole;         // a whole fish or crab, in the middle
            public float reach0;       // how far it reaches from its middle, as big as it is
            public Vector3 scale0;     // its scale then
            public float reach;        // how far it reaches in the wok
            public Vector3 home;
            public Quaternion pose;
            public float half;
            public Vector3 roll;
            public float swing;
            public int seed;
        }

        /// <summary>
        /// The raw ingredients laid out in the wok, each ingredient as its pieces (raw_pieces.json; at most
        /// MaxRawPieces in all), each as big as it is, made larger so that it reads in the kitchen's view: a whole
        /// fish or crab a little larger, in the middle; the small pieces (a chunk of pork, a chili, a leaf) two and a
        /// half times, no bigger than the wok can toss, round it on a ring, each given room along the ring for its own
        /// width, the ingredients mixed. If they would crowd past the wok's floor, all the small ones are made a little
        /// smaller alike. Each rests on the wok's curved inside, leaning with it and lifted where the curve rises under
        /// its ends, so that nothing goes through the wok or through another piece. Pieces already in the wok move
        /// over as others come.
        /// </summary>
        void LayOutRaw(Burner bl, List<string> ids)
        {
            var raw = bl.Raw;
            float wokK = bl.K;
            var wokAxis = bl.Axis;
            float WokHeight(float r) => CookingScreen.WokHeight(bl, r);
            var want = ids.Select(id => (id, c: RawCount(id))).Where(w => w.c.count > 0)
                          .Select(w => (w.id, n: w.c.count, w.c.whole)).ToList();
            while (want.Sum(w => w.n) > MaxRawPieces && want.Any(w => w.n > 1))   // the most plentiful give way first
            {
                int k = want.FindIndex(w => w.n == want.Max(x => x.n));
                want[k] = (want[k].id, want[k].n - 1, want[k].whole);
            }
            var old = raw.ToList();
            raw.Clear();
            foreach (var w in want)
                for (int j = 0; j < w.n; j++)
                {
                    var p = old.FirstOrDefault(o => o.go && o.id == w.id && o.j == j);
                    if (p != null) { old.Remove(p); raw.Add(p); continue; }
                    var go = SpawnRaw(bl, w.id);
                    if (go == null) continue;
                    raw.Add(new RawPiece
                    {
                        go = go, id = w.id, j = j, whole = w.whole, seed = j + 16 * ((w.id.GetHashCode() & 0x7fff) % 97),
                        reach0 = Mathf.Max(FoodFit.Footprint(go).reach, 1e-3f), scale0 = go.transform.localScale,
                    });
                }
            foreach (var o in old)
                if (o.go) Destroy(o.go);

            var wholes = raw.Where(p => p.whole).ToList();
            var small = raw.Where(p => !p.whole).OrderBy(p => p.j).ThenBy(p => p.id).ToList();   // mixed round the ring
            foreach (var p in wholes) p.reach = Mathf.Min(p.reach0 * 1.3f, (wholes.Count == 1 ? 0.17f : 0.11f) * wokK);
            foreach (var p in small) p.reach = Mathf.Min(p.reach0 * 2.6f, 0.075f * wokK);
            // the ring: clear of what lies in the middle, long enough for every piece and the gaps, within the floor
            float gap = 0.012f * wokK, rMax = 0.25f * wokK, ring = 0f;
            float inner = wholes.Count == 0 ? 0f : wholes.Count == 1 ? wholes[0].reach : 0.09f * wokK + wholes.Max(p => p.reach);
            if (small.Count > 1 || small.Count == 1 && wholes.Count > 0)
            {
                float most = small.Max(p => p.reach), across = small.Sum(p => 2 * p.reach);
                float k = Mathf.Clamp(Mathf.Min((rMax - inner - gap) / most, (2 * Mathf.PI * rMax - small.Count * gap) / across), 0.3f, 1f);
                foreach (var p in small) p.reach *= k;
                ring = Mathf.Max(inner + most * k + gap, (across * k + small.Count * gap) / (2 * Mathf.PI));
            }

            void Place(RawPiece p, float r, float ang)
            {
                var go = p.go;
                bool fresh = p.half == 0f;   // just spawned: it drops in from above
                go.transform.localScale = p.scale0 * (p.reach / p.reach0);
                var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                // the wok's inside here: its height, its slope and its normal; the piece leans with it
                float h = WokHeight(r), slope = (WokHeight(r + 0.005f) - WokHeight(Mathf.Max(r - 0.005f, 0f))) / 0.01f;
                var n = (Vector3.up - dir * slope).normalized;
                p.pose = fresh ? Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0, p.seed * 47f % 360f, 0) * go.transform.rotation
                               : Quaternion.FromToRotation(p.pose * Vector3.up, n) * p.pose;
                // lifted where the wok's curve rises above the slope under the piece's ends (its inside is convex)
                float lift = 0f;
                for (float s = -p.reach; s <= p.reach; s += p.reach / 6f)
                    lift = Mathf.Max(lift, WokHeight(r + s) - (h + slope * s));
                p.home = wokAxis + dir * r + Vector3.up * h + n * (lift + 0.004f);
                // posed where it rests: how high it stands, and how it turns over in the air
                var was = (go.transform.position, go.transform.rotation);
                go.transform.SetPositionAndRotation(p.home, p.pose);
                p.half = (FoodFit.Bounds(go).max.y - FoodFit.Footprint(go).bottom) / 2;
                if (p.whole)
                {   // a whole fish or crab rolls over about its length, as it is turned in a wok
                    var hull = FoodFit.Hull(go);
                    Vector2 q0 = Vector2.zero, q1 = Vector2.right;
                    float best = -1f;
                    for (int i = 0; i < hull.Count; i++)
                        for (int k = i + 1; k < hull.Count; k++)
                        {
                            float d = (hull[i] - hull[k]).sqrMagnitude;
                            if (d > best) { best = d; q0 = hull[i]; q1 = hull[k]; }
                        }
                    var along = (q1 - q0).normalized;
                    var side = new Vector2(-along.y, along.x);
                    float wide = 0f;
                    foreach (var q in hull) wide = Mathf.Max(wide, Mathf.Abs(Vector2.Dot(q - (q0 + q1) / 2, side)));
                    p.roll = new Vector3(along.x, 0f, along.y);
                    p.swing = Mathf.Sqrt(wide * wide + p.half * p.half);
                }
                else
                {   // a small piece turns about the way out from the wok's middle: its ends move along the ring, neither
                    // into the wok's rising side nor out to a neighbour (in the middle: any level way)
                    p.roll = r > 0.001f ? dir : Quaternion.Euler(0, p.seed * 31f, 0) * Vector3.right;
                    p.swing = Mathf.Max(p.reach, p.half);
                }
                if (fresh) go.transform.position = p.home + Vector3.up * 0.35f;   // dropped in from above
                else go.transform.SetPositionAndRotation(was.Item1, was.Item2);
            }
            for (int i = 0; i < wholes.Count; i++)
                Place(wholes[i], wholes.Count == 1 ? 0f : 0.09f * wokK, i * Mathf.PI);
            // round the ring, each piece an arc as wide as it is, what is left over shared out between them
            float spare = ring > 0f ? 2 * Mathf.PI - small.Sum(p => (2 * p.reach + gap) / ring) : 0f;
            float at = 0.6f;
            foreach (var p in small)
            {
                float arc = ring > 0f ? (2 * p.reach + gap) / ring + Mathf.Max(spare, 0f) / small.Count : 0f;
                Place(p, ring, at + arc / 2);
                at += arc;
            }
        }

        /// <summary>The raw ingredients in the wok: each piece drops in when its ingredient is added; while the dish
        /// cooks they are stir-fried, hopping up in turn, turning over in the air (solid pieces, so every side is
        /// real), each hop high enough for it to turn right over clear of the wok, and landing back where they lay.</summary>
        void UpdateRaw(Burner bl, List<string> ids, bool tossing, bool burning, float t)
        {
            var key = string.Join(",", ids);
            if (key != bl.RawKey)
            {
                LayOutRaw(bl, ids);
                bl.RawKey = key;
            }
            float wokK = bl.K;
            float T = burning ? 1.3f : 0.9f;   // one hop; slower once it burns
            foreach (var p in bl.Raw)
            {
                if (!p.go) continue;
                var tr = p.go.transform;
                if (!tossing)
                {   // dropping in, then lying still
                    tr.rotation = p.pose;
                    tr.position = Vector3.Lerp(tr.position, p.home, 1f - Mathf.Exp(-Time.deltaTime * 12f));
                    continue;
                }
                float ph = t / T + p.seed * 0.137f;
                int hop = Mathf.FloorToInt(ph);
                float tau = ph - hop, air = 0.6f;
                bool over = (p.seed + hop) % 2 == 0;   // a whole turn every other hop, else it rocks
                float h = 0f, e = 1f;
                if (tau < air)
                {
                    float s = tau / air;
                    float top = (0.07f + 0.025f * ((p.seed + hop) % 3)) * wokK;
                    if (over) top = Mathf.Max(top, 1.3f * p.swing + 0.012f * wokK);   // its ends swing out as far as that
                    h = top * 4f * s * (1 - s);
                    e = s * s * (3 - 2 * s);
                }
                float spin = tau < air ? (over ? 360f * e : 30f * Mathf.Sin(tau / air * Mathf.PI)) : 0f;
                var turn = Quaternion.AngleAxis(p.seed % 2 == 0 ? spin : -spin, p.roll);
                var up = p.pose * Vector3.up * p.half;   // from its foot to its middle
                tr.rotation = turn * p.pose;
                tr.position = p.home + up + Vector3.up * h - turn * up;
            }
        }

        /// <summary>From 出锅 until 装盘: the finished dish in the wok (SM_&lt;dish&gt;_wok), scaled to fit inside it and bent
        /// to the curve of its inside so that nothing goes through it, popping in as the raw pieces go.</summary>
        void UpdateDone(Burner bl, (Recipe dish, Quality q, long atMs, bool premium)? done, float t)
        {
            string id = done == null ? null : done.Value.dish.Id + "_wok";
            if (id != bl.DoneId)
            {
                DestroyFood(bl.Done);
                bl.Done = id == null ? null : SpawnFood(id, bl.Axis, bl.Scale, 0) ?? SpawnFood(done.Value.dish.Id, bl.Axis, bl.Scale, 0);
                if (bl.Done)
                {
                    var f = FoodFit.Footprint(bl.Done);
                    float fit = 0.24f * bl.K;   // its reach: well inside the wok's wall
                    if (f.reach > fit) FoodFit.ScaleAbout(bl.Done, f.middle, fit / f.reach);
                    f = FoodFit.Footprint(bl.Done);
                    bl.Done.transform.position += new Vector3(bl.Axis.x - f.middle.x, bl.Axis.y + 0.004f - f.bottom, bl.Axis.z - f.middle.z);
                    FoodFit.BendInto(bl.Done, bl.Axis, r => WokHeight(bl, r));
                    bl.DoneScale = bl.Done.transform.localScale;
                }
                bl.DoneId = id;
                bl.DoneSince = t;
            }
            if (!bl.Done) return;
            float u = t - bl.DoneSince;   // swells in, overshoots a little and settles
            float k = u < 0.12f ? Mathf.Lerp(0.55f, 1.06f, u / 0.12f)
                : u < 0.45f ? Mathf.Lerp(1.06f, 1f, (u - 0.12f) / 0.33f) : 1f;
            bl.Done.transform.localScale = bl.DoneScale * k;
        }

        /// <summary>Destroys a placed dish and the bent copies of its meshes.</summary>
        static void DestroyFood(GameObject go)
        {
            if (!go) return;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                if (mf.sharedMesh && mf.sharedMesh.name.EndsWith("(bent)")) Destroy(mf.sharedMesh);
            Destroy(go);
        }

        /// <summary>A dish on tray i: as big as the tray's inside holds (made smaller if it is bigger, larger if it is
        /// smaller, so that every dish reads alike), resting on its floor, clear of its rims.</summary>
        GameObject SpawnOnTray(string id, int i)
        {
            var go = SpawnFood(id, trayRooms[i].center, traySpots[i].scale * 0.85f, 0);
            if (go) FoodFit.FitIn(go, trayRooms[i], grow: 1.6f);
            return go;
        }

        /// <summary>装盘: the dish flies from its wok to its tray in an arc, growing into its plate.</summary>
        void OnPlated(int stove, int tray)
        {
            if (!IsOpen || stove >= burners.Count || session.Trays[tray] == null) return;
            if (flying) Destroy(flying);
            flying = SpawnOnTray(session.Trays[tray].Value.dish.Id, tray);   // where it lands, as big as it lands
            if (!flying) return;
            flyTo = flying.transform.position;
            flyScale1 = flying.transform.localScale;
            flyScale0 = flyScale1 * 0.75f;
            flyFrom = burners[stove].Axis + Vector3.up * 0.06f;
            flyStart = Time.time;
            trayLandAt[tray] = flyStart + FlySeconds;
            UpdateFlight();
        }

        void UpdateFlight()
        {
            if (!flying) return;
            float u = Mathf.Clamp01((Time.time - flyStart) / FlySeconds);
            float e = u * u * (3 - 2 * u);
            flying.transform.position = Vector3.Lerp(flyFrom, flyTo, e) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 0.45f;
            flying.transform.localScale = Vector3.Lerp(flyScale0, flyScale1, e);
            if (u >= 1f) { Destroy(flying); flying = null; }
        }

        void UpdateGauge(Stove s, StoveState st, long now)
        {
            if (session.InWok[stoveIndex] is { } out_)
            {   // 出锅了: the gauge rests; the hint says what next
                needle.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, 90);
                timeBar.fillAmount = 0;
                gaugeHint.text = session.AutoPlate ? Loc.F("{0}出锅了·马上自动装盘", out_.dish.Name) : Loc.F("{0}出锅了·点「装盘」放到放置区", out_.dish.Name);
                return;
            }
            if (session.AutoStove[stoveIndex] && s.Dish != null)
            {
                foreach (var z in gaugeZones) z.fillAmount = 0;
                needle.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, 90);
                gaugeHint.text = Loc.F("自动做{0}：还有 {1} 秒，到点自己出锅", s.Dish.Name, CookRules.Seconds(s.ReadyMs - now));
                timeBar.fillAmount = Mathf.Clamp01((s.ReadyMs - now) / (float)Mathf.Max(1, s.Dish.CookMs));
                return;
            }
            Recipe dish = st == StoveState.Idle ? selected : s.Dish;
            if (dish == null)
            {
                foreach (var z in gaugeZones) z.fillAmount = 0;
                needle.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, 90);
                gaugeHint.text = Loc.T("点左上角选菜");
                timeBar.fillAmount = 0;
                return;
            }
            float w = (float)CookRules.GoldHalfWidth(dish.Difficulty), iw = (float)CookRules.ImmortalHalfWidth;
            bool core = dish.Difficulty >= 3;
            gaugeZones[0].fillAmount = 1f;
            gaugeZones[1].fillAmount = 0.5f + w;
            gaugeZones[2].fillAmount = core ? 0.5f + iw : 0f;
            gaugeZones[3].fillAmount = core ? 0.5f - iw : 0f;
            gaugeZones[4].fillAmount = 0.5f - w;
            bool burning = st == StoveState.Burning;
            gaugeZones[0].color = gaugeZones[4].color = burning ? UIKit.Hex("#e7b3a4") : Raw;
            gaugeZones[1].color = gaugeZones[3].color = burning ? Burn : Gold;

            double p = st is StoveState.Cooking or StoveState.Burning ? s.Needle(now) : 0.0;
            needle.rectTransform.parent.localRotation = Quaternion.Euler(0, 0, 90f - 180f * (float)p);
            float limit = CookRules.GraceMs + dish.CookMs;
            timeBar.fillAmount = st == StoveState.Cooking ? Mathf.Clamp01(s.LeftMs(now) / limit) : st == StoveState.Idle ? 1f : 0f;
            timeBar.color = timeBar.fillAmount > 0.35f ? Green : UIKit.Fire;
            gaugeHint.text = st switch
            {
                StoveState.Idle => Loc.F("放齐食材就开火·{0:0.#} 秒内出锅", limit / 1000f),
                StoveState.Cooking => Loc.F("指针在金色里出锅就是完美·还剩 {0} 秒", CookRules.Seconds(s.LeftMs(now))),
                StoveState.Burning => Loc.T("糊了！快出锅倒掉"),
                _ => "",
            };
        }

        /// <summary>For the screenshot run: is the needle in the gold band right now?</summary>
        public bool NeedleInGold()
        {
            var s = ActiveStove;
            return s.Dish != null && CookRules.InGold(s.Dish.Difficulty, s.Needle(GameSession.NowMs));
        }

        void UpdateOrders(long now)
        {
            ordersRt.gameObject.SetActive(!DemoQuiet);
            var rows = new List<(string text, Color bg, Color fg, Recipe dish)>();
            foreach (var p in session.Service.Parties)
            {
                if (p.State == PartyState.Waiting)
                {
                    long left = p.OrderedMs + p.PatienceMs - now;
                    var head = p.Late ? Loc.F("{0} 号桌 催单！{1}秒", p.Table + 1, CookRules.Seconds(p.LeaveAtMs - now))
                                      : Loc.F("{0} 号桌·耐心 {1}秒", p.Table + 1, CookRules.Seconds(left));
                    rows.Add((head, p.Late ? UIKit.Hex("#f2c6b4") : UIKit.CardDark, p.Late ? Burn : UIKit.Ink, null));
                    foreach (var g in p.Plates.GroupBy(pl => pl.Dish.Name))
                    {
                        int served = g.Count(pl => pl.Served), all = g.Count();
                        var dish = g.First().Dish;
                        bool shown = dish == selected && served < all;   // (the one whose recipe is up: lit gold)
                        rows.Add((Loc.F("　{0}{1}{2}", g.Key, (all > 1 ? $"{(Loc.English ? " x" : " ×")}{all}" : ""), (served == all ? Loc.T("　✓") : served > 0 ? Loc.F("　{0}/{1}", served, all) : "")),
                                  served == all ? UIKit.Hex("#e4efc9") : shown ? UIKit.Hex("#f6dc94") : UIKit.Paper, served == all ? UIKit.InkSoft : UIKit.Ink,
                                  served < all ? dish : null));
                    }
                }
                else if (p.State == PartyState.Dining)
                    rows.Add((Loc.F("{0} 号桌·用餐中", p.Table + 1), UIKit.Hex("#e4efc9"), Green, null));
            }
            for (int i = 0; i < orderViews.Count; i++)
            {
                var (card, img, text) = orderViews[i];
                card.gameObject.SetActive(i < rows.Count);
                orderDish[i] = i < rows.Count ? rows[i].dish : null;
                if (i >= rows.Count) continue;
                text.text = rows[i].text;
                img.color = rows[i].bg;
                text.color = rows[i].fg;
            }
            orderNote.text = session.Day.Phase != DayPhase.Service ? Loc.T("  开门营业后客人才会来")
                : rows.Count == 0 ? Loc.T("  暂时没有客人点单") : "";
        }
    }
}
