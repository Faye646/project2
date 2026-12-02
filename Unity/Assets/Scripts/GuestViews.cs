using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// The guests and the 小二 in the hall, as paper figures (PaperPuppet, from the user's drawings): guests walk up to the
    /// door and wait there for a table, walk in between the tables to their stool, sit, eat once their food is on the
    /// table, get up and leave; the 小二 brings each table what the kitchen has served. Plus a bubble over each table with
    /// its state (等菜 with the patience left, 催单, 用餐, the bill) and one by the door for those waiting.
    /// The tables are the shop's D_Table_&lt;n&gt; with their stools D_Stool_&lt;n&gt;_&lt;k&gt; (初始·1桌: D_Stool_1…4); the
    /// floor D_Floor, the corridor to the kitchen C_Floor, the door Spot_Queue_1….
    /// </summary>
    public class GuestViews : MonoBehaviour
    {
        /// <summary>A bubble over a table (or the door): a world-space card that faces the camera.</summary>
        class Bubble
        {
            public RectTransform Rt;
            public Text Text;
            public Image Bg, Bar;
            public string Flash;
            public float FlashUntil;
        }

        /// <summary>One dining table: its top, the stools round it, what stands on it already (the cups), the dishes
        /// served on it and the seat of whoever ordered each, and its bubble.</summary>
        class TableSpot
        {
            public Transform Table;
            public readonly List<Transform> Stools = new();
            public readonly List<Vector3> Seats = new();
            public Vector3 Top;
            public Rect Rect;                                           // the top, seen from above (x, z)
            public readonly List<(Vector2 c, float r)> Things = new();  // what stands on it already (the cups)
            public readonly Dictionary<Plate, GameObject> Served = new();
            public readonly Dictionary<Plate, Vector3> ServedSeat = new();
            public Bubble Bubble;
            public Bubble Speech;                                       // a guest's words, over the table bubble
        }

        Camera cam;
        readonly List<TableSpot> tables = new();
        readonly List<Vector3> doorSpots = new();
        Bubble doorBubble;

        /// <summary>How many tables the shop's model has.</summary>
        public int TableCount => tables.Count;

        /// <summary>Takes up a shop (its tables, stools and queue spots); whatever showed the last one goes.</summary>
        public void Setup(Transform level, Camera camera)
        {
            cam = camera;
            Clear();
            var all = level.GetComponentsInChildren<Transform>(true);
            Transform Named(string n) => all.FirstOrDefault(x => x.name == n);
            Vector3 Top(Transform t)
            {
                var b = new Bounds(t.position, Vector3.zero);
                foreach (var r in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                return new Vector3(b.center.x, b.max.y, b.center.z);
            }
            for (int n = 1; ; n++)
            {
                var table = Named($"D_Table_{n}");
                if (!table) break;
                var spot = new TableSpot { Table = table };
                for (int k = 1; k <= 4; k++)
                {
                    var stool = Named($"D_Stool_{n}_{k}") ?? (n == 1 ? Named($"D_Stool_{k}") : null);
                    if (!stool) continue;
                    spot.Stools.Add(stool);
                    spot.Seats.Add(Top(stool));
                }
                spot.Top = Top(table);
                MeasureTable(spot);
                spot.Bubble = MakeBubble($"TableBubble_{n}", spot.Top + Vector3.up * 1.35f);
                spot.Speech = MakeSpeech($"TableSpeech_{n}", spot.Top + Vector3.up * 2.05f);
                tables.Add(spot);
            }
            // queue spots are empties in the white model (Spot_Queue_1…4, on the stepping stones)
            foreach (var t in all.Where(x => x.name.StartsWith("Spot_Queue_")).OrderBy(x => x.name))
                doorSpots.Add(t.position);
            if (doorSpots.Count == 0)
                doorSpots.Add(tables.Count > 0 ? tables[0].Top + new Vector3(0, -tables[0].Top.y, -3f) : Vector3.zero);
            doorBubble = MakeBubble("DoorBubble", doorSpots[0] + Vector3.up * 2.1f);
            curtains = CurtainCloth.Build(level);   // (first: the strips come out of the walls' meshes the colliders are made from)
            BuildColliders(level);
            SetupFloor(level, Named);
        }

        // ------------------------------------------------------------------ collision (the user's ask, 2026-11-28)

        /// <summary>The shop's colliders and the figures' bodies: on the Ignore Raycast layer, so that a tap on the 案台 or a
        /// table for sale goes through them as before; the figures' own rays and casts ask for that layer by name.</summary>
        const int EnvLayer = 2;
        const int EnvMask = 1 << EnvLayer;

        /// <summary>A level whose colliders are made already.</summary>
        class Collided : MonoBehaviour { }

        List<CurtainSheet> curtains = new();
        readonly RaycastHit[] hits = new RaycastHit[24];
        readonly HashSet<Collider> bodies = new();

        /// <summary>Every part of the shop a figure can touch gets a collider of its own shape (a mesh collider on a child,
        /// on the Ignore Raycast layer, with nothing drawn): the steps and the plinth, the floors, the walls, the
        /// furniture, the railings. The figures walk on them (Ground) and slide along them (PathClear).</summary>
        static void BuildColliders(Transform level)
        {
            if (level.GetComponent<Collided>()) return;
            level.gameObject.AddComponent<Collided>();
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !mesh.isReadable || !mf.GetComponent<MeshRenderer>()) continue;
                var go = new GameObject("Collider");
                go.layer = EnvLayer;
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        /// <summary>A figure's body: an upright capsule as tall and wide as its paper figure (measured from its pictures the
        /// first time it is shown), drawn by nothing. It keeps the figure off what it walks past and parts the curtains.</summary>
        CapsuleCollider MakeBody(string name)
        {
            var go = new GameObject(name + "Body");
            go.layer = EnvLayer;
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 1;
            c.radius = 0.18f;
            c.height = 1.3f;
            c.center = new Vector3(0, 0.65f, 0);
            bodies.Add(c);
            return c;
        }

        void DropBody(Figure f)
        {
            if (f?.Body == null) return;
            bodies.Remove(f.Body);
            Destroy(f.Body.gameObject);
            f.Body = null;
        }

        /// <summary>Each body where its figure stands (or sits); sized to the figure once its pictures are up; the curtains
        /// told when the set of bodies changes.</summary>
        void PlaceBodies()
        {
            foreach (var f in figures.Values.Concat(going).Append(waiter))
            {
                if (f?.Body == null || f.P == null) continue;
                bool shown = f.P.Root && f.P.Root.gameObject.activeInHierarchy && (f.G != null || Staffed);
                if (f.Body.enabled != shown) f.Body.enabled = shown;
                if (!shown) continue;
                if (!f.Measured)
                {
                    var rs = f.P.Root.GetComponentsInChildren<SpriteRenderer>();
                    if (rs.Length > 0 && rs.Any(r => r.enabled))
                    {
                        var b = rs.Where(r => r.enabled).Select(r => r.bounds).Aggregate((a, x) => { a.Encapsulate(x); return a; });
                        float hgt = Mathf.Clamp(b.max.y - f.P.Root.position.y, 0.6f, 2.2f);
                        f.Body.height = hgt;
                        f.Body.radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.5f, 0.12f, 0.24f);
                        f.Body.center = new Vector3(0, hgt / 2, 0);
                        f.Measured = true;
                    }
                }
                f.Body.transform.position = f.P.Root.position;
            }
            if (curtains.Count > 0) CurtainCloth.Rest(curtains, bodies.OfType<CapsuleCollider>());   // straight down till brushed
        }

        /// <summary>The ground under a walking figure, from the shop's colliders: each step's tread on the way up and down
        /// (no longer through the steps), the plinth, the floors. Out in the street, where nothing is under it, the route's
        /// own height. Its feet follow the ground at a step's pace, not in a jump.</summary>
        float Ground(Figure f, Vector3 at, float dt)
        {
            var from = new Vector3(at.x, at.y + 0.45f, at.z);
            int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, 1.4f, EnvMask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (bodies.Contains(h.collider) || h.normal.y < 0.6f || h.point.y > at.y + 0.32f) continue;   // (people, walls, a stool's top)
                if (h.point.y > best) best = h.point.y;
            }
            if (float.IsNegativeInfinity(best)) { f.Foot = at.y; return at.y; }
            f.Foot = Mathf.MoveTowards(float.IsNaN(f.Foot) ? best : f.Foot, best, 1.8f * dt);
            return f.Foot;
        }

        /// <summary>The way from `from` to `to` is open (its body would pass nothing of the shop above the ankles: walls, posts,
        /// railings, the furniture; the table it is sitting down at doesn't count). Blocked, it slides along what it met
        /// (`slide`), or stops for the moment; after a second stuck it walks its route regardless for a while.</summary>
        bool PathClear(Figure f, Vector3 from, Vector3 to, out Vector3 slide)
        {
            slide = to;
            if (f.Body == null || Time.time < f.Ghost) return true;
            var d = new Vector3(to.x - from.x, 0, to.z - from.z);
            float len = d.magnitude;
            if (len < 1e-4f) return true;
            float r = Mathf.Min(f.Body.radius, 0.16f);
            var p1 = from + Vector3.up * (0.5f + r);
            var p2 = from + Vector3.up * Mathf.Max(0.5f + r, f.Body.height - r);
            int n = Physics.CapsuleCastNonAlloc(p1, p2, r, d / len, hits, len, EnvMask, QueryTriggerInteraction.Ignore);
            // the table it is going to (a guest to sit down, the 小二 to serve) and its stools are not in its way
            int goal = f.After == Act.SitDown ? f.Table : f == waiter && f.After == Act.Serve ? serveTable : -1;
            Transform own = goal >= 0 && goal < tables.Count ? tables[goal].Table : null;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (bodies.Contains(h.collider) || h.distance <= 0f) continue;   // (people give way by themselves; already inside: let go)
                if (own && (h.collider.transform.IsChildOf(own) || tables[goal].Stools.Any(s => h.collider.transform.IsChildOf(s)))) continue;
                var nrm = new Vector3(h.normal.x, 0, h.normal.z).normalized;
                var along = d - nrm * Vector3.Dot(d, nrm);
                slide = from + along * 0.8f;
                return false;
            }
            return true;
        }


        void Clear()
        {
            foreach (var f in figures.Values.Concat(going).Append(waiter))
            {
                f?.P?.Destroy();
                DropBody(f);
            }
            bodies.RemoveWhere(c => !c);
            figures.Clear();
            going.Clear();
            waiter = null;
            grid = null;
            toServe.Clear();
            carrying.Clear();
            delivered.Clear();
            seen.Clear();
            foreach (var t in tables)
            {
                foreach (var go in t.Served.Values)
                    if (go) Destroy(go);
                if (t.Bubble?.Rt) Destroy(t.Bubble.Rt.gameObject);
                if (t.Speech?.Rt) Destroy(t.Speech.Rt.gameObject);
            }
            tables.Clear();
            doorSpots.Clear();
            if (doorBubble?.Rt) Destroy(doorBubble.Rt.gameObject);
            doorBubble = null;
        }

        /// <summary>
        /// A table's top, from its mesh (the level models are imported readable): the top board's surface is as high as
        /// the vertices along its edge go, where dishes stand; whatever stands higher on it (the cups) is gathered into
        /// round things kept clear of. Without the vertices: 6 cm under the top of its box, as the cups stand.
        /// </summary>
        static void MeasureTable(TableSpot spot)
        {
            var table = spot.Table;
            var b = new Bounds(table.position, Vector3.zero);
            foreach (var r in table.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            spot.Rect = Rect.MinMaxRect(b.min.x + 0.03f, b.min.z + 0.03f, b.max.x - 0.03f, b.max.z - 0.03f);
            spot.Top = new Vector3(b.center.x, b.max.y - 0.06f, b.center.z);
            var pts = new List<Vector3>();
            foreach (var mf in table.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
            }
            if (pts.Count == 0) return;
            float edge = Mathf.Min(b.extents.x, b.extents.z) * 0.85f;   // the outer band of the top: no cups there
            float surface = pts.Where(q => Mathf.Max(Mathf.Abs(q.x - b.center.x), Mathf.Abs(q.z - b.center.z)) > edge)
                               .Select(q => q.y).DefaultIfEmpty(b.max.y - 0.06f).Max();
            spot.Top = new Vector3(b.center.x, surface, b.center.z);
            // what stands on it, in 6 cm cells joined into things
            var cells = new Dictionary<Vector2Int, List<Vector3>>();
            foreach (var q in pts.Where(q => q.y > surface + 0.01f))
            {
                var key = new Vector2Int(Mathf.FloorToInt(q.x / 0.06f), Mathf.FloorToInt(q.z / 0.06f));
                if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<Vector3>();
                l.Add(q);
            }
            var left = new HashSet<Vector2Int>(cells.Keys);
            while (left.Count > 0)
            {
                var start = left.First();
                var group = new List<Vector3>();
                var todo = new Stack<Vector2Int>();
                todo.Push(start);
                left.Remove(start);
                while (todo.Count > 0)
                {
                    var k = todo.Pop();
                    group.AddRange(cells[k]);
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var n = new Vector2Int(k.x + dx, k.y + dz);
                            if (left.Remove(n)) todo.Push(n);
                        }
                }
                var c = new Vector2(group.Average(q => q.x), group.Average(q => q.z));
                float rad = group.Max(q => (new Vector2(q.x, q.z) - c).magnitude);
                spot.Things.Add((c, rad));
            }
        }

        /// <summary>Which stool the i-th guest of a party takes: the table's stools in an order of the party's own, so that
        /// guests sit wherever they like (the user's ask, 2026-11-28), not always on the first stools; the same every frame.</summary>
        static int SeatOf(Party p, int i, int n)
        {
            var rnd = new System.Random(p.Id * 7919 + 17);
            var order = Enumerable.Range(0, n).OrderBy(_ => rnd.Next()).ToList();
            return order[i % n];
        }

        /// <summary>The bill flashed over the table that paid.</summary>
        public void Flash(int table, string msg)
        {
            if (table < 0 || table >= tables.Count) return;
            tables[table].Bubble.Flash = msg;
            tables[table].Bubble.FlashUntil = Time.time + 2.5f;
        }

        /// <summary>What a guest at the table says, in a speech bubble over it for a few seconds.</summary>
        public void Say(int table, string line, float seconds = 4f)
        {
            if (table < 0 || table >= tables.Count || string.IsNullOrEmpty(line)) return;
            var b = tables[table].Speech;
            b.Flash = line;
            b.FlashUntil = Time.time + seconds;
        }

        public void Sync(Service service, long now)
        {
            var atTable = new Party[tables.Count];
            var atDoor = new List<Party>();
            foreach (var p in service.Parties)
            {
                if (p.State is PartyState.Waiting or PartyState.Dining && p.Table >= 0 && p.Table < tables.Count) atTable[p.Table] = p;
                else if (p.State == PartyState.AtDoor) atDoor.Add(p);
            }
            // where each guest belongs: a stool of the party's table, or a spot by the door (a step aside once those are
            // taken); a party's guests set out a little apart
            var live = new List<(Guest g, int table, int seat, Vector3 doorSpot, float hold)>();
            for (int t = 0; t < tables.Count; t++)
            {
                var p = atTable[t];
                if (p == null) continue;
                int n = tables[t].Seats.Count;
                for (int i = 0; i < p.Guests.Count; i++) live.Add((p.Guests[i], t, n > 0 ? SeatOf(p, i, n) : 0, Vector3.zero, i * 1.3f));
            }
            int q = 0;
            foreach (var p in atDoor)
                foreach (var g in p.Guests)
                {
                    var at = doorSpots[q % doorSpots.Count] + cam.transform.right * (0.5f * (q / doorSpots.Count));
                    live.Add((g, -1, -1, at, (q % 4) * 1.1f));
                    q++;
                }
            if (grid != null && tables.All(t => t.Seats.Count > 0)) SyncFigures(live, atTable.ToList());
            else
                foreach (var p in atTable.Where(p => p != null))          // (no floor to walk: the food is there at once)
                    foreach (var pl in p.Plates.Where(x => x.Served)) delivered.Add(pl);

            for (int t = 0; t < tables.Count; t++)
            {
                SyncDishes(tables[t], atTable[t]);
                SyncTableBubble(tables[t].Bubble, atTable[t], now);
                var sp = tables[t].Speech;
                if (sp != null)
                {
                    bool on = Time.time < sp.FlashUntil;
                    if (sp.Rt.gameObject.activeSelf != on) sp.Rt.gameObject.SetActive(on);
                    if (on && sp.Text.text != sp.Flash) sp.Text.text = sp.Flash;
                }
            }
            int waiting = atDoor.Sum(p => p.Guests.Count);
            ShowBubble(doorBubble, waiting > 0 ? Loc.F("门口 {0} 位在等", waiting) : null, UIKit.Paper, UIKit.Ink, -1);
        }

        /// <summary>The dishes served to the party at a table, in front of whoever ordered each, laid out afresh
        /// whenever one comes or goes.</summary>
        void SyncDishes(TableSpot spot, Party party)
        {
            var livePlates = new HashSet<Plate>();
            bool changed = false;
            if (party != null)
                for (int i = 0; i < party.Guests.Count; i++)
                    foreach (var pl in party.Guests[i].Plates)
                    {
                        if (!pl.Served || !delivered.Contains(pl)) continue;   // on the table once the 小二 has put it there
                        livePlates.Add(pl);
                        if (spot.Served.ContainsKey(pl)) continue;
                        spot.Served[pl] = PlaceDish(pl, spot);
                        spot.ServedSeat[pl] = spot.Seats.Count > 0 ? spot.Seats[i % spot.Seats.Count] : spot.Top;
                        changed = true;
                    }
            foreach (var pl in spot.Served.Keys.Where(pl => !livePlates.Contains(pl)).ToList())
            {
                if (spot.Served[pl]) Destroy(spot.Served[pl]);
                spot.Served.Remove(pl);
                spot.ServedSeat.Remove(pl);
                changed = true;
            }
            if (changed) LayOutTable(spot);
        }

        void SyncTableBubble(Bubble b, Party party, long now)
        {
            if (Time.time < b.FlashUntil) { ShowBubble(b, b.Flash, UIKit.Good, Color.white, -1); return; }
            if (party == null) { ShowBubble(b, null, UIKit.Paper, UIKit.Ink, -1); return; }
            if (party.State == PartyState.Dining) { ShowBubble(b, Loc.T("用餐中"), UIKit.Paper, UIKit.Ink, -1); return; }
            long left = party.OrderedMs + party.PatienceMs - now;
            int todo = party.Plates.Count(pl => !pl.Served);
            if (!party.Late)
                ShowBubble(b, Loc.F("等菜 {0} 份·{1}秒", todo, CookRules.Seconds(left)), UIKit.Paper, UIKit.Ink, Mathf.Clamp01(left / (float)party.PatienceMs));
            else
                ShowBubble(b, Loc.F("催单！{0}秒", CookRules.Seconds(party.LeaveAtMs - now)), UIKit.Hex("#c0462c"), Color.white,
                           Mathf.Clamp01((party.LeaveAtMs - now) / (float)ServiceRules.LeaveAfterLateMs));
        }

        static void ShowBubble(Bubble b, string text, Color bg, Color fg, float bar)
        {
            if (b == null) return;
            b.Rt.gameObject.SetActive(text != null);
            if (text == null) return;
            b.Text.text = text;
            b.Text.color = fg;
            b.Bg.color = bg;
            b.Bar.transform.parent.gameObject.SetActive(bar >= 0);
            b.Bar.fillAmount = Mathf.Max(0, bar);
            b.Bar.color = bar > 0.35f ? UIKit.Good : UIKit.Fire;
        }

        void LateUpdate()
        {
            if (!cam) return;
            // the bubbles face the camera and keep about the same size on screen, a little smaller when zoomed out
            // over a shop with many tables, so that neighbours' bubbles don't run into each other
            float k = 0.0042f * Mathf.Clamp(cam.orthographicSize / 4f, 0.6f, tables.Count > 2 ? 1.25f : 1.6f);
            foreach (var b in tables.Select(t => t.Bubble).Concat(tables.Select(t => t.Speech)).Append(doorBubble))
            {
                if (b?.Rt == null || !b.Rt.gameObject.activeSelf) continue;
                b.Rt.rotation = cam.transform.rotation;
                b.Rt.localScale = Vector3.one * k;
            }
        }

        static Sprite blob;

        /// <summary>A round shadow with a soft rim, 1 m across (each figure's is scaled to it), white for tinting.</summary>
        public static Sprite BlobShadow
        {
            get
            {
                if (blob) return blob;
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float r = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude / (n / 2f);
                        float e = Mathf.Clamp01((r - 0.8f) / 0.2f);   // the rim: the last fifth of the radius
                        px[y * n + x] = new Color(1f, 1f, 1f, 1f - e * e * (3f - 2f * e));
                    }
                tex.SetPixels(px);
                tex.Apply();
                return blob = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            }
        }

        /// <summary>A served dish, turned so that the hall camera sees it from in front, as its art is drawn (the dishes
        /// are modelled for that view: seen from the side or the back they would look pulled out of shape).</summary>
        GameObject PlaceDish(Plate pl, TableSpot spot)
        {
            var prefab = Resources.Load<GameObject>("FoodModels/SM_" + pl.Dish.Id);
            if (prefab == null) return null;
            var f = cam.transform.forward;
            var facing = Quaternion.Euler(0, Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 0);
            var go = Instantiate(prefab, spot.Top, facing * prefab.transform.rotation, transform);
            go.name = "Served_" + pl.Dish.Id;
            return go;
        }

        /// <summary>
        /// The served dishes laid out on the table top: each in front of the guest who ordered it, next to the others
        /// along the table's edge, then pushed apart until none overlaps another or the cups and all are on the table;
        /// if they still crowd, all of them a little smaller. Each rests on the table's top, nothing through it.
        /// </summary>
        void LayOutTable(TableSpot spot)
        {
            var tableRect = spot.Rect;
            var tableThings = spot.Things;
            var items = spot.Served.Where(kv => kv.Value).Select(kv => (go: kv.Value, seat: spot.ServedSeat[kv.Key])).ToList();
            if (items.Count == 0) return;
            foreach (var (go, _) in items)   // at their full size first
            {
                var prefab = Resources.Load<GameObject>("FoodModels/SM_" + go.name.Substring("Served_".Length));
                if (prefab) go.transform.localScale = prefab.transform.localScale;
            }
            var reach = items.Select(x => FoodFit.Footprint(x.go).reach).ToArray();
            var c = tableRect.center;
            for (float k = 1f; ; k *= 0.9f)
            {
                var pos = new Vector2[items.Count];
                var r = reach.Select(x => x * k).ToArray();
                // where each would go: in front of its guest, side by side with the guest's other dishes
                foreach (var grp in Enumerable.Range(0, items.Count).GroupBy(i => items[i].seat))
                {
                    var d = new Vector2(grp.Key.x - c.x, grp.Key.z - c.y).normalized;
                    var side = new Vector2(-d.y, d.x);
                    var idx = grp.ToList();
                    float width = idx.Sum(i => 2 * r[i] + 0.02f), at = -width / 2;
                    float edge = Mathf.Abs(d.x) * tableRect.width / 2 + Mathf.Abs(d.y) * tableRect.height / 2;
                    foreach (var i in idx)
                    {
                        at += r[i] + 0.01f;
                        pos[i] = c + d * Mathf.Max(edge - r[i] - 0.03f, 0f) + side * at;
                        at += r[i] + 0.01f;
                    }
                }
                // pushed apart from each other and the cups, and kept on the table
                for (int it = 0; it < 60; it++)
                {
                    for (int i = 0; i < pos.Length; i++)
                    {
                        for (int j = i + 1; j < pos.Length; j++)
                        {
                            var v = pos[i] - pos[j];
                            float need = r[i] + r[j] + 0.015f, dist = v.magnitude;
                            if (dist >= need) continue;
                            var n = dist > 1e-4f ? v / dist : new Vector2(Mathf.Cos(i + j), Mathf.Sin(i + j));
                            pos[i] += n * (need - dist) / 2;
                            pos[j] -= n * (need - dist) / 2;
                        }
                        foreach (var (oc, or) in tableThings)
                        {
                            var v = pos[i] - oc;
                            float need = r[i] + or + 0.01f, dist = v.magnitude;
                            if (dist < need) pos[i] += (dist > 1e-4f ? v / dist : Vector2.right) * (need - dist);
                        }
                        pos[i] = new Vector2(Mathf.Clamp(pos[i].x, tableRect.xMin + r[i], tableRect.xMax - r[i]),
                                             Mathf.Clamp(pos[i].y, tableRect.yMin + r[i], tableRect.yMax - r[i]));
                    }
                }
                bool crowded = false;
                for (int i = 0; i < pos.Length && !crowded; i++)
                {
                    for (int j = i + 1; j < pos.Length; j++)
                        if ((pos[i] - pos[j]).magnitude < r[i] + r[j] + 0.005f) crowded = true;
                    foreach (var (oc, or) in tableThings)
                        if ((pos[i] - oc).magnitude < r[i] + or) crowded = true;
                }
                if (crowded && k > 0.5f) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    var go = items[i].go;
                    var f = FoodFit.Footprint(go);
                    if (k < 1f) FoodFit.ScaleAbout(go, f.middle, k);
                    f = FoodFit.Footprint(go);
                    go.transform.position += new Vector3(pos[i].x - f.middle.x, spot.Top.y + 0.002f - f.bottom, pos[i].y - f.middle.z);
                }
                return;
            }
        }

        // ---------------------------------------------------------------- the paper figures (2026-11-26)
        // Guests walk up from beyond the stones to the door (and wait there for a table), in up the steps and between the
        // tables to their stool, sit down sideways facing the viewer, eat once their food is on the table (a nod now and
        // then), get up and walk out. The 小二 brings each table its dishes from the corridor (the kitchen's side) and
        // goes back. They find their way round the furniture on a grid of the floor, keep out of each other's way (whoever
        // has someone just ahead waits; a path near others' paths costs more), and sort by where they stand.

        /// <summary>The floor's walkable cells: the hall, the corridor to the kitchen and the gap between them, less the
        /// furniture (a figure's width round each piece).</summary>
        class NavGrid
        {
            public const float Cell = 0.15f;
            public Vector2 Origin;
            public int W, H;
            public bool[] Free;
            public float Y;

            public NavGrid(Rect area, float y)
            {
                Origin = area.min;
                W = Mathf.CeilToInt(area.width / Cell) + 1;
                H = Mathf.CeilToInt(area.height / Cell) + 1;
                Free = new bool[W * H];
                Y = y;
            }

            public Vector2Int CellOf(Vector3 p) => new(Mathf.Clamp(Mathf.RoundToInt((p.x - Origin.x) / Cell), 0, W - 1),
                                                        Mathf.Clamp(Mathf.RoundToInt((p.z - Origin.y) / Cell), 0, H - 1));
            public Vector3 At(Vector2Int c) => new(Origin.x + c.x * Cell, Y, Origin.y + c.y * Cell);
            public bool IsFree(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < W && c.y < H && Free[c.y * W + c.x];

            public void Mark(Rect r, bool free)
            {
                var a = CellOf(new Vector3(r.xMin, 0, r.yMin));
                var b = CellOf(new Vector3(r.xMax, 0, r.yMax));
                for (int y = a.y; y <= b.y; y++)
                    for (int x = a.x; x <= b.x; x++)
                    {
                        var p = At(new Vector2Int(x, y));
                        if (r.Contains(new Vector2(p.x, p.z))) Free[y * W + x] = free;
                    }
            }

            public Vector2Int NearestFree(Vector2Int c)
            {
                if (IsFree(c)) return c;
                for (int r = 1; r < Mathf.Max(W, H); r++)
                {
                    Vector2Int best = c;
                    float bd = float.MaxValue;
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                            var n = new Vector2Int(c.x + dx, c.y + dy);
                            if (!IsFree(n)) continue;
                            float d = dx * dx + dy * dy;
                            if (d < bd) { bd = d; best = n; }
                        }
                    if (bd < float.MaxValue) return best;
                }
                return c;
            }

            bool LineFree(Vector3 a, Vector3 b)
            {
                float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                int n = Mathf.CeilToInt(len / (Cell * 0.4f));
                for (int i = 0; i <= n; i++)
                    if (!IsFree(CellOf(Vector3.Lerp(a, b, n == 0 ? 0 : (float)i / n)))) return false;
                return true;
            }

            /// <summary>A* over the cells, each step dearer by the traffic on it (others' paths), then pulled straight
            /// wherever the line between two points stays on free floor.</summary>
            public List<Vector3> Route(Vector3 from, Vector3 to, float[] traffic, Vector3? avoid = null)
            {
                var s = NearestFree(CellOf(from));
                var g = NearestFree(CellOf(to));
                int N = W * H, start = s.y * W + s.x, goal = g.y * W + g.x;
                var cost = new float[N];
                var came = new int[N];
                for (int i = 0; i < N; i++) { cost[i] = float.MaxValue; came[i] = -1; }
                var open = new SortedSet<(float f, int i)>();
                cost[start] = 0;
                open.Add((0, start));
                while (open.Count > 0)
                {
                    var (_, cur) = open.Min;
                    open.Remove(open.Min);
                    if (cur == goal) break;
                    int cx = cur % W, cy = cur / W;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = cx + dx, ny = cy + dy;
                            if (nx < 0 || ny < 0 || nx >= W || ny >= H || !Free[ny * W + nx]) continue;
                            if (dx != 0 && dy != 0 && (!Free[cy * W + nx] || !Free[ny * W + cx])) continue;   // no corner cutting
                            int ni = ny * W + nx;
                            if (avoid is { } av && ni != goal && Vector2.Distance(new Vector2(Origin.x + nx * Cell, Origin.y + ny * Cell), new Vector2(av.x, av.z)) < 0.45f)
                                continue;                                    // round whoever stands in the way
                            float step = (dx != 0 && dy != 0 ? 1.4142f : 1f) * (1f + (traffic != null ? traffic[ni] : 0f));
                            float c2 = cost[cur] + step;
                            if (c2 >= cost[ni]) continue;
                            if (cost[ni] < float.MaxValue) open.Remove((cost[ni] + Vector2.Distance(new Vector2(nx, ny), g), ni));
                            cost[ni] = c2;
                            came[ni] = cur;
                            open.Add((c2 + Vector2.Distance(new Vector2(nx, ny), g), ni));
                        }
                }
                var cells = new List<int>();
                if (came[goal] >= 0 || goal == start)
                    for (int c = goal; c >= 0; c = c == start ? -1 : came[c]) cells.Add(c);
                cells.Reverse();
                var pts = cells.Select(c => At(new Vector2Int(c % W, c / W))).ToList();
                if (pts.Count == 0) pts.Add(At(g));
                // string-pulled
                var outp = new List<Vector3> { pts[0] };
                int k = 0;
                while (k < pts.Count - 1)
                {
                    int far = pts.Count - 1;
                    while (far > k + 1 && !LineFree(pts[k], pts[far])) far--;
                    outp.Add(pts[far]);
                    k = far;
                }
                return outp;
            }

            /// <summary>The cells along others' paths (and next to them) dearer, so a new path keeps apart where it can.</summary>
            public float[] Traffic(IEnumerable<List<Vector3>> paths)
            {
                var t = new float[W * H];
                foreach (var path in paths)
                    for (int i = 1; i < path.Count; i++)
                    {
                        var a = path[i - 1];
                        var b = path[i];
                        int n = Mathf.CeilToInt(Vector3.Distance(a, b) / (Cell * 0.5f));
                        for (int j = 0; j <= n; j++)
                        {
                            var c = CellOf(Vector3.Lerp(a, b, n == 0 ? 0 : (float)j / n));
                            for (int dy = -1; dy <= 1; dy++)
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    int x = c.x + dx, y = c.y + dy;
                                    if (x >= 0 && y >= 0 && x < W && y < H) t[y * W + x] = Mathf.Max(t[y * W + x], dx == 0 && dy == 0 ? 2.5f : 1.2f);
                                }
                        }
                    }
                return t;
            }
        }

        enum Act { Walk, Wait, SitDown, Seated, StandUp, Serve, Gone }

        class Figure
        {
            public PaperPuppet P;
            public Guest G;                       // null: the 小二
            public int Id;
            public Act Act = Act.Walk;
            public Vector3 At, Dir = Vector3.right;
            public List<Vector3> Route = new();   // where it is going, from where it is
            public int Leg = 1;                   // the next point of the route
            public float Since, Hold, Blocked, Grace, Phase;
            public int Table = -1, Seat = -1;     // the stool it is going to or sits on
            public bool Leaving, AtDoor;
            public Vector3 DoorSpot;
            public Act After = Act.Wait;          // what it does where the route ends
            public CapsuleCollider Body;          // its collision body (not drawn)
            public bool Measured;                 // the body sized to its pictures
            public float Foot = float.NaN;        // the ground it stands on, followed at a step's pace
            public float Stuck, Ghost;            // blocked by the shop this long; until when it walks through regardless
        }

        /// <summary>The looks of each kind of guest (人物.psd: each drawn, most of them recoloured), taken in turn so that the
        /// people of one party look different: 普通工人 the 工人; 妇女与儿童 the 富贵女性, the 老妇 and the girl, and the 孩子;
        /// 国子监学生 the 书生; 名流 苏轼 and 苏辙.</summary>
        static readonly Dictionary<string, string[]> Looks = new()
        {
            ["worker"] = new[] { "gongren", "gongren_green" },
            ["family"] = new[] { "furen", "laofu", "guniang", "furen_cyan", "laofu_teal", "furen_green", "laofu_pink", "furen_purple" },
            ["child"] = new[] { "haizi", "haizi_cyan", "haizi_green", "haizi_purple" },
            ["student"] = new[] { "shusheng", "shusheng_brown", "shusheng_green", "shusheng_purple" },
            ["celebrity"] = new[] { "sushi", "suzhe" },
        };
        readonly Dictionary<string, int> lookTurn = new();

        string NextLook(string type)
        {
            if (type == null || !Looks.ContainsKey(type)) type = "worker";
            lookTurn.TryGetValue(type, out int k);
            lookTurn[type] = k + 1;
            var pool = Looks[type];
            return pool[k % pool.Length];
        }
        // a brisk town walk (the user, 2026-11-30: "角色走路速度太慢了"; it was 0.75 and 0.9), the 小二 brisker still
        const float GuestSpeed = 1.25f, WaiterSpeed = 1.5f, SitSeconds = 0.6f, ServeSeconds = 0.7f;

        readonly Dictionary<Guest, Figure> figures = new();
        readonly List<Figure> going = new();     // guests on their way out
        NavGrid grid;
        Vector3 door, entry, outside, walkIn, across, home, hallMid;
        Rect hallInner;
        float floorY;
        int nextId;
        // whoever comes in or gets up to go does so a little after the one before, so that they walk in a file, not a crowd
        float lastSpawn = -99f, lastLeave = -99f;
        const float SpawnGap = 1.0f, LeaveGap = 1.1f;
        Figure waiter;
        readonly List<(int table, Plate plate)> toServe = new();
        readonly List<(int table, Plate plate)> carrying = new();
        readonly HashSet<Plate> delivered = new();
        readonly HashSet<Plate> seen = new();
        int serveTable = -1;

        /// <summary>A 小二 is at work (from the day after 第二关): he carries the dishes out. Without one the chef brings them
        /// himself, out of sight, and they are on the table as soon as they are served.</summary>
        public bool Staffed = true;

        /// <summary>The 小二 still has dishes to take out (the demo waits for him before the meals end).</summary>
        public bool Delivering => toServe.Count > 0 || carrying.Count > 0;

        /// <summary>Guests still walking out.</summary>
        public bool Leaving => going.Count > 0;

        /// <summary>Where guests wait at the door (the foot of the steps), for the screenshot runs.</summary>
        public Vector3 DoorSpot => doorSpots.Count > 0 ? doorSpots[0] : Vector3.zero;

        /// <summary>The shop's curtains, now cloth (for the screenshot runs).</summary>
        public IReadOnlyList<CurtainSheet> Curtains => curtains;

        /// <summary>Where the 小二 waits, by the door from the kitchen.</summary>
        public Vector3 Home => home;

        /// <summary>Where the 小二 is now.</summary>
        public Vector3 WaiterAt => waiter != null ? waiter.At : home;

        Quaternion View => cam.transform.rotation;
        Vector3 Right { get { var r = cam.transform.right; r.y = 0; return r.normalized; } }
        Vector3 ToCam { get { var f = cam.transform.forward; return new Vector3(-f.x, 0, -f.z).normalized; } }

        /// <summary>The floor of a shop: its grid, the door and the way in, where the 小二 waits.</summary>
        void SetupFloor(Transform level, System.Func<string, Transform> named)
        {
            Bounds Box(Transform t)
            {
                var rs = t.GetComponentsInChildren<Renderer>(true);
                var b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.zero);
                foreach (var r in rs) b.Encapsulate(r.bounds);
                return b;
            }
            Rect Flat(Bounds b, float grow) => Rect.MinMaxRect(b.min.x - grow, b.min.z - grow, b.max.x + grow, b.max.z + grow);
            var hallT = named("D_Floor");
            if (!hallT || tables.Count == 0) { grid = null; return; }
            var hall = Box(hallT);
            floorY = hall.max.y;
            var corrT = named("C_Floor");
            var hallRect = Flat(hall, -0.36f);                            // a card's half-width, turned 45° to the walls, and some
            var area = Flat(hall, 0f);
            Rect corr = default, bridge = default;
            if (corrT)
            {
                var c = Box(corrT);
                corr = Rect.MinMaxRect(c.min.x + 0.1f, c.min.z + 0.3f, c.max.x - 0.1f, c.max.z - 0.3f);
                // the gap between the corridor and the hall, whichever side of the hall it opens on
                bridge = c.center.x < hall.min.x
                    ? Rect.MinMaxRect(c.max.x - 0.5f, corr.yMin, hall.min.x + 0.6f, corr.yMax)
                    : Rect.MinMaxRect(hall.max.x - 0.6f, corr.yMin, c.min.x + 0.5f, corr.yMax);
                area = Rect.MinMaxRect(Mathf.Min(area.xMin, c.min.x), Mathf.Min(area.yMin, c.min.z), Mathf.Max(area.xMax, c.max.x), Mathf.Max(area.yMax, c.max.z));
            }
            grid = new NavGrid(area, floorY);
            grid.Mark(hallRect, true);
            if (corrT) { grid.Mark(corr, true); grid.Mark(bridge, true); }
            foreach (var t in tables)
            {
                grid.Mark(Flat(Box(t.Table), 0.3f), false);
                foreach (var s in t.Stools) grid.Mark(Flat(Box(s), 0.2f), false);
            }
            foreach (var t in level.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("D_") && !t.name.StartsWith("D_Table") && !t.name.StartsWith("D_Stool") &&
                    t.name is not ("D_Floor" or "D_Walls" or "D_Plinth" or "D_Railings" or "D_Path") && t.GetComponent<Renderer>())
                {
                    var b = Box(t);
                    if (b.max.y > floorY + 0.2f && hall.Contains(new Vector3(b.center.x, hall.center.y, b.center.z))) grid.Mark(Flat(b, 0.32f), false);
                }
            hallMid = hall.center;
            var t1 = tables[0].Top;
            walkIn = new Vector3(t1.x - doorSpots[0].x, 0, t1.z - doorSpots[0].z).normalized;
            door = doorSpots[0] + walkIn * 0.7f;                         // the foot of the steps, past whoever waits at the door
            across = Vector3.Cross(Vector3.up, walkIn).normalized;        // side by side on the way in
            hallInner = Rect.MinMaxRect(hall.min.x + 0.35f, hall.min.z + 0.35f, hall.max.x - 0.35f, hall.max.z - 0.35f);
            var e = t1 - walkIn * 1.35f;
            entry = new Vector3(Mathf.Clamp(e.x, hall.min.x + 0.4f, hall.max.x - 0.4f), floorY, Mathf.Clamp(e.z, hall.min.z + 0.4f, hall.max.z - 0.4f));
            outside = doorSpots[0] - walkIn * 1.6f;
            // the 小二 waits in the hall just inside the door from the kitchen: in the corridor the hall's wall, the door's
            // beam and its curtain stand between him and the camera, and hide all but his legs
            home = corrT ? new Vector3(bridge.center.x < hall.center.x ? hall.min.x + 0.7f : hall.max.x - 0.7f, floorY, corr.center.y)
                         : new Vector3(hall.min.x + 0.7f, floorY, hall.center.z);
            home = grid.At(grid.NearestFree(grid.CellOf(home)));
            waiter = new Figure { P = PaperPuppet.Make("xiaoer", "Xiaoer", transform, BlobShadow), Id = nextId++, At = home, Act = Act.Wait };
            waiter.Body = MakeBody("Xiaoer");
        }

        Vector3 Approach(int table, int seat)
        {
            var s = tables[table].Seats[seat];
            var d = new Vector3(s.x - tables[table].Top.x, 0, s.z - tables[table].Top.z).normalized;
            return new Vector3(s.x, floorY, s.z) + d * 0.34f;
        }

        /// <summary>Its lane: left, middle or right of the way in, metres to the side.</summary>
        static float Lane(Figure f) => ((f.Id % 3) - 1) * 0.3f;

        Vector3 InHall(Vector3 p) => grid.At(grid.NearestFree(grid.CellOf(new Vector3(Mathf.Clamp(p.x, hallInner.xMin, hallInner.xMax), floorY,
                                                                                          Mathf.Clamp(p.z, hallInner.yMin, hallInner.yMax)))));

        float[] TrafficBut(Figure me) =>
            grid.Traffic(figures.Values.Concat(going).Append(waiter).Where(f => f != null && f != me && f.Act == Act.Walk).Select(f => f.Route));

        /// <summary>A route through the hall from where it is to there (and in from the door, if it is outside).</summary>
        List<Vector3> RouteTo(Figure f, Vector3 to, bool lastStraight, Vector3? avoid = null)
        {
            var r = new List<Vector3> { f.At };
            var from = f.At;
            bool outsideHall = from.y < floorY - 0.15f;
            if (outsideHall)
            {
                var lane = across * Lane(f);
                r.Add(door + lane * 0.4f);                                 // up the steps nearly in file: the opening is narrow
                from = InHall(entry + lane);
                r.Add(from);
            }
            var inner = grid.Route(from, to, TrafficBut(f), avoid);
            r.AddRange(inner.Skip(1));
            if (lastStraight) r.Add(to);
            return r;
        }

        /// <summary>A route out: through the hall to the way in, down the steps, past the door and away.</summary>
        List<Vector3> RouteOut(Figure f)
        {
            var r = new List<Vector3> { f.At };
            var lane = across * Lane(f);
            if (f.At.y > floorY - 0.15f)
            {
                r.AddRange(grid.Route(f.At, InHall(entry + lane), TrafficBut(f)).Skip(1));
                r.Add(door + lane * 0.4f);
            }
            r.Add(outside + lane);
            return r;
        }

        void Go(Figure f, List<Vector3> route, Act after)
        {
            f.Route = route;
            f.Leg = 1;
            f.Act = Act.Walk;
            f.After = after;
            f.Blocked = 0;
        }

        /// <summary>Guests' figures to where their party is (a door spot, a stool), those gone walking out; the 小二 taking out
        /// what has been served; everyone moved and posed.</summary>
        void SyncFigures(List<(Guest g, int table, int seat, Vector3 doorSpot, float hold)> live, List<Party> atTable)
        {
            if (grid == null) return;
            float now = Time.time, dt = Time.deltaTime;
            var keep = new HashSet<Guest>();
            foreach (var (g, table, seat, doorSpot, hold) in live)
            {
                keep.Add(g);
                if (!figures.TryGetValue(g, out var f))
                {
                    var start = outside + across * (((nextId % 3) - 1) * 0.3f);
                    float setOff = Mathf.Max(now + hold, lastSpawn + SpawnGap);
                    lastSpawn = setOff;
                    f = new Figure { P = PaperPuppet.Make(NextLook(g.Type), "Guest", transform, BlobShadow), G = g, Id = nextId++, At = start,
                                     Phase = Random.value * 3f, Hold = setOff };
                    if (f.P == null) continue;
                    f.Body = MakeBody("Guest");
                    figures[g] = f;
                    f.Table = -2;                                            // (so the first target below counts as new)
                }
                if (table >= 0 && (f.Table != table || f.Seat != seat))
                {
                    f.Table = table;
                    f.Seat = seat;
                    f.AtDoor = false;
                    if (f.Act is Act.Seated or Act.SitDown) continue;       // (already sitting: stays)
                    Go(f, RouteTo(f, Approach(table, seat), true), Act.SitDown);
                }
                else if (table < 0 && (!f.AtDoor || f.DoorSpot != doorSpot))
                {
                    f.AtDoor = true;
                    f.DoorSpot = doorSpot;
                    f.Table = -1;
                    Go(f, new List<Vector3> { f.At, doorSpot }, Act.Wait);
                }
            }
            foreach (var g in figures.Keys.Where(g => !keep.Contains(g)).ToList())
            {
                var f = figures[g];
                figures.Remove(g);
                f.Leaving = true;
                float up = Mathf.Max(now, lastLeave + LeaveGap);           // one after another
                lastLeave = up;
                if (f.Act is Act.Seated or Act.SitDown) { f.Act = Act.StandUp; f.Since = up; }
                else Go(f, RouteOut(f), Act.Gone);
                going.Add(f);
            }

            // the 小二: what has just been served goes on his list; he takes a table's dishes out together
            foreach (var p in atTable.Where(p => p != null))
                foreach (var pl in p.Plates.Where(x => x.Served && !seen.Contains(x)))
                {
                    seen.Add(pl);
                    toServe.Add((p.Table, pl));
                }
            var livePlates = new HashSet<Plate>(atTable.Where(p => p != null).SelectMany(p => p.Plates));
            toServe.RemoveAll(x => !livePlates.Contains(x.plate));
            carrying.RemoveAll(x => !livePlates.Contains(x.plate));
            if (!Staffed)
            {
                foreach (var (_, pl) in toServe.Concat(carrying)) delivered.Add(pl);
                toServe.Clear();
                carrying.Clear();
                if (waiter != null)
                {
                    waiter.P.Hold(null);
                    waiter.At = home;
                    waiter.Act = Act.Wait;
                    waiter.P.Show(false);
                }
            }
            else if (waiter != null)
            {
                if (waiter.Act == Act.Wait && carrying.Count == 0 && toServe.Count > 0)
                {
                    serveTable = toServe[0].table;
                    carrying.AddRange(toServe.Where(x => x.table == serveTable));
                    toServe.RemoveAll(x => x.table == serveTable);
                    waiter.P.Hold(Resources.Load<Sprite>("Food3D/" + carrying[0].plate.Dish.Id));
                    Go(waiter, RouteTo(waiter, ServeSpot(serveTable, waiter.At), false), Act.Serve);
                }
                else if (waiter.Act == Act.Walk && waiter.After == Act.Serve && carrying.Count == 0)
                {
                    waiter.P.Hold(null);
                    Go(waiter, RouteTo(waiter, home, false), Act.Wait);     // nothing left to take: back
                }
            }

            foreach (var f in figures.Values.Concat(going).Append(Staffed ? waiter : null).Where(f => f != null).ToList()) Step(f, now, dt);
            foreach (var f in going.Where(f => f.Act == Act.Gone).ToList())
            {
                f.P.Destroy();
                DropBody(f);
                going.Remove(f);
            }
            PlaceBodies();
        }

        /// <summary>Where the 小二 stands to put a table's dishes down: by the corner of the table nearest him.</summary>
        Vector3 ServeSpot(int table, Vector3 from)
        {
            var c = tables[table].Top;
            var best = Vector3.zero;
            float bd = float.MaxValue;
            foreach (var (dx, dz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            {
                var p = grid.At(grid.NearestFree(grid.CellOf(new Vector3(c.x + dx * 0.8f, floorY, c.z + dz * 0.8f))));
                float d = Vector3.Distance(p, from);
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        bool TableOnLeft(Vector3 at, Vector3 mid) => Vector3.Dot(mid - at, Right) < 0;

        /// <summary>One figure a frame on: walking (waiting while someone is just ahead), sitting down or getting up, serving,
        /// standing; then posed.</summary>
        void Step(Figure f, float now, float dt)
        {
            var view = View;
            float t = now + f.Phase;
            bool near = f.Table >= 0 && f.Seat >= 0 && Vector3.Dot(tables[f.Table].Seats[f.Seat] - tables[f.Table].Top, ToCam) > 0;
            switch (f.Act)
            {
                case Act.Walk:
                {
                    if (now < f.Hold) { f.P.Show(false); return; }
                    f.P.Show(true);
                    float speed = f.G == null ? WaiterSpeed : GuestSpeed;
                    var target = f.Route[Mathf.Min(f.Leg, f.Route.Count - 1)];
                    var flat = new Vector3(target.x - f.At.x, 0, target.z - f.At.z);
                    float dist = flat.magnitude;
                    var dir = dist > 1e-4f ? flat / dist : f.Dir;
                    // someone walking (or serving) just ahead: wait; a while blocked: round them, and go on for a moment
                    if (f.Grace > 0) f.Grace -= dt;
                    var blocker = f.Grace > 0 ? null : AheadOf(f, dir, now);
                    bool blocked = blocker != null;
                    if (blocked)
                    {
                        f.Blocked += dt;
                        if (f.Blocked > 1.6f && f.At.y > floorY - 0.15f)
                        {
                            Go(f, RouteTo(f, f.Route[^1], f.After == Act.SitDown, blocker.At), f.After);
                            f.Grace = 1.2f;
                            blocked = false;
                        }
                    }
                    else f.Blocked = 0;
                    if (!blocked)
                    {
                        float move = speed * dt;
                        while (move > 0 && f.Leg < f.Route.Count)
                        {
                            var a = f.Route[f.Leg - 1];
                            var b = f.Route[f.Leg];
                            var rem = new Vector3(b.x - f.At.x, 0, b.z - f.At.z);
                            float r = rem.magnitude;
                            var next = r <= move ? new Vector3(b.x, f.At.y, b.z) : f.At + rem / r * move;
                            if (!PathClear(f, f.At, next, out var slide))
                            {
                                // something of the shop in the way: along it; a second without getting on, the route regardless
                                f.Stuck += dt;
                                if (f.Stuck > 1f) f.Ghost = Time.time + 2f;
                                if (PathClear(f, f.At, slide, out _)) f.At = new Vector3(slide.x, f.At.y, slide.z);
                                move = 0;
                                break;
                            }
                            f.Stuck = 0;
                            if (r <= move) { f.At = next; move -= r; f.Leg++; }
                            else { f.At = next; move = 0; }
                            // up or down the steps: on the treads (climbing early, coming down late)
                            float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                            float s = len > 1e-4f ? 1f - Vector2.Distance(new Vector2(f.At.x, f.At.z), new Vector2(b.x, b.z)) / len : 1f;
                            f.At.y = Mathf.Abs(a.y - b.y) < 0.05f ? b.y :
                                Mathf.Lerp(a.y, b.y, b.y > a.y ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.1f, 0.4f, s)) : Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.6f, 0.9f, s)));
                        }
                    }
                    f.At.y = Ground(f, f.At, dt);   // on the treads of the steps, not through them
                    if (dist > 1e-3f) f.Dir = dir;
                    bool mirror = Vector3.Dot(f.Dir, Right) < 0;
                    var pose = f.G == null && carrying.Count > 0 ? PaperPuppet.Carry(t) : PaperPuppet.Walk(t);
                    if (blocked) pose = PaperPuppet.Idle(t, 0);
                    f.P.Put(f.At, mirror, pose, f.At.y, view);
                    if (f.Leg >= f.Route.Count)
                    {
                        f.Act = f.After;
                        f.Since = now;
                    }
                    return;
                }
                case Act.Wait:
                {
                    f.P.Show(true);
                    var face = f.G == null ? hallMid - f.At : entry - f.At;
                    f.P.Put(f.At, Vector3.Dot(face, Right) < 0, PaperPuppet.Idle(t, f.Phase), f.At.y, view);
                    return;
                }
                case Act.SitDown:
                case Act.StandUp:
                case Act.Seated:
                {
                    f.P.Show(true);
                    var spot = tables[f.Table];
                    var seat = spot.Seats[f.Seat];
                    float u = Mathf.Clamp01((now - f.Since) / SitSeconds);
                    float sit = f.Act == Act.SitDown ? Mathf.SmoothStep(0, 1, u) : f.Act == Act.StandUp ? 1f - Mathf.SmoothStep(0, 1, u) : 1f;
                    bool fedNow = f.G != null && f.G.Plates.Any(pl => delivered.Contains(pl));
                    if (f.Act == Act.SitDown && u >= 1f) f.Act = Act.Seated;
                    var stand = Approach(f.Table, f.Seat);
                    var feet = Vector3.Lerp(stand, f.P.SeatedFeet(seat, view), sit) + Vector3.up * 0.04f * Mathf.Sin(sit * Mathf.PI);
                    var pose = fedNow && f.Act == Act.Seated ? PaperPuppet.Eat(t, f.Phase, sit) : PaperPuppet.SitWait(t, f.Phase, sit);
                    f.P.Put(feet, TableOnLeft(seat, spot.Top), pose, Mathf.Lerp(floorY, seat.y, sit), view, Mathf.Lerp(1f, 0.75f, sit),
                            (near ? 0.4f : 0.15f) * sit);
                    if (f.Act == Act.StandUp && u >= 1f)
                    {
                        f.At = stand;
                        Go(f, RouteOut(f), Act.Gone);
                    }
                    return;
                }
                case Act.Serve:
                {
                    f.P.Show(true);
                    float u = Mathf.Clamp01((now - f.Since) / ServeSeconds);
                    var mid = serveTable >= 0 && serveTable < tables.Count ? tables[serveTable].Top : hallMid;
                    if (u >= 0.45f && carrying.Count > 0)
                    {
                        foreach (var (_, pl) in carrying) delivered.Add(pl);
                        carrying.Clear();
                        f.P.Hold(null);
                    }
                    // turned so that his near hand, with the dish, is on the table's side
                    f.P.Put(f.At, !TableOnLeft(f.At, mid), PaperPuppet.Serve(t, u), f.At.y, view);
                    if (u >= 1f) Go(f, RouteTo(f, home, false), Act.Wait);
                    return;
                }
            }
        }

        /// <summary>Someone walking or serving within 0.8 m ahead of `f` (seated guests and those waiting at the door
        /// are kept clear of by the stools and the way in); of two walking face to face, the one that came later gives way.</summary>
        Figure AheadOf(Figure f, Vector3 dir, float now)
        {
            foreach (var o in figures.Values.Concat(going).Append(waiter))
            {
                if (o == null || o == f || !(o.Act is Act.Walk or Act.Serve) || (o.Act == Act.Walk && now < o.Hold)) continue;
                var d = new Vector3(o.At.x - f.At.x, 0, o.At.z - f.At.z);
                float dd = d.magnitude;
                if (dd > 0.8f || dd < 1e-4f || Vector3.Dot(d / dd, dir) < 0.3f) continue;
                if (o.Act == Act.Walk && Vector3.Dot(o.Dir, dir) < -0.3f && f.Id < o.Id) continue;
                return o;
            }
            return null;
        }

        /// <summary>A speech bubble: white paper, a few lines of a guest's words.</summary>
        Bubble MakeSpeech(string name, Vector3 at)
        {
            var go = new GameObject(name, typeof(Canvas));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var b = new Bubble { Rt = (RectTransform)go.transform };
            b.Rt.SetParent(transform, false);
            b.Rt.sizeDelta = new Vector2(620, 150);
            b.Rt.position = at;
            var bg = UIKit.Rect(b.Rt, "Bg", Vector2.zero, Vector2.one);
            b.Bg = UIKit.Panel(bg, Color.white);
            var txt = UIKit.Rect(bg, "Text", Vector2.zero, Vector2.one, new Vector2(10, 4), new Vector2(-10, -4));
            b.Text = UIKit.Label(txt, "", 30, UIKit.Ink, TextAnchor.MiddleCenter).Fit(16);
            b.Rt.gameObject.SetActive(false);
            return b;
        }

        Bubble MakeBubble(string name, Vector3 at)
        {
            var go = new GameObject(name, typeof(Canvas));
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var b = new Bubble { Rt = (RectTransform)go.transform };
            b.Rt.SetParent(transform, false);
            b.Rt.sizeDelta = new Vector2(360, 104);
            b.Rt.position = at;
            var bg = UIKit.Rect(b.Rt, "Bg", Vector2.zero, Vector2.one);
            b.Bg = UIKit.Panel(bg, UIKit.Paper);
            var txt = UIKit.Rect(bg, "Text", new Vector2(0, 0.3f), Vector2.one, new Vector2(10, 0), new Vector2(-10, 0));
            b.Text = UIKit.Label(txt, "", 40, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(22);
            var barBg = UIKit.Rect(bg, "Bar", new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 12), new Vector2(-20, 30));
            UIKit.Panel(barBg, new Color(0, 0, 0, 0.12f), false);
            var fillRt = UIKit.Rect(barBg, "Fill", Vector2.zero, Vector2.one);
            b.Bar = fillRt.gameObject.AddComponent<Image>();
            b.Bar.type = Image.Type.Filled;
            b.Bar.fillMethod = Image.FillMethod.Horizontal;
            b.Rt.gameObject.SetActive(false);
            return b;
        }
    }
}
