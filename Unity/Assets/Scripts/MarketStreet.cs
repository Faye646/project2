using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace BianHe
{
    /// <summary>
    /// The market street (买菜街), walked (the user, 2026-11-30: "给这个白模上色…里面要放npc。你先随便放三个…别让玩家看到白模的
    /// 白色背景，就是视角放大锁定在街上，只是可以操纵人物行走。然后大街上也要其他npc走路"): WhiteModel/build_market_street.py →
    /// Resources/Market/SM_MarketStreet, coloured by ProjectSetup.SetupMarket in the shop's watercolour, set far from the
    /// shop (Offset) with a camera of its own.
    ///
    /// The camera is close and follows the one the player walks (a tap on the ground: there, round what stands in the way;
    /// or the arrow / WASD keys), always kept over the street and never past the modelled town at any screen edge. Three
    /// shopkeepers (the user will draw them) stand in their shop fronts, vendors at the stalls; townsfolk walk up and down,
    /// stop at the shops, come and go over the bridge and through the gate. Near a shop its keeper speaks in the box along the
    /// bottom: 讲价 (a duel of words on a screen of its own, HaggleScreen) or 看货 (its buying page). 回店里 goes home.
    /// Places in the model are in Blender's ground coordinates (x across the street, y along it): Unity (x, z) = (x, y) + Offset.
    /// </summary>
    public class MarketStreet : MonoBehaviour
    {
        public static readonly Vector3 Offset = new Vector3(0f, 0f, -400f);   // far from the shop (0) and the cook set (300)
        const int EnvLayer = 2, EnvMask = 1 << EnvLayer;
        const float ViewSize = 4.3f, Distance = 40f, PlayerSpeed = 1.75f, Cell = 0.25f;
        static readonly Rect PivotRoom = Rect.MinMaxRect(0.8f, -24f, 6.2f, 26.5f);    // the camera's pivot: over the street
        static readonly Rect Scenery = Rect.MinMaxRect(-32f, -42f, 34f, 54f);        // the modelled town (the ground's extent)

        // where one may walk (the street, the square, the far bank, over the bridge, into the shop fronts) and what stands there
        static readonly Rect[] Walk =
        {
            Rect.MinMaxRect(0.15f, -39.5f, 6.2f, 29.6f), Rect.MinMaxRect(-12.0f, 21.8f, 0.2f, 29.6f), Rect.MinMaxRect(12.85f, -39.5f, 16.25f, 29.6f),
            Rect.MinMaxRect(5.4f, -13.6f, 14.0f, -11.8f), Rect.MinMaxRect(-0.8f, -10.1f, 0.2f, -4.7f), Rect.MinMaxRect(-0.8f, -1.2f, 0.2f, 4.2f),
            Rect.MinMaxRect(-0.8f, 10.2f, 0.2f, 16.0f), Rect.MinMaxRect(0.9f, 29.4f, 5.5f, 33.2f),   // (the gate's passage)
        };
        static readonly Rect[] Blocks =
        {
            Rect.MinMaxRect(3.4f, -6.15f, 6.4f, -3.6f), Rect.MinMaxRect(3.6f, 2.5f, 6.4f, 4.95f), Rect.MinMaxRect(-6.85f, 22.15f, -3.75f, 24.15f),
            Rect.MinMaxRect(15.15f, -5.55f, 16.4f, -3.45f), Rect.MinMaxRect(15.15f, 10.45f, 16.4f, 12.55f), Rect.MinMaxRect(15.15f, 18.95f, 16.4f, 21.05f),
            Rect.MinMaxRect(-0.62f, -1.35f, -0.38f, -0.65f), Rect.MinMaxRect(-0.62f, 3.65f, -0.38f, 4.35f),   // (the 肉铺's lattice panels)
        };
        static readonly Vector3[] Rounds =   // (x, y, radius): lamps, planters, the well, the 调料铺's lantern pole
        {
            new(5.85f, -16.8f, 0.32f), new(5.85f, -7.6f, 0.32f), new(5.85f, 1.6f, 0.32f), new(5.85f, 12.4f, 0.32f), new(5.85f, 20.5f, 0.32f),
            new(-1.6f, 24.0f, 0.32f), new(-0.17f, 9.15f, 0.32f), new(14.6f, -9.2f, 0.8f), new(14.6f, -1.5f, 0.8f), new(14.6f, 7.0f, 0.8f),
            new(14.6f, 16.0f, 0.8f), new(14.6f, 24.5f, 0.8f), new(-2.2f, -2.9f, 0.8f), new(-2.0f, 27.2f, 0.8f), new(-10.3f, 23.4f, 0.8f),
            new(4.9f, 27.6f, 0.8f), new(-5.0f, 27.6f, 0.85f),
        };

        /// <summary>A shop or stall of the street: its vendor (MarketScreen's stall key), where one stands to buy, its keeper.</summary>
        class Shop
        {
            public string Name, Vendor, Keeper, Line, Look;
            public Vector2 Spot, KeeperAt, Face;
            public Rect Area;                    // its footprint: a tap there walks to it and opens its page
            public bool Key;                     // one of the three the user will draw
            public Figure P;
        }

        class Figure
        {
            public PaperPuppet P;
            public Vector2 At, Dir = new(1, 0);
            public List<Vector2> Path;
            public int Leg;
            public float Speed = 1.1f, Wait, Phase, Blocked;
            public bool Walking, Mirror, Exit, Keyed;
            // a townsperson's day out: through the street, or to a shop or a look over the water on the way
            public Trip Trip;
            public int Slot = -1, Stops;        // the spot it stands at (or is going to), and how many more it will stop at
            public Vector2 Side, Face;           // stepping aside for others; which way it looks, standing
            public float Stay, Glance, Reach;    // how long more it stands; looking round; reaching for the goods
            public float Lane;                   // its own line along a way: so far to the right of it (to the left if < 0)
            public bool Standing, Gone;
            public Vector2 Pos => At + Side;
        }

        enum Trip { Through, Shop, Look }

        static readonly (string name, string vendor, string keeper, string line, string look, Vector2 spot, Vector2 at, Vector2 face, Rect area, bool key)[] ShopList =
        {
            ("Greengrocer", "菜贩", "菜贩大娘", "刚摘的菜，水灵着呢。", "laofu_pink", new(0.9f, -8.8f), new(-0.77f, -7.3f), new(1, 0), Rect.MinMaxRect(-4.6f, -10.4f, 0.0f, -4.4f), true),
            ("Butcher", "肉铺", "肉铺掌柜", "今天的猪肉新鲜得很！", "gongren_butcher", new(0.9f, 0.0f), new(-0.72f, 1.7f), new(1, 0), Rect.MinMaxRect(-4.6f, -1.5f, 0.0f, 4.5f), true),
            ("Seasoning", "调料", "调料铺小老板", "盐酱香料，样样齐全。", "guniang", new(0.9f, 12.8f), new(-0.72f, 13.3f), new(1, 0), Rect.MinMaxRect(-4.6f, 9.9f, 0.0f, 16.3f), true),
            ("Stall_Grain", "面米铺", "面米铺伙计", "上好的面和米，称多少？", "guanshi", new(4.9f, -6.6f), new(3.3f, -4.75f), new(0, -1), Rect.MinMaxRect(3.65f, -5.35f, 6.15f, -3.85f), false),
            ("Stall_Eggs", "禽蛋铺", "禽蛋铺大嫂", "鸡蛋个个新鲜。", "furen_cyan", new(5.0f, 2.1f), new(5.0f, 4.4f), new(0, -1), Rect.MinMaxRect(3.85f, 3.3f, 6.15f, 4.7f), false),
            ("Stall_Buns", null, "包子铺老妪", "热包子，刚出笼！", "laofu_teal", new(-5.3f, 21.5f), new(-5.3f, 23.4f), new(0, -1), Rect.MinMaxRect(-6.6f, 22.4f, -4.0f, 23.9f), false),
        };
        static readonly string[] TownLooks =
        {
            "gongren", "gongren_green", "furen", "laofu", "guniang", "furen_green", "laofu_pink", "furen_purple", "haizi", "haizi_green",
            "haizi_purple", "shusheng", "shusheng_brown", "shusheng_green", "shusheng_purple", "haizi_cyan",
        };
        // the passers-by and the crowd round an argument: no one in a keeper's look (the three the user has drawn are people
        // of their own)
        static readonly string[] CrowdLooks = TownLooks.Except(ShopList.Where(d => d.key).Select(d => d.look)).ToArray();
        // where people come into the street and go out of it: its south end, the far bank's, and through the gate (in its dark
        // passage, out of sight)
        static readonly Vector2[] Exits = { new(3.2f, -39.2f), new(14.5f, -39.2f), new(3.2f, 32.9f) };
        static readonly float[] ExitWeight = { 0.42f, 0.18f, 0.40f };

        // where one person at a time stops: before a shop's goods (in its front, clear of its posts and the 肉铺's lattice;
        // before the 肉铺's counter and side table, just outside), before a stall (the bun stall's front faces a house: at its
        // ends), at the railing or on the far bank looking at the water (not on the bridge: too narrow to stand on, people
        // would have to squeeze by), by the well; each with the way it looks.
        // (Every one on a free cell of the walk grid, reachable, and far enough from the others, the keepers, the player's
        // places to buy and the lamps that from the camera no two figures overlap: checked offline, check_spots.py.)
        static readonly (Vector2 at, Vector2 face, bool goods)[] Spots =
        {
            (new(-0.3f, -9.3f), new(-1, 0), true), (new(-0.3f, -5.5f), new(-1, 0), true),
            (new(0.03f, -0.3f), new(-1, 0), true), (new(0.03f, 3.3f), new(-1, 0), true),
            (new(-0.3f, 10.5f), new(-1, 0), true), (new(-0.3f, 11.8f), new(-1, 0), true), (new(-0.3f, 15.4f), new(-1, 0), true),
            (new(3.65f, -6.75f), new(0, 1), true), (new(6.0f, -6.7f), new(0, 1), true), (new(4.1f, 2.0f), new(0, 1), true),
            (new(0.25f, -11.1f), new(-1, 0), true),   // (the 菜铺's baskets by its gable)
            (new(-7.3f, 23.0f), new(1, 0), true), (new(-3.3f, 23.0f), new(-1, 0), true),
            (new(5.95f, -9.0f), new(1, 0), false),   // (not at the bridge's head: those coming off it would squeeze by) (new(5.95f, -2.4f), new(1, 0), false), (new(5.95f, 6.4f), new(1, 0), false),
            (new(5.95f, 9.6f), new(1, 0), false), (new(5.95f, 15.2f), new(1, 0), false), (new(5.95f, 18.3f), new(1, 0), false),
            (new(13.25f, -7.5f), new(-1, 0), false), (new(13.25f, -0.5f), new(-1, 0), false), (new(13.25f, 5.5f), new(-1, 0), false),
            (new(13.25f, 14.0f), new(-1, 0), false), (new(13.25f, 21.5f), new(-1, 0), false),
            (new(-6.1f, 27.0f), new(1, 0), false), (new(-3.8f, 27.1f), new(-1, 0), false),
        };
        readonly bool[] spotTaken = new bool[Spots.Length];
        const int Crowd = 24;   // townsfolk in the street at once (more, and from the camera they stand in each other's way)

        GameSession session;
        MarketScreen page;
        Transform model;
        Camera cam;
        Quaternion view;
        Canvas ui;
        RectTransform prompt, buttonRow, hint;
        Text promptName, promptLine, moneyText, hintText, toastText;
        float toastUntil;
        readonly List<Shop> shops = new();
        readonly List<Figure> town = new();
        Figure player;
        Shop near, openOnArrive;
        Vector2 pivot;
        bool[,] free;
        byte[,] room;   // how many cells from where one can't walk (up to 4): the ways keep to the open middle
        Vector2 gridOrigin;
        int gw, gh;
        System.Random rng = new(7);
        Vector2 pressAt;
        float pressTime;
        bool pressing;

        public bool IsOpen { get; private set; }
        public event Action Closed;

        void OnEnable() => EnhancedTouchSupport.Enable();    // (counted: the hall camera's rig keeps its own)
        void OnDisable() => EnhancedTouchSupport.Disable();

        /// <summary>The street (built hidden), or null in a copy without its model.</summary>
        public static MarketStreet Make(GameSession s, MarketScreen page, float pitch, float yaw)
        {
            var prefab = Resources.Load<GameObject>("Market/SM_MarketStreet");
            if (!prefab) return null;
            var go = new GameObject("MarketStreet");
            var m = go.AddComponent<MarketStreet>();
            m.session = s;
            m.page = page;
            m.view = Quaternion.Euler(pitch, yaw, 0f);
            m.Build(prefab);
            go.SetActive(false);
            return m;
        }

        static Vector3 W(Vector2 b, float h = 0f) => new Vector3(b.x, h, b.y) + Offset;
        static Vector2 B(Vector3 w) => new Vector2(w.x - Offset.x, w.z - Offset.z);

        void Build(GameObject prefab)
        {
            model = Instantiate(prefab, transform).transform;   // (its root's own turn kept: the import's Z-up to Y-up)
            model.position = Offset;
            model.name = "Street";
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name;
                bool ground = n is "MK_Paving" or "MK_Ground" or "MK_Bridge" or "MK_Landing" || n.EndsWith("_Frame") && !n.StartsWith("BackRow") &&
                              !n.StartsWith("OverWall") && !n.StartsWith("SouthHouse") && !n.StartsWith("House");
                if (!ground || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var c = new GameObject("Collider") { layer = EnvLayer };
                c.transform.SetParent(mf.transform, false);
                c.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
            // the camera
            var cg = new GameObject("MarketCamera");
            cg.transform.SetParent(transform, false);
            cam = cg.AddComponent<Camera>();
            var cd = cg.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            // the clear water (BianHe/Water) is drawn from the world behind it: its colour copy and its depth
            cd.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
            cd.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
            cam.orthographic = true;
            cam.orthographicSize = ViewSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = UIKit.Hex("#e9dcc2");
            cam.depth = 4;
            // the grid of where one may walk
            float x0 = Walk.Min(r => r.xMin), y0 = Walk.Min(r => r.yMin), x1 = Walk.Max(r => r.xMax), y1 = Walk.Max(r => r.yMax);
            gridOrigin = new Vector2(x0, y0);
            gw = Mathf.CeilToInt((x1 - x0) / Cell);
            gh = Mathf.CeilToInt((y1 - y0) / Cell);
            free = new bool[gw, gh];
            for (int i = 0; i < gw; i++)
                for (int j = 0; j < gh; j++)
                    free[i, j] = Walkable(CellCenter(i, j), 0.18f);
            // how much room round each cell: from every cell one can't walk (and the grid's edge), a step a cell
            room = new byte[gw, gh];
            var reach = new Queue<(int, int)>();
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < gw; i++)
                    for (int j = 0; j < gh; j++)
                    {
                        bool edge = i == 0 || j == 0 || i == gw - 1 || j == gh - 1;
                        if (pass == 0) room[i, j] = free[i, j] ? (byte)RoomCap : (byte)0;
                        if (pass == 0 && !free[i, j]) reach.Enqueue((i, j));
                        if (pass == 1 && free[i, j] && edge) { room[i, j] = 1; reach.Enqueue((i, j)); }
                    }
            while (reach.Count > 0)
            {
                var (ci, cj) = reach.Dequeue();
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        int ni = ci + di, nj = cj + dj;
                        if (ni < 0 || nj < 0 || ni >= gw || nj >= gh || room[ni, nj] <= room[ci, cj] + 1) continue;
                        room[ni, nj] = (byte)(room[ci, cj] + 1);
                        reach.Enqueue((ni, nj));
                    }
            }
            // the shops, their keepers and roofs
            var all = model.GetComponentsInChildren<Transform>(true);
            foreach (var d in ShopList)
            {
                var sh = new Shop { Name = d.name, Vendor = d.vendor, Keeper = d.keeper, Line = d.line, Look = d.look, Spot = d.spot, KeeperAt = d.at,
                                    Face = d.face, Area = d.area, Key = d.key };
                var p = PaperPuppet.Make(d.look, "Keeper_" + d.name, transform, GuestViews.BlobShadow);
                if (p != null) sh.P = new Figure { P = p, At = d.at, Dir = d.face, Phase = (float)rng.NextDouble() * 3f };
                shops.Add(sh);
            }
            // the walker
            var pp = PaperPuppet.Make("xiaoer", "Player", transform, GuestViews.BlobShadow);
            if (pp != null) player = new Figure { P = pp, At = new Vector2(15.6f, -12.7f), Dir = new Vector2(-1, 0), Speed = PlayerSpeed };
            for (int k = 0; k < Crowd; k++)
            {
                var f = NewTownsfolk(true);
                if (f != null) town.Add(f);
            }
            Warm(90f);
            BuildKoi();
            BuildUi();
            haggle = HaggleScreen.Make();
            haggle.Closed += OnHaggled;
            haggle.Cheer += _ => cheerAt = Time.time;
        }

        // ------------------------------------------------------------------ koi in the canal

        // A few koi under the clear water (with the user's "清澈透明的真实感", 2026-11-30): seen through it, their shadows on the
        // bed. Each a body, a coloured head and a tail that beats as it swims; they wander about the deep middle of the canal
        // by the bridge and the landing, turning gently.
        class Koi { public Transform Root, Tail; public Vector2 At, Dir, Goal; public float Speed, Phase, Depth; }
        readonly List<Koi> koi = new();
        static readonly Rect KoiWater = Rect.MinMaxRect(7.9f, -18f, 11.4f, 20f);

        void BuildKoi()
        {
            Material Find(string name)
            {
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m && m.name.StartsWith(name)) return m;
                return null;
            }
            var orange = Find("M_MK_Carrot");
            var white = Find("M_MK_Radish") ?? Find("M_MK_Fat");
            var gold = Find("M_MK_Pumpkin");
            if (!orange || !white) return;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            Transform Part(Transform under, string name, Vector3 at, Vector3 size, Material m)
            {
                var go = new GameObject(name);
                go.transform.SetParent(under, false);
                go.transform.localPosition = at;
                go.transform.localScale = size;
                go.AddComponent<MeshFilter>().sharedMesh = sphere;
                go.AddComponent<MeshRenderer>().sharedMaterial = m;
                return go.transform;
            }
            var looks = new[] { (orange, white), (white, orange), (orange, orange), (gold ?? orange, white), (white, orange), (orange, white), (gold ?? orange, gold ?? orange) };
            for (int k = 0; k < looks.Length; k++)
            {
                var (body, head) = looks[k];
                var root = new GameObject("Koi" + k).transform;
                root.SetParent(transform, false);
                root.localScale = Vector3.one * 1.35f;   // (big old koi: they read at the street's zoom)
                float len = 0.28f + 0.1f * (float)rng.NextDouble();
                Part(root, "Body", Vector3.zero, new Vector3(0.11f, 0.06f, 1f) * 1f + new Vector3(0, 0, len - 1f), body);
                Part(root, "Head", new Vector3(0, 0.004f, len * 0.33f), new Vector3(0.09f, 0.055f, len * 0.36f), head);
                var tailPivot = new GameObject("TailPivot").transform;
                tailPivot.SetParent(root, false);
                tailPivot.localPosition = new Vector3(0, 0, -len * 0.42f);
                Part(tailPivot, "Tail", new Vector3(0, 0, -0.06f), new Vector3(0.012f, 0.07f, 0.13f), body);
                foreach (var sd in new[] { -1f, 1f })
                    Part(root, "Fin", new Vector3(sd * 0.06f, -0.01f, len * 0.12f), new Vector3(0.07f, 0.008f, 0.04f), body);
                var at = new Vector2(Mathf.Lerp(KoiWater.xMin, KoiWater.xMax, (float)rng.NextDouble()), Mathf.Lerp(KoiWater.yMin, KoiWater.yMax, (float)rng.NextDouble()));
                float a = (float)rng.NextDouble() * Mathf.PI * 2;
                koi.Add(new Koi { Root = root, Tail = tailPivot, At = at, Dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), Goal = at,
                                  Speed = 0.32f + 0.22f * (float)rng.NextDouble(), Phase = (float)rng.NextDouble() * 6f,
                                  Depth = -1.48f - 0.12f * (float)rng.NextDouble() });
            }
        }

        void UpdateKoi(float dt, float t)
        {
            foreach (var f in koi)
            {
                if (Vector2.Distance(f.At, f.Goal) < 0.4f || !KoiWater.Contains(f.Goal))
                    f.Goal = new Vector2(Mathf.Lerp(KoiWater.xMin, KoiWater.xMax, (float)rng.NextDouble()),
                                         Mathf.Clamp(f.At.y + ((float)rng.NextDouble() - 0.5f) * 8f, KoiWater.yMin, KoiWater.yMax));
                var want = (f.Goal - f.At).normalized;
                float turn = Vector2.SignedAngle(f.Dir, want);
                float step = Mathf.Clamp(turn, -70f * dt, 70f * dt);
                f.Dir = (Quaternion.Euler(0, 0, step) * f.Dir).normalized;
                float speed = f.Speed * (0.75f + 0.25f * Mathf.Sin(t * 0.9f + f.Phase));
                f.At += f.Dir * speed * dt;
                f.At = new Vector2(Mathf.Clamp(f.At.x, KoiWater.xMin, KoiWater.xMax), Mathf.Clamp(f.At.y, KoiWater.yMin, KoiWater.yMax));
                float wag = Mathf.Sin(t * (5f + 6f * speed) + f.Phase);
                f.Root.SetPositionAndRotation(W(f.At, f.Depth + 0.015f * Mathf.Sin(t * 1.3f + f.Phase)),
                    Quaternion.LookRotation(new Vector3(f.Dir.x, 0f, f.Dir.y)) * Quaternion.Euler(0f, wag * 6f, 0f));
                f.Tail.localRotation = Quaternion.Euler(0f, -wag * 28f, 0f);
            }
        }

        /// <summary>
        /// Someone coming into the street, on a trip of their own: straight through it (most), to a shop or a stall to look at
        /// its goods, or to stand at the water a while; one stop or two, then out at another end. `midway`: the street as it is
        /// when one walks into it, people already about, some of them already standing at their spot.
        /// </summary>
        Figure NewTownsfolk(bool midway)
        {
            var look = CrowdLooks[rng.Next(CrowdLooks.Length)];
            var p = PaperPuppet.Make(look, "Townsfolk", transform, GuestViews.BlobShadow);
            if (p == null) return null;
            bool child = look.StartsWith("haizi");
            var f = new Figure { P = p, Speed = (child ? 1.1f : 0.8f) + 0.65f * (float)rng.NextDouble(), Phase = (float)rng.NextDouble() * 3f,
                                 Lane = -0.3f + 1.3f * (float)rng.NextDouble() };   // (most keep a little to the right)
            double r = rng.NextDouble();
            f.Trip = r < 0.32 ? Trip.Through : r < 0.82 ? Trip.Shop : Trip.Look;
            double r2 = rng.NextDouble();   // (shoppers go from one shop to the next one or two along the way)
            f.Stops = f.Trip == Trip.Through ? 0 : f.Trip == Trip.Look ? (r2 < 0.5 ? 1 : 2) : r2 < 0.3 ? 1 : r2 < 0.75 ? 2 : 3;
            if (midway && f.Stops > 1) f.Stops = 1 + rng.Next(f.Stops);   // (some already part way through their round)
            var from = PickExit(-1);
            f.At = Snap(from);
            if (!NextLeg(f))
                f.Path = FindPath(f.At, Snap(PickExit(Array.IndexOf(Exits, from))));
            if (midway && f.Path != null && f.Path.Count > 0)
            {   // somewhere along its way already (or at its spot)
                if (f.Slot >= 0 && rng.NextDouble() < 0.25)
                {
                    f.At = Spots[f.Slot].at;
                    f.Path = null;
                    Arrive(f);
                    f.Stay *= 0.2f + 0.8f * (float)rng.NextDouble();   // (been there a while already: not all leave at once)
                }
                else
                {
                    int k = rng.Next(f.Path.Count);
                    var a = k == 0 ? f.At : f.Path[k - 1];
                    f.At = Vector2.Lerp(a, f.Path[k], (float)rng.NextDouble());
                    f.Leg = k;
                }
            }
            return f;
        }

        Vector2 PickExit(int not)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                float r = (float)rng.NextDouble(), acc = 0;
                for (int i = 0; i < Exits.Length; i++)
                {
                    acc += ExitWeight[i];
                    if (r <= acc) { if (i != not) return Exits[i]; break; }
                }
            }
            return Exits[(not + 1 + rng.Next(Exits.Length - 1)) % Exits.Length];
        }

        /// <summary>On to its next stop (a free spot of the kind its trip is for), or out of the street: false if neither.</summary>
        bool NextLeg(Figure f)
        {
            if (f.Slot >= 0) { spotTaken[f.Slot] = false; f.Slot = -1; }
            f.Standing = false;
            if (f.Stops > 0)
            {
                var free = Enumerable.Range(0, Spots.Length).Where(i => !spotTaken[i] && Spots[i].goods == (f.Trip == Trip.Shop) &&
                                                                         (Spots[i].at - f.At).sqrMagnitude > 1f).ToList();
                if (free.Count > 0)
                {
                    // nearer spots more likely (a stop on the way, not across the town)
                    free = free.OrderBy(i => (Spots[i].at - f.At).magnitude + 8f * (float)rng.NextDouble()).ToList();
                    int pick = free[0];
                    spotTaken[pick] = true;
                    f.Slot = pick;
                    f.Stops--;
                    f.Path = FindPath(f.At, Spots[pick].at);
                    f.Leg = 0;
                    return true;
                }
            }
            int here = Array.FindIndex(Exits, e => (e - f.At).sqrMagnitude < 4f);
            f.Path = FindPath(f.At, Snap(PickExit(here)));
            f.Leg = 0;
            f.Exit = true;
            return true;
        }

        /// <summary>The crowd run on a minute and a half before anyone sees it (nothing drawn meanwhile), so the street opens
        /// as it is at any time: some people at the shops, the rest coming and going, not all just setting out at once.</summary>
        void Warm(float seconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            warming = true;
            for (float t = 0f; t < seconds; t += 0.1f)
                for (int i = 0; i < town.Count; i++) Townsperson(town[i], 0.1f, t);
            warming = false;
            Debug.Log($"[street] crowd warmed {seconds:0}s in {clock.ElapsedMilliseconds} ms: {town.Count(f => f != null && f.Standing)} standing");
        }

        bool warming;

        /// <summary>At its spot: it stands there a while, looking at the goods (now and then reaching for them) or at the water.</summary>
        void Arrive(Figure f)
        {
            f.Standing = true;
            f.Exit = false;
            f.Face = Spots[f.Slot].face;
            f.Stay = Spots[f.Slot].goods ? 7f + 7f * (float)rng.NextDouble() : 8f + 8f * (float)rng.NextDouble();
            f.Glance = 2.5f + 3f * (float)rng.NextDouble();
            f.Reach = -1f;
        }

        // ------------------------------------------------------------------ the UI

        void BuildUi()
        {
            ui = UIKit.Canvas("MarketStreetUI", 6);
            ui.transform.SetParent(transform, false);
            var root = ui.transform;
            var back = UIKit.Place(root, "Back", 32, 28, Loc.English ? 300 : 250, 92);
            UIKit.Button(back, Loc.T("回店里"), 38, UIKit.Accent, Color.white, Close);
            var head = UIKit.Rect(root, "Head", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            head.pivot = new Vector2(0.5f, 1);
            head.anchoredPosition = new Vector2(0, -24);
            head.sizeDelta = new Vector2(760, 92);
            UIKit.Panel(head, UIKit.Paper);
            moneyText = UIKit.Label(UIKit.Rect(head, "Text", Vector2.zero, Vector2.one, new Vector2(40, 6), new Vector2(-40, -6)), "", 34, UIKit.Ink).Fit(18).Between(0.6f);
            hint = UIKit.Rect(root, "Hint", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            hint.pivot = new Vector2(0.5f, 0);
            hint.anchoredPosition = new Vector2(0, 24);
            hint.sizeDelta = new Vector2(1100, 70);
            UIKit.Panel(hint, UIKit.Paper);
            hintText = UIKit.Label(UIKit.Rect(hint, "Text", Vector2.zero, Vector2.one, new Vector2(40, 4), new Vector2(-40, -4)),
                                   Loc.T("点哪里就走到哪里 · 走到店门口和店主讲价"), 28, UIKit.InkSoft).Fit(16).Between(0.6f);
            // the talk at a shop, along the bottom (the user: "气泡框不需要，就是下面的那个文字框来写对话"): who speaks, what
            // is said, and what one can do, in a row under it
            prompt = UIKit.Rect(root, "Talk", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            prompt.pivot = new Vector2(0.5f, 0);
            prompt.anchoredPosition = new Vector2(0, 24);
            prompt.sizeDelta = new Vector2(1560, 262);
            UIKit.Panel(prompt, UIKit.Paper);
            promptName = UIKit.Label(UIKit.Place(prompt, "Name", 70, 26, 900, 50), "", 34, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(20);
            promptLine = UIKit.Label(UIKit.Place(prompt, "Line", 70, 78, 1420, 60), "", 32, UIKit.Ink, TextAnchor.MiddleLeft).Fit(20);
            buttonRow = UIKit.Place(prompt, "Buttons", 56, 150, 1448, 86);
            prompt.gameObject.SetActive(false);
            var toast = UIKit.Rect(root, "Toast", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            toast.sizeDelta = new Vector2(900, 80);
            toast.anchoredPosition = new Vector2(0, 120);
            UIKit.Panel(toast, UIKit.Ink, false).raycastTarget = false;
            toastText = UIKit.Label(toast, "", 30, Color.white).Fit(16).Between(0.6f);
            toast.gameObject.SetActive(false);
        }

        void Toast(string s)
        {
            toastText.text = s;
            toastText.transform.parent.gameObject.SetActive(true);
            toastUntil = Time.unscaledTime + 2.2f;
        }

        // ------------------------------------------------------------------ 讲价: a duel of words on a screen of its own

        enum Talk { None, Greet }
        Talk talk;
        Shop talkShop;
        HaggleScreen haggle;

        /// <summary>The vendor a shop sells for (the 调料 stall's seasonings are a vendor's of their own in the data).</summary>
        string VendorOf(Shop sh) => sh?.Vendor == null ? null : page.VendorFor(sh.Vendor);

        Coroutine typingLine;

        /// <summary>A keeper's words in the box along the bottom, typed out with their blips (Voice, at their own pitch).</summary>
        void Say(Shop sh, string line)
        {
            promptName.text = Loc.T(sh.Keeper);
            if (typingLine != null) StopCoroutine(typingLine);
            typingLine = StartCoroutine(Voice.Type(promptLine, line, Voice.PitchOf(PortraitOf(sh.Name) ?? sh.Look)));
        }

        void Buttons(params (string label, Action act, bool main)[] list)
        {
            foreach (Transform c in buttonRow) Destroy(c.gameObject);
            if (list.Length == 0) return;
            float gap = 14, w = Mathf.Min(Loc.English ? 330 : 300, (1448 - gap * (list.Length - 1)) / list.Length);
            float x0 = 1448 - list.Length * w - (list.Length - 1) * gap;   // (to the right, under the line)
            for (int i = 0; i < list.Length; i++)
            {
                var (label, act, main) = list[i];
                var rt = UIKit.Place(buttonRow, "B" + i, x0 + i * (w + gap), 0, w, 86);
                UIKit.Button(rt, label, label.Contains("\n") ? 26 : 32, main ? UIKit.Accent : UIKit.Card, main ? Color.white : UIKit.Ink, () => act());
            }
        }

        /// <summary>One comes up to a shop: its keeper greets, and says how things stand today if a price is settled.</summary>
        void Greet(Shop sh)
        {
            talkShop = sh;
            talk = Talk.Greet;
            prompt.gameObject.SetActive(true);
            hint.gameObject.SetActive(false);
            string vendor = VendorOf(sh);
            bool sells = sh.Vendor != null && page.HasStall(sh.Vendor);
            if (!sells) { Say(sh, Loc.T(sh.Line)); Buttons(); return; }
            if (session.Market.Asked(vendor))
            {
                double cut = session.Market.Discount(vendor);
                Say(sh, cut > 0 ? Loc.F("今天说好了：{0}。", Loc.Discount(cut)) : Loc.T("今天按原价。"));
                Buttons((Loc.T("看货"), () => OpenShop(sh), true));
                return;
            }
            Say(sh, Loc.T(sh.Line));
            Buttons((Loc.T("讲价"), () => Haggle(sh), true), (Loc.T("看货"), () => OpenShop(sh), false));
        }

        /// <summary>讲价 at a shop: an argument with its keeper on a plane of its own (HaggleScreen; the user, 2026-11-30:
        /// 可以砍多次, the seller comes back with a price of his own, 话术, a bar to knock down, a new 话术 by luck; shown as
        /// in 逆转裁判, the two big figures either side, the shop behind with a crowd watching).</summary>
        void Haggle(Shop sh)
        {
            if (haggle == null || sh == null) return;
            prompt.gameObject.SetActive(false);
            ui.gameObject.SetActive(false);
            Sound.Music("haggle", 0.6f);
            haggle.Open(session.StartHaggle(sh.Vendor), Loc.T(sh.Keeper), sh.Look, Loc.T(ShopName(sh)), BeginScene(sh), Female(sh.Look),
                        PortraitOf(sh.Name));
        }

        // ---- the argument's own plane: the shop straight on from the street, a crowd come to watch

        Camera sceneCam;
        RenderTexture sceneTex;
        Shop sceneShop;
        readonly List<(PaperPuppet p, Vector2 at, bool mirror, float phase)> watchers = new();
        float cheerAt = -9f;

        // where the watchers stand: (from the keeper toward the street, across), in two loose rows
        static readonly Vector2[] WatchSlots =
        {
            new(1.15f, -2.45f), new(1.95f, -1.7f), new(1.2f, -0.85f), new(2.05f, -0.05f),
            new(1.25f, 0.8f), new(2.0f, 1.6f), new(1.15f, 2.4f), new(2.2f, 2.95f),
        };

        /// <summary>
        /// 讲价's backdrop (the user, 2026-11-30: 进入吵架时进入另一个平面进行砍价，背景是店铺，后面有人群): the shop seen straight
        /// on from the street, a little from above; its keeper and oneself out of it (they are the two big figures in front),
        /// the passers-by gone and a crowd standing in front of the shop to watch. Drawn into a texture the haggle's screen
        /// fills itself with; the street's own camera rests meanwhile.
        /// </summary>
        RenderTexture BeginScene(Shop sh)
        {
            sceneShop = sh;
            if (sceneCam == null)
            {
                var go = new GameObject("ArgumentCam");
                go.transform.SetParent(transform, false);
                sceneCam = go.AddComponent<Camera>();
                sceneCam.orthographic = true;
                sceneCam.orthographicSize = 2.8f;
                sceneCam.nearClipPlane = 0.2f;
                sceneCam.farClipPlane = 40f;
                sceneCam.clearFlags = CameraClearFlags.SolidColor;
                sceneCam.backgroundColor = UIKit.Paper;
                sceneTex = new RenderTexture(1920, 1080, 24) { name = "ArgumentPlane", antiAliasing = 2 };
                sceneCam.targetTexture = sceneTex;
                var cd = go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ??
                         go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                cd.renderShadows = true;
                cd.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
                cd.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.On;
            }
            var face = sh.Face.normalized;
            var across = new Vector2(-face.y, face.x);   // (to the right on the screen)
            float g = Ground(sh.KeeperAt);
            var rot = Quaternion.LookRotation(new Vector3(-face.x, 0f, -face.y)) * Quaternion.Euler(8f, 0f, 0f);
            sceneCam.transform.SetPositionAndRotation(W(sh.KeeperAt + face * 4.4f, g + 1.85f), rot);
            sceneCam.gameObject.SetActive(true);
            cam.enabled = false;
            foreach (var s2 in shops) if (s2 == sh && s2.P != null) s2.P.P.Show(false);
            player?.P.Show(false);
            foreach (var f in town) if (f != null && !f.Gone) f.P?.Show(false);
            // the crowd: made for this argument, no one in the keeper's own look (they would seem him twice)
            foreach (var w in watchers) w.p.Destroy();
            watchers.Clear();
            var looks = CrowdLooks.OrderBy(_ => rng.Next()).ToArray();   // (each a different one)
            // (none when the user's drawn onlookers stand behind the two instead: HaggleScreen.BuildCrowd)
            while (!HaggleScreen.CrowdArt && watchers.Count < WatchSlots.Length)
            {
                var pp = PaperPuppet.Make(looks[watchers.Count % looks.Length], "Watcher", transform, GuestViews.BlobShadow);
                if (pp == null) break;
                watchers.Add((pp, Vector2.zero, false, (float)rng.NextDouble() * 3f));
            }
            for (int i = 0; i < watchers.Count; i++)
            {
                var slot = WatchSlots[i];
                var at = sh.KeeperAt + face * slot.x + across * (slot.y + ((float)rng.NextDouble() - 0.5f) * 0.3f);
                watchers[i] = (watchers[i].p, at, slot.y > 0f, watchers[i].phase);
                watchers[i].p.Show(true);
            }
            return sceneTex;
        }

        /// <summary>Back to the street: its camera, its people.</summary>
        void EndScene()
        {
            if (sceneShop == null) return;
            if (sceneShop.P != null) sceneShop.P.P.Show(true);
            sceneShop = null;
            if (sceneCam) sceneCam.gameObject.SetActive(false);
            cam.enabled = true;
            player?.P.Show(true);
            foreach (var f in town) if (f != null && !f.Gone) f.P?.Show(true);
            foreach (var w in watchers) w.p.Show(false);
        }

        /// <summary>The watchers at ease, turned to the two arguing; a hop when one of them scores (HaggleScreen.Cheer).</summary>
        void PoseWatchers(float t)
        {
            if (sceneShop == null || sceneCam == null) return;
            var look = sceneCam.transform.rotation;
            for (int i = 0; i < watchers.Count; i++)
            {
                var (p, at, mirror, phase) = watchers[i];
                float u = (t - cheerAt - i * 0.05f) / 0.5f;
                float hop = u is > 0 and < 1 ? Mathf.Sin(u * Mathf.PI) * 0.16f : 0f;
                float h = Ground(at);
                var pose = u is > 0 and < 1 ? PaperPuppet.Serve(t + phase, u) : PaperPuppet.Idle(t, phase);
                p.Put(W(at, h) + Vector3.up * hop, mirror, pose, h, look);
            }
        }

        /// <summary>
        /// The user's 立绘 of a shop's keeper for the argument (人物立绘.psd: Unity/Tools/portraits.py): the 屠夫 at the 肉铺,
        /// the 老太 at the 菜铺, the 小女孩老板 at the 调料铺; each one's look in the street the paper figure it was drawn from
        /// (gongren_butcher, laofu_pink, guniang). The stalls' keepers have none yet.
        /// </summary>
        static string PortraitOf(string shop) => shop switch { "Butcher" => "butcher", "Greengrocer" => "granny", "Seasoning" => "girl", _ => null };

        /// <summary>A woman's look (the 大娘, 大嫂, 老妪 keepers): 她 is said of her.</summary>
        static bool Female(string look) => look != null && (look.StartsWith("laofu") || look.StartsWith("furen") || look.StartsWith("guniang"));

        static string ShopName(Shop sh) => sh.Vendor switch { "菜贩" => "菜铺", "调料" => "调料铺", _ => sh.Vendor ?? "" };

        /// <summary>Back from the duel: the day's price settled (if a word was said: one haggle a day), then the goods or
        /// the keeper again with how things stand.</summary>
        void OnHaggled(HaggleDuel d, bool goods)
        {
            EndScene();
            if (IsOpen) Sound.Music("theme", 1.5f);
            ui.gameObject.SetActive(true);
            var sh = talkShop;
            if (sh == null || !IsOpen) return;
            bool said = d != null && d.Over;
            if (said) session.SettleHaggle(VendorOf(sh), d.Cut);
            if (goods && said) OpenShop(sh);
            else Greet(sh);
        }

        /// <summary>The keyboard (GameFlow.HandleKeys; W A S D and the arrows walk, in PlayerInput): in an argument its own
        /// keys (HaggleScreen.Keys); on a shop's page Esc shuts it; at a shop 1–3 its keeper's buttons; Esc 回店里.</summary>
        public void Keys()
        {
            if (!IsOpen) return;
            if (haggle && haggle.IsOpen) { haggle.Keys(); return; }
            if (page.IsOpen) { if (KeyInput.Back) page.Close(); return; }
            if (prompt.gameObject.activeSelf)
            {
                int n = KeyInput.Number();
                if (n >= 0) { KeyInput.PressNth(buttonRow, n); return; }
            }
            if (KeyInput.Back) Close();
        }

        /// <summary>Walked away from the shop (or into its page): the talk ends.</summary>
        void EndTalk()
        {
            talk = Talk.None;
            talkShop = null;
            prompt.gameObject.SetActive(false);
            hint.gameObject.SetActive(true);
        }


        // ------------------------------------------------------------------ open / close

        public void Open()
        {
            if (IsOpen) return;
            gameObject.SetActive(true);
            IsOpen = true;
            if (player != null)
            {
                player.At = Snap(new Vector2(15.6f, -12.7f));   // over the bridge from the far bank
                player.Path = null;
            }
            near = openOnArrive = null;
            viewSize = ViewSize;
            pivot = Clamp(player?.At ?? new Vector2(3.2f, -10f));
            EndTalk();
            page.Closed += OnPageClosed;
        }

        public void Close()
        {
            if (!IsOpen) return;
            if (page.IsOpen) page.Close();
            if (haggle && haggle.IsOpen) haggle.Leave();
            page.Closed -= OnPageClosed;
            IsOpen = false;
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>Back from a shop's page: its keeper again, with how things stand.</summary>
        void OnPageClosed()
        {
            if (IsOpen && near != null) Greet(near);
        }

        void OpenShop(Shop sh)
        {
            if (sh == null) return;
            if (sh.Vendor == null || !page.HasStall(sh.Vendor)) { Toast(Loc.T("这家今天没有你要的货")); return; }
            talk = Talk.Greet;
            page.OpenAt(sh.Vendor, Loc.T("回到街上"), street: true);
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            if (!IsOpen) return;
            float dt = Time.deltaTime, t = Time.time;
            bool busy = page.IsOpen || LoadingScreen.Showing || haggle && haggle.IsOpen;
            if (!busy) PlayerInput(dt);
            StepFigure(player, dt, t, true);
            for (int i = 0; i < town.Count; i++) Townsperson(town[i], dt, t);   // (by index: one gone is replaced in its place)
            UpdateKoi(dt, t);
            foreach (var sh in shops)
                if (sh.P != null) Put(sh.P, t, sh.Face);
            PoseWatchers(t);
            // the shop one stands at: its keeper speaks (its roof stays where it is: the user, 2026-11-30, "房屋屋顶不要飞起来";
            // the keeper, just inside the front, shows under the eave)
            Shop at = null;
            float best = 2.0f;
            if (player != null)
                foreach (var sh in shops)
                {
                    float d = Vector2.Distance(player.At, sh.Spot);
                    if (d < best) { best = d; at = sh; }
                }
            if (at != near && !(haggle && haggle.IsOpen))
            {
                if (near != null) EndTalk();
                near = at;
                if (near != null && !page.IsOpen) Greet(near);
            }
            if (openOnArrive != null && player != null && player.Path == null && Vector2.Distance(player.At, openOnArrive.Spot) < 0.8f)
            {
                var sh = openOnArrive;
                openOnArrive = null;
                OpenShop(sh);
            }
            moneyText.text = Loc.T("集市") + "　·　" + Loc.F("钱 {0} 文", session.Cash / 100);
            if (toastText.transform.parent.gameObject.activeSelf && Time.unscaledTime > toastUntil) toastText.transform.parent.gameObject.SetActive(false);
            Follow(dt);
        }

        void PlayerInput(float dt)
        {
            if (player == null) return;
            // keys: up the screen, down, left, right
            var kb = Keyboard.current;
            Vector2 k = Vector2.zero;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) k.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) k.y -= 1;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) k.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) k.x -= 1;
            }
            if (k != Vector2.zero)
            {
                var fwd = B(Offset + Flat(view * Vector3.forward));
                var right = B(Offset + Flat(view * Vector3.right));
                var dir = (fwd.normalized * k.y + right.normalized * k.x).normalized;
                player.Path = null;
                openOnArrive = null;
                var next = player.At + dir * player.Speed * dt;
                if (Walkable(next, 0.12f)) player.At = next;
                else if (Walkable(new Vector2(next.x, player.At.y), 0.12f)) player.At = new Vector2(next.x, player.At.y);
                else if (Walkable(new Vector2(player.At.x, next.y), 0.12f)) player.At = new Vector2(player.At.x, next.y);
                player.Dir = dir;
                player.Walking = true;
                player.Keyed = true;
                return;
            }
            player.Keyed = false;
            // a tap (not a drag) on the street: walk there; on a shop or its keeper: walk to its counter and open its page
            Vector2? tap = null;
            if (Touch.activeTouches.Count > 0)
            {
                var tc = Touch.activeTouches[0];
                if (tc.phase == UnityEngine.InputSystem.TouchPhase.Began) { pressing = !OverUi(tc.touchId); pressAt = tc.screenPosition; pressTime = Time.unscaledTime; }
                else if (tc.phase == UnityEngine.InputSystem.TouchPhase.Ended && pressing)
                {
                    pressing = false;
                    if ((tc.screenPosition - pressAt).magnitude < 24 && Time.unscaledTime - pressTime < 0.6f) tap = tc.screenPosition;
                }
            }
            else if (Mouse.current != null)
            {
                var m = Mouse.current;
                if (m.leftButton.wasPressedThisFrame) { pressing = !OverUi(-1); pressAt = m.position.ReadValue(); pressTime = Time.unscaledTime; }
                else if (m.leftButton.wasReleasedThisFrame && pressing)
                {
                    pressing = false;
                    if ((m.position.ReadValue() - pressAt).magnitude < 24 && Time.unscaledTime - pressTime < 0.6f) tap = m.position.ReadValue();
                }
            }
            if (tap is { } sp) TapAt(sp);
        }

        static bool OverUi(int pointerId)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            return pointerId >= 0 ? es.IsPointerOverGameObject(pointerId) : es.IsPointerOverGameObject();
        }

        void TapAt(Vector2 screen)
        {
            var ray = cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Offset);
            if (!plane.Raycast(ray, out float d)) return;
            var b = B(ray.GetPoint(d));
            var sh = shops.FirstOrDefault(s => s.Area.Contains(b) || Vector2.Distance(s.KeeperAt, b) < 0.8f);
            WalkTo(sh != null ? sh.Spot : b);
            openOnArrive = sh;
        }

        /// <summary>The player walks to a place (the nearest free one), round what stands in the way.</summary>
        public void WalkTo(Vector2 target)
        {
            if (player == null) return;
            player.Path = FindPath(player.At, Snap(target));
            player.Leg = 0;
        }

        // ------------------------------------------------------------------ the figures

        void Townsperson(Figure f, float dt, float t)
        {
            if (f == null || f.P == null) return;
            if (f.Gone)
            {   // out of the street: in a moment someone new comes in at one of its ends
                if ((f.Wait -= dt) > 0f) return;
                var nf = NewTownsfolk(false);
                if (nf == null) return;
                int i = town.IndexOf(f);
                if (i >= 0) town[i] = nf;
                if (sceneShop != null) nf.P?.Show(false);   // (in from the street's end while an argument is shown: not in it)
                return;
            }
            if (f.Standing)
            {
                f.Stay -= dt;
                // looking round now and then; at the goods, reaching for them now and then
                if ((f.Glance -= dt) <= 0f) f.Glance = 3f + 3.5f * (float)rng.NextDouble();
                if (Spots[f.Slot].goods)
                {
                    if (f.Reach < 0f && rng.NextDouble() < dt * 0.35) f.Reach = 0f;
                    if (f.Reach >= 0f && (f.Reach += dt / 0.9f) >= 1f) f.Reach = -1f;
                }
                var face = f.Glance < 1.1f ? -f.Face : f.Face;   // (now and then a look back over the street)
                f.Walking = false;
                f.Side = Vector2.MoveTowards(f.Side, Vector2.zero, dt * 0.6f);
                Put(f, t, face);
                if (f.Stay <= 0f) NextLeg(f);
                return;
            }
            if (f.Path == null)
            {
                if (f.Slot >= 0 && (f.At - Spots[f.Slot].at).sqrMagnitude < 0.04f) { Arrive(f); Put(f, t, f.Face); return; }
                if (f.Exit)
                {
                    f.P.Destroy();
                    f.Gone = true;
                    f.Wait = 0.4f + 2.6f * (float)rng.NextDouble();
                    return;
                }
                NextLeg(f);
            }
            StepWalker(f, dt, t);
        }

        /// <summary>A townsperson walking its way: on along its path, stepping aside (to its right) for whoever is in the way
        /// rather than stopping, slowing only when someone is right in front of it.</summary>
        void StepWalker(Figure f, float dt, float t)
        {
            f.Walking = false;
            if (f.Path == null || f.Leg >= f.Path.Count) { f.Path = null; Put(f, t, f.Dir); return; }
            var target = f.Path[f.Leg];
            var d = target - f.At;
            var dir = d.sqrMagnitude > 1e-6f ? d.normalized : f.Dir;
            var right = new Vector2(dir.y, -dir.x);
            // its own line along the way (coming in onto the way itself over the last steps to where it stops) ...
            float left = d.magnitude;
            for (int k = f.Leg + 1; k < f.Path.Count && left < 3f; k++) left += (f.Path[k] - f.Path[k - 1]).magnitude;
            var want = right * f.Lane * Mathf.Clamp01((left - 0.6f) / 2f);
            // ... and out of the way of whoever is ahead or beside (the player given more room), slowing right behind one
            float slow = 1f;
            foreach (var o in Others(f))
            {
                var rel = f.Pos - (o == player ? o.At : o.Pos);
                float dist = rel.magnitude, give = o == player ? 1.3f : 1.1f;
                if (dist > give || dist < 1e-4f) continue;
                float ahead = Vector2.Dot(-rel, dir), lat = Vector2.Dot(rel, right);
                if (ahead < -0.3f) continue;   // (behind: not in its way)
                float side = Mathf.Abs(lat) < 0.08f ? 1f : Mathf.Sign(lat);   // (straight ahead: keep to the right)
                want += right * side * (o == player ? 1.0f : 0.9f) * (give - dist) / give;
                // (behind one going its way, or one standing, it slows; one coming the other way it just passes, squeezing
                // by in a narrow place, so nobody is held up on the bridge)
                bool following = o != player && (!o.Walking || Vector2.Dot(o.Dir, dir) > 0.3f);
                if (ahead > 0f && dist < 0.5f && following) slow = Mathf.Min(slow, 0.4f);
            }
            // ... and not one behind another as the camera sees it (along its line of sight a figure covers the ground 2.5 m
            // behind it): going the same way as another, or past one standing, it steps to the side (never back: only across
            // its way) that takes it out from behind on the screen
            var r3 = view * Vector3.right;
            float sideways = Vector2.Dot(right, new Vector2(r3.x, r3.z).normalized);   // (how much a step to its right moves it across the screen)
            if (Mathf.Abs(sideways) > 0.3f)
            {
                var sf = OnScreen(f.Pos);
                foreach (var o in Others(f))
                {
                    var op = o == player ? o.At : o.Pos;
                    if ((f.Pos - op).sqrMagnitude < 1.21f) continue;   // (closer: passing it, above, sees to that)
                    var so = OnScreen(op);
                    float da = sf.x - so.x, du = sf.y - so.y;
                    if (Mathf.Abs(da) >= 0.6f || Mathf.Abs(du) >= 1.2f) continue;
                    if (o != player && o.Walking && Vector2.Dot(o.Dir, dir) <= 0.3f) continue;   // (coming the other way: soon past)
                    float away = da > 0f || da == 0f && f.GetHashCode() > o.GetHashCode() ? 1f : -1f;
                    want += right * (away * Mathf.Sign(sideways)) * 0.8f * (0.6f - Mathf.Abs(da)) / 0.6f;
                }
            }
            if (want.magnitude > 1.3f) want = want.normalized * 1.3f;
            f.Side = Vector2.MoveTowards(f.Side, want, dt * 0.9f);
            // held inside where one may walk: as far out along it as is clear (smoothly, so no jumping at an edge)
            if (!Walkable(f.Pos, 0.1f))
            {
                float lo = 0f, hi = 1f;
                for (int k = 0; k < 6; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Walkable(f.At + f.Side * mid, 0.1f)) lo = mid; else hi = mid;
                }
                f.Side *= lo;
            }
            float step = f.Speed * slow * dt;
            if (d.magnitude <= step) { f.At = target; f.Leg++; }
            else f.At += dir * step;
            f.Dir = dir;
            f.Walking = true;
            if (f.Leg >= f.Path.Count) f.Path = null;
            Put(f, t, f.Dir);
        }

        void StepFigure(Figure f, float dt, float t, bool isPlayer)
        {
            if (f == null || f.P == null) return;
            if (!(isPlayer && f.Keyed)) f.Walking = false;
            if (f.Path != null)
            {
                if (f.Leg >= f.Path.Count) f.Path = null;
                else
                {
                    var target = f.Path[f.Leg];
                    var d = target - f.At;
                    float step = f.Speed * dt;
                    if (d.magnitude <= step) { f.At = target; f.Leg++; }
                    else f.At += d.normalized * step;
                    if (d.sqrMagnitude > 1e-6f) f.Dir = d.normalized;
                    f.Walking = true;
                }
            }
            Put(f, t, f.Dir);
        }

        IEnumerable<Figure> Others(Figure f)
        {
            if (player != null && player != f) yield return player;
            foreach (var o in town)
                if (o != null && o != f && !o.Gone) yield return o;
            foreach (var sh in shops)
                if (sh.P != null) yield return sh.P;
        }

        void Put(Figure f, float t, Vector2 face)
        {
            if (warming) return;
            var at = f.Pos;
            float h = Ground(at);
            var right = view * Vector3.right;
            f.Mirror = Vector2.Dot(new Vector2(right.x, right.z), face) < 0;
            var pose = f.Walking ? PaperPuppet.Walk(t + f.Phase) : f.Reach >= 0f ? PaperPuppet.Serve(t, f.Reach) : PaperPuppet.Idle(t, f.Phase);
            f.P.Put(W(at, h), f.Mirror, pose, h, view);
        }

        /// <summary>The height one stands at: what is under one, looked for from 1.8 m (nothing one walks on is higher: the
        /// bridge's top is 1.3 m), so never the shops' front beams or roofs over one (their frames, floors and all, collide).</summary>
        /// <summary>Where a place on the ground shows on the screen: metres across it and up it.</summary>
        Vector2 OnScreen(Vector2 b)
        {
            var r = view * Vector3.right;
            var u = view * Vector3.up;
            return new Vector2(b.x * r.x + b.y * r.z, b.x * u.x + b.y * u.z);
        }

        float Ground(Vector2 b)
        {
            var from = W(b, 1.8f);
            return Physics.Raycast(from, Vector3.down, out var hit, 12f, EnvMask, QueryTriggerInteraction.Ignore) ? hit.point.y : Offset.y;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.normalized; }

        // ------------------------------------------------------------------ where one may walk, the way there

        static bool Walkable(Vector2 p, float margin)
        {
            if (!Walk.Any(r => r.Contains(p))) return false;
            foreach (var r in Blocks)
                if (p.x > r.xMin - margin && p.x < r.xMax + margin && p.y > r.yMin - margin && p.y < r.yMax + margin) return false;
            foreach (var c in Rounds)
                if ((p - new Vector2(c.x, c.y)).magnitude < c.z + margin) return false;
            return true;
        }

        Vector2 CellCenter(int i, int j) => gridOrigin + new Vector2((i + 0.5f) * Cell, (j + 0.5f) * Cell);

        (int, int) CellOf(Vector2 p) => (Mathf.Clamp(Mathf.FloorToInt((p.x - gridOrigin.x) / Cell), 0, gw - 1),
                                         Mathf.Clamp(Mathf.FloorToInt((p.y - gridOrigin.y) / Cell), 0, gh - 1));

        /// <summary>The nearest free place to p.</summary>
        Vector2 Snap(Vector2 p)
        {
            var (ci, cj) = CellOf(p);
            if (free[ci, cj] && Walkable(p, 0.12f)) return p;
            for (int r = 1; r < 40; r++)
                for (int di = -r; di <= r; di++)
                    for (int dj = -r; dj <= r; dj++)
                    {
                        if (Mathf.Abs(di) != r && Mathf.Abs(dj) != r) continue;
                        int i = ci + di, j = cj + dj;
                        if (i >= 0 && j >= 0 && i < gw && j < gh && free[i, j]) return CellCenter(i, j);
                    }
            return p;
        }

        /// <summary>A* over the grid (8 ways, no corner cutting), then straightened where the way is clear.</summary>
        List<Vector2> FindPath(Vector2 from, Vector2 to)
        {
            var (si, sj) = CellOf(from);
            var (ti, tj) = CellOf(to);
            if (!free[ti, tj]) return new List<Vector2> { to };
            var g = new Dictionary<int, float>();
            var came = new Dictionary<int, int>();
            var open = new SortedSet<(float f, int id)>();
            int Id(int i, int j) => i * gh + j;
            int start = Id(si, sj), goal = Id(ti, tj);
            g[start] = 0;
            open.Add((0, start));
            int guard = 0;
            while (open.Count > 0 && guard++ < 60000)
            {
                var cur = open.Min;
                open.Remove(cur);
                if (cur.id == goal) break;
                int ci = cur.id / gh, cj = cur.id % gh;
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        if (di == 0 && dj == 0) continue;
                        int ni = ci + di, nj = cj + dj;
                        if (ni < 0 || nj < 0 || ni >= gw || nj >= gh || !free[ni, nj]) continue;
                        if (di != 0 && dj != 0 && (!free[ci + di, cj] || !free[ci, cj + dj])) continue;
                        int nid = Id(ni, nj);
                        float ng = g[cur.id] + (di != 0 && dj != 0 ? 1.414f : 1f) + Tight(ni, nj);
                        if (g.TryGetValue(nid, out float old) && old <= ng) continue;
                        if (g.ContainsKey(nid)) open.Remove((old + Heur(ni, nj, ti, tj), nid));
                        g[nid] = ng;
                        came[nid] = cur.id;
                        open.Add((ng + Heur(ni, nj, ti, tj), nid));
                    }
            }
            if (!came.ContainsKey(goal) && start != goal) return new List<Vector2> { to };
            var cells = new List<Vector2>();
            for (int id = goal; id != start; id = came[id]) cells.Add(CellCenter(id / gh, id % gh));
            cells.Reverse();
            if (cells.Count > 0) cells[cells.Count - 1] = to;
            else cells.Add(to);
            // straighten: from each point, on to the furthest one in clear sight that goes no closer by the stalls, lamps,
            // planters and edges than the way found did (so the ways stay in the open middle, not along the stalls' corners)
            var tight = new float[cells.Count + 1];
            for (int c = 0; c < cells.Count; c++)
            {
                var (ci, cj) = CellOf(cells[c]);
                tight[c + 1] = tight[c] + Tight(ci, cj);
            }
            var path = new List<Vector2>();
            var at = from;
            int k = 0;
            while (k < cells.Count)
            {
                int far = k;
                for (int m = cells.Count - 1; m > k; m--)
                    if (Clear(at, cells[m], tight[m + 1] - tight[k] + 0.01f)) { far = m; break; }
                path.Add(cells[far]);
                at = cells[far];
                k = far + 1;
            }
            return path;
        }

        static float Heur(int i, int j, int ti, int tj)
        {
            int dx = Mathf.Abs(i - ti), dy = Mathf.Abs(j - tj);
            return Mathf.Max(dx, dy) + 0.414f * Mathf.Min(dx, dy);
        }

        /// <summary>A straight way from a to b: every cell on it free, and (given) no more tightness on it than that.</summary>
        bool Clear(Vector2 a, Vector2 b, float allowed = float.MaxValue)
        {
            float len = (b - a).magnitude, sum = 0f;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 0.1f));
            int li = -1, lj = -1;
            for (int s = 1; s <= n; s++)
            {
                var p = Vector2.Lerp(a, b, s / (float)n);
                var (i, j) = CellOf(p);
                if (!free[i, j]) return false;
                if (i == li && j == lj) continue;
                li = i; lj = j;
                if ((sum += Tight(i, j)) > allowed) return false;
            }
            return true;
        }

        const int RoomCap = 4;   // cells (1 m): room enough, no cost

        /// <summary>The extra cost of a step into a cell close to where one can't walk (the closer, the more).</summary>
        float Tight(int i, int j) => room[i, j] >= RoomCap ? 0f : (RoomCap - room[i, j]) * 0.6f;

        // ------------------------------------------------------------------ the camera

        float viewSize = ViewSize;

        /// <summary>Close over the player, always over the street, never past the modelled town at any edge of the screen.</summary>
        void Follow(float dt)
        {
            var target = player != null ? player.At + new Vector2(-0.4f, 1.2f) : pivot;
            viewSize = ViewSize;
            pivot = Vector2.Lerp(pivot, Clamp(target), 1 - Mathf.Exp(-5f * dt));
            Place(pivot);
        }

        void Place(Vector2 p)
        {
            cam.orthographicSize = viewSize;
            var fwd = view * Vector3.forward;
            cam.transform.SetPositionAndRotation(W(p, 0.4f) - fwd * Distance, view);
            float s = viewSize, sin = Mathf.Sin(view.eulerAngles.x * Mathf.Deg2Rad);
            float along = s * Mathf.Cos(view.eulerAngles.x * Mathf.Deg2Rad) / sin;
            float deepest = Distance + along + 3f, halfWide = s * cam.aspect;
            cam.nearClipPlane = Mathf.Max(0.3f, Distance - along - 12f / sin - 1f);
            cam.farClipPlane = Mathf.Sqrt(deepest * deepest + halfWide * halfWide + s * s) / 0.95f + 0.5f;
        }

        /// <summary>The pivot kept inside the street's room and so that the screen's four corners see the town's ground.</summary>
        Vector2 Clamp(Vector2 p)
        {
            Place(Vector2.zero);
            var plane = new Plane(Vector3.up, Offset);
            float lx = float.MinValue, hx = float.MaxValue, ly = float.MinValue, hy = float.MaxValue;
            foreach (var v in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) })
            {
                var ray = cam.ViewportPointToRay(new Vector3(v.x, v.y, 0));
                if (!plane.Raycast(ray, out float d)) continue;
                var o = B(ray.GetPoint(d));
                lx = Mathf.Max(lx, Scenery.xMin - o.x);
                hx = Mathf.Min(hx, Scenery.xMax - o.x);
                ly = Mathf.Max(ly, Scenery.yMin - o.y);
                hy = Mathf.Min(hy, Scenery.yMax - o.y);
            }
            lx = Mathf.Max(lx, PivotRoom.xMin);
            hx = Mathf.Min(hx, PivotRoom.xMax);
            ly = Mathf.Max(ly, PivotRoom.yMin);
            hy = Mathf.Min(hy, PivotRoom.yMax);
            return new Vector2(lx <= hx ? Mathf.Clamp(p.x, lx, hx) : (lx + hx) / 2, ly <= hy ? Mathf.Clamp(p.y, ly, hy) : (ly + hy) / 2);
        }

        // ------------------------------------------------------------------ for the screenshot run

        /// <summary>Where a shop's counter is (for the screenshot run's walk).</summary>
        public Vector2 SpotOf(string shop) => shops.FirstOrDefault(s => s.Name == shop)?.Spot ?? Vector2.zero;
        public bool Arrived => player == null || player.Path == null;
        public void DemoOpen(string shop) => OpenShop(shops.FirstOrDefault(s => s.Name == shop));

        /// <summary>For the screenshot run: 讲价 at the shop one stands at; the duel's screen.</summary>
        public void DemoHaggle() { if (talkShop != null) Haggle(talkShop); }
        public HaggleScreen Haggling => haggle;

        /// <summary>For the recording's pointer: a point of the street's ground (street metres) on the screen (pixels).</summary>
        public Vector2 ScreenOf(Vector2 b) => cam ? (Vector2)cam.WorldToScreenPoint(W(b)) : Vector2.zero;

        /// <summary>Where the player stands (street metres).</summary>
        public Vector2 PlayerAt => player?.At ?? Vector2.zero;

        /// <summary>For the recording's pointer: the keeper's buttons under what they say (0: 讲价 or 看货 …), and 回店里.</summary>
        public RectTransform DemoTalkButton(int i) => prompt.gameObject.activeSelf && buttonRow.Find("B" + i) is RectTransform rt ? rt : null;
        public RectTransform DemoBackButton => ui ? (RectTransform)ui.transform.Find("Back") : null;

        /// <summary>The player walks there as a tap on the street would send them (and nothing opens on arriving).</summary>
        public void DemoWalk(Vector2 b)
        {
            openOnArrive = null;
            WalkTo(b);
        }

        /// <summary>For the screenshot run: the crowd now: walking, standing, pairs closer than 0.45 m, the closest pair; and
        /// as the camera sees it (round the player): the biggest group of figures, the player too, overlapping on the screen.</summary>
        readonly Dictionary<(Figure, Figure), float> overlapSince = new();

        public (int walking, int standing, int close, float nearest, int group, float longest, string who) CrowdStats()
        {
            var live = town.Where(f => f != null && !f.Gone && f.P != null).ToList();
            int close = 0;
            float nearest = 99f;
            for (int i = 0; i < live.Count; i++)
                for (int j = i + 1; j < live.Count; j++)
                {
                    float d = Vector2.Distance(live[i].Pos, live[j].Pos);
                    nearest = Mathf.Min(nearest, d);
                    if (d < 0.45f) close++;
                }
            if (player == null) return (live.Count(f => f.Walking), live.Count(f => f.Standing), close, nearest, 0, 0f, "");
            var me = OnScreen(player.At);
            var figs = live.Append(player).Where(f => { var q = OnScreen(f == player ? f.At : f.Pos); return Mathf.Abs(q.x - me.x) < 7.5f && Mathf.Abs(q.y - me.y) < 4f; }).ToList();
            var seen = figs.Select(f => OnScreen(f == player ? f.At : f.Pos)).ToList();
            var grp = Enumerable.Range(0, seen.Count).ToArray();
            int Root(int a) { while (grp[a] != a) a = grp[a] = grp[grp[a]]; return a; }
            // how long each pair now overlapping has been (a second or so: passing by; long: standing together)
            var now = new HashSet<(Figure, Figure)>();
            for (int i = 0; i < seen.Count; i++)
                for (int j = i + 1; j < seen.Count; j++)
                    if (Mathf.Abs(seen[i].x - seen[j].x) < 0.5f && Mathf.Abs(seen[i].y - seen[j].y) < 1.0f)
                    {
                        grp[Root(i)] = Root(j);
                        var key = figs[i].GetHashCode() < figs[j].GetHashCode() ? (figs[i], figs[j]) : (figs[j], figs[i]);
                        now.Add(key);
                        if (!overlapSince.ContainsKey(key)) overlapSince[key] = Time.unscaledTime;
                    }
            foreach (var key in overlapSince.Keys.Where(k => !now.Contains(k)).ToList()) overlapSince.Remove(key);
            float longest = overlapSince.Count == 0 ? 0f : overlapSince.Values.Max(v => Time.unscaledTime - v);
            string Tag(Figure f) => f == player ? $"P({f.At.x:0.0},{f.At.y:0.0})" : $"{(f.Standing ? "S" : f.Walking ? "W" : "-")}({f.Pos.x:0.0},{f.Pos.y:0.0})";
            int group = 0;
            string who = "";
            if (seen.Count > 0)
            {
                var big = Enumerable.Range(0, seen.Count).GroupBy(Root).OrderByDescending(g => g.Count()).First();
                group = big.Count();
                if (group >= 3)
                    who = string.Join(" ", big.Select(i => figs[i] == player ? $"P({figs[i].At.x:0.0},{figs[i].At.y:0.0})"
                        : $"{(figs[i].Standing ? "S" : figs[i].Walking ? "W" : "-")}({figs[i].Pos.x:0.0},{figs[i].Pos.y:0.0})"));
            }
            if (longest >= 3f)
            {
                var (a, b) = overlapSince.OrderBy(kv => kv.Value).First().Key;
                who += $" long:{Tag(a)}+{Tag(b)}";
            }
            return (live.Count(f => f.Walking), live.Count(f => f.Standing), close, nearest, group, longest, who);
        }
    }
}
