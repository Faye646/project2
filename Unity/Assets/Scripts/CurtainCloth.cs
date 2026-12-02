using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BianHe
{
    /// <summary>
    /// The shop's curtains (门帘 on the doors, the short ones over the windows) as heavy hanging cloth (the user's ask,
    /// 2026-11-28: "给门帘柔软化，做一个重布料的结算"). In the white model each strip is a thin box in the blue M_Cloth
    /// material, merged into its wall's mesh (level_kit.curtain). At run time each strip is found (the M_Cloth triangles,
    /// split into the pieces they make), taken out of the wall's mesh, and put back as a sheet of the same size and place
    /// (CurtainSheet): pinned along its top edge to the rod, heavy, still until the figures walking through push it aside
    /// (their bodies' capsules), then swinging back and hanging straight again, left alone.
    ///
    /// Its own simulation, not Unity's Cloth (2026-12-01; the user kept seeing them flicker: "餐厅的窗帘还是在高频闪动那个
    /// 表面，尤其是廊道附近那些窗帘"). Unity's Cloth welds a two-sided sheet's front and back into one set of points and
    /// gives each point one normal, from both sides' triangles, which cancel: while the cloth was awake its shading
    /// jumped from light to dark frame to frame, and by the corridor the 小二 standing within reach kept it awake (and
    /// pushing at it, trembling). Now each side gets its own normal from the grid, and a body standing still holds the
    /// sheet still. (Earlier: no shadow of its own and no ink line, both of which had flickered with the two sides on one
    /// another; no wind.)
    /// </summary>
    public static class CurtainCloth
    {
        /// <summary>A level whose curtains are sheets already.</summary>
        class Done : MonoBehaviour { public readonly List<CurtainSheet> Sheets = new(); }

        const float Cell = 0.07f;   // the grid's spacing, metres
        const float Reach = 0.45f;  // how near a body has to come to wake a sheet

        /// <summary>Bodies that push the curtains besides the figures' (a probe in the screenshot runs).</summary>
        public static readonly List<CapsuleCollider> Extra = new();

        /// <summary>Turns a level's curtain strips into sheets (once per level); returns them.</summary>
        public static List<CurtainSheet> Build(Transform level)
        {
            var done = level.GetComponent<Done>();
            if (done) return done.Sheets;
            done = level.gameObject.AddComponent<Done>();
            foreach (var mf in level.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                var mesh = mf.sharedMesh;
                if (!mr || !mesh || !mesh.isReadable) continue;
                var mats = mr.sharedMaterials;
                int sub = System.Array.FindIndex(mats, m => m && m.name.StartsWith("M_Cloth"));
                if (sub < 0 || sub >= mesh.subMeshCount) continue;
                var cloth = mats[sub];
                foreach (var strip in Strips(mesh, sub, mf.transform))
                {
                    var sheet = Sheet(strip, cloth, mf.transform.parent ? mf.transform.parent : level);
                    if (sheet) done.Sheets.Add(sheet);
                }
                // the strips out of the wall's mesh (a copy: the model asset stays as it is)
                var copy = Object.Instantiate(mesh);
                copy.name = mesh.name + " (no curtains)";
                copy.SetTriangles(new int[0], sub);
                mf.sharedMesh = copy;
            }
            return done.Sheets;
        }

        /// <summary>The curtain strips in a mesh's M_Cloth triangles: its pieces that hang (taller than they are thick, a few
        /// centimetres thin across).</summary>
        static IEnumerable<Bounds> Strips(Mesh mesh, int sub, Transform t) =>
            Pieces(mesh, sub, t).Where(b => b.size.y > 0.08f && Mathf.Min(b.size.x, b.size.z) < 0.06f && Mathf.Max(b.size.x, b.size.z) > 0.08f);

        /// <summary>The pieces a submesh's triangles make (triangles that share a corner, by position, to the millimetre),
        /// each as its box in the world.</summary>
        static IEnumerable<Bounds> Pieces(Mesh mesh, int sub, Transform t)
        {
            var verts = mesh.vertices;
            var tris = mesh.GetTriangles(sub);
            var key = new Dictionary<Vector3Int, int>();
            int Id(Vector3 v)
            {
                var k = new Vector3Int(Mathf.RoundToInt(v.x * 1000), Mathf.RoundToInt(v.y * 1000), Mathf.RoundToInt(v.z * 1000));
                if (!key.TryGetValue(k, out int id)) key[k] = id = key.Count;
                return id;
            }
            var parent = new List<int>();
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            var ids = new int[tris.Length];
            for (int i = 0; i < tris.Length; i++)
            {
                ids[i] = Id(verts[tris[i]]);
                while (parent.Count < key.Count) parent.Add(parent.Count);
            }
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = Find(ids[i]), b = Find(ids[i + 1]), c = Find(ids[i + 2]);
                parent[b] = a;
                parent[Find(c)] = Find(a);
            }
            var boxes = new Dictionary<int, Bounds>();
            for (int i = 0; i < tris.Length; i++)
            {
                int r = Find(ids[i]);
                var w = t.TransformPoint(verts[tris[i]]);
                if (boxes.TryGetValue(r, out var b)) { b.Encapsulate(w); boxes[r] = b; }
                else boxes[r] = new Bounds(w, Vector3.zero);
            }
            return boxes.Values;
        }

        /// <summary>A hanging sheet where a strip was: its width across the opening, its drop, both sides drawn.</summary>
        static CurtainSheet Sheet(Bounds b, Material mat, Transform parent)
        {
            bool alongX = b.size.x >= b.size.z;
            float w = alongX ? b.size.x : b.size.z, h = b.size.y;
            int cols = Mathf.Max(3, Mathf.RoundToInt(w / Cell) + 1), rows = Mathf.Max(4, Mathf.RoundToInt(h / Cell) + 1);
            var go = new GameObject("Curtain");
            go.transform.SetParent(parent, true);
            // at the rod, the middle of the strip; local x across the strip, y up (the sheet hangs below), z through it (its
            // two sides face ±z)
            var right = alongX ? Vector3.right : Vector3.forward;
            go.transform.SetPositionAndRotation(new Vector3(b.center.x, b.max.y, b.center.z),
                Quaternion.LookRotation(Vector3.Cross(right, Vector3.up), Vector3.up));
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = SheetMaterial(mat);
            // no shadow of its own: its two sides lie on one another, and each shadowing the other flickered as it moved
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var sheet = go.AddComponent<CurtainSheet>();
            sheet.Setup(w, h, cols, rows);
            return sheet;
        }

        static readonly Dictionary<Material, Material> sheetMats = new();

        /// <summary>The cloth's material for a sheet: without its ink line. A sheet's two sides lie on one another, and the
        /// far side's outline (moved across the screen, not in depth) was drawn at the near side's depth: the two fought
        /// pixel by pixel as the cloth moved (2026-11-30: "窗帘模型还是在高频闪动").</summary>
        static Material SheetMaterial(Material mat)
        {
            if (!sheetMats.TryGetValue(mat, out var m) || !m)
            {
                m = new Material(mat) { name = mat.name + " (sheet)" };
                m.SetShaderPassEnabled("SRPDefaultUnlit", false);
                sheetMats[mat] = m;
            }
            return m;
        }

        /// <summary>
        /// Each frame, with the figures' bodies: each sheet told which of them are within reach (it wakes for them; with
        /// none near and its swing died away, it hangs straight and is left alone: the user, 2026-11-30: "没有遇到人的时候
        /// 你就让他们垂下来就行了").
        /// </summary>
        public static void Rest(List<CurtainSheet> sheets, IEnumerable<CapsuleCollider> bodies)
        {
            var live = bodies.Concat(Extra).Where(c => c && c.enabled && c.gameObject.activeInHierarchy).ToList();
            foreach (var s in sheets)
                if (s) s.Feel(live, Reach);
        }
    }

    /// <summary>
    /// One curtain sheet: a grid of points (Verlet: each moves on as it was moving, damped, pulled down), the top row
    /// pinned to the rod, kept to its lengths across, down and on the diagonals (and a little against bending), pushed
    /// out of the bodies within reach, kept between the posts of its opening and off the wall behind it. Drawn as two
    /// sides from the same points, each with its own normals worked out from the grid: front and back never share one.
    /// Asleep (nothing worked out, nothing drawn anew) while nobody is near and it hangs still.
    /// </summary>
    public sealed class CurtainSheet : MonoBehaviour
    {
        const float Step = 1f / 60f;
        const int Iterations = 8;
        const float Damping = 0.93f;    // per step: heavy cloth, its swing dies away in a second or so
        const float Gravity = 14.7f;    // m/s²: half as heavy again as gravity alone
        const float Margin = 0.03f;     // how far off a body the cloth keeps
        const float MaxSwing = 0.6f;    // how far it can be pushed through its opening (m), either way
        const int EnvMask = 1 << 2;     // the shop's colliders (GuestViews: the Ignore Raycast layer)

        int cols, rows, n;
        float w, h, dx, dy, diag;
        Vector3[] pos, prev, verts, normals;
        Mesh mesh;
        Bounds box;                     // where it can be, in its own space
        float zBack = -MaxSwing, zFront = MaxSwing;
        bool measured, awake;
        int still;
        float acc;
        readonly List<(Vector3 a, Vector3 b, float r)> near = new();

        /// <summary>Asleep: hanging still, nobody near.</summary>
        public bool Asleep => !awake;

        public void Setup(float width, float height, int c, int r)
        {
            w = width;
            h = height;
            cols = c;
            rows = r;
            n = cols * rows;
            dx = w / (cols - 1);
            dy = h / (rows - 1);
            diag = Mathf.Sqrt(dx * dx + dy * dy);
            pos = new Vector3[n];
            prev = new Vector3[n];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    pos[j * cols + i] = prev[j * cols + i] = new Vector3(-w / 2 + dx * i, -dy * j, 0);
            verts = new Vector3[2 * n];
            normals = new Vector3[2 * n];
            var uv = new Vector2[2 * n];
            var tri = new List<int>();
            for (int side = 0; side < 2; side++)   // the front (facing -z) and the back (+z), from the same points
            {
                int o = side * n;
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i < cols; i++)
                        uv[o + j * cols + i] = new Vector2(i / (float)(cols - 1), 1 - j / (float)(rows - 1));
                for (int j = 0; j < rows - 1; j++)
                    for (int i = 0; i < cols - 1; i++)
                    {
                        int a = o + j * cols + i, b = a + cols;
                        if (side == 0) tri.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                        else tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
            }
            mesh = new Mesh { name = "CurtainSheet" };
            mesh.MarkDynamic();
            Shape();
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.SetTriangles(tri, 0);
            box = new Bounds(new Vector3(0, -h / 2, 0), new Vector3(w + 0.1f, h + 0.2f, 2 * MaxSwing + 0.1f));   // (where it can be, and a little)
            mesh.bounds = box;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        /// <summary>The bodies within reach of it now (in its own space: each capsule's axis and radius); it wakes for them.</summary>
        public void Feel(List<CapsuleCollider> bodies, float reach)
        {
            near.Clear();
            var zone = box;
            zone.Expand(2 * reach);
            foreach (var c in bodies)
            {
                var t = c.transform;
                var axis = c.direction == 0 ? Vector3.right : c.direction == 2 ? Vector3.forward : Vector3.up;
                var s = t.lossyScale;
                float along = Mathf.Abs(c.direction == 0 ? s.x : c.direction == 2 ? s.z : s.y);
                float r = c.radius * Mathf.Max(Mathf.Abs(c.direction == 0 ? s.y : s.x), Mathf.Abs(c.direction == 2 ? s.y : s.z));
                float half = Mathf.Max(0f, c.height * 0.5f * along - r);
                var mid = t.TransformPoint(c.center);
                var dir = t.TransformDirection(axis).normalized;
                var a = transform.InverseTransformPoint(mid - dir * half);
                var b = transform.InverseTransformPoint(mid + dir * half);
                var seg = new Bounds(a, Vector3.zero);
                seg.Encapsulate(b);
                seg.Expand(2 * r);
                if (seg.Intersects(zone)) near.Add((a, b, r));
            }
            if (near.Count > 0 && !awake)
            {
                awake = true;
                still = 0;
                acc = 0;
                if (!measured) Measure();
            }
        }

        /// <summary>How far it can swing either way before the wall or the window behind it (the shop's colliders, made
        /// after the sheets), a couple of centimetres short of it.</summary>
        void Measure()
        {
            measured = true;
            var hits = new RaycastHit[8];
            foreach (var sideways in new[] { -1f, 1f })
            {
                float room = MaxSwing;
                foreach (var u in new[] { -0.35f, 0f, 0.35f })
                    foreach (var v in new[] { 0.15f, 0.5f, 0.9f })
                    {
                        var from = transform.TransformPoint(new Vector3(u * w, -v * h, 0));
                        var dir = transform.TransformDirection(new Vector3(0, 0, sideways));
                        int k = Physics.RaycastNonAlloc(from, dir, hits, MaxSwing, EnvMask, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < k; i++)
                            if (hits[i].collider is MeshCollider) room = Mathf.Min(room, hits[i].distance - 0.02f);
                    }
                room = Mathf.Max(0f, room);
                if (sideways < 0) zBack = -room;
                else zFront = room;
            }
        }

        void LateUpdate()
        {
            if (!awake) return;
            acc += Mathf.Min(Time.deltaTime, 0.1f);
            int steps = 0;
            while (acc >= Step && steps < 4)
            {
                Simulate();
                acc -= Step;
                steps++;
            }
            if (steps == 0) return;
            if (steps == 4) acc = 0;
            float moved = 0f;
            for (int k = cols; k < n; k++) moved = Mathf.Max(moved, (pos[k] - prev[k]).sqrMagnitude);
            Shape();
            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.bounds = box;
            // asleep once nobody is near and it has hung still for half a second
            if (near.Count == 0 && moved < 1e-8f) { if (++still > 30) awake = false; }
            else still = 0;
        }

        void Simulate()
        {
            float g = Gravity * Step * Step;
            for (int k = cols; k < n; k++)   // (the top row is on the rod)
            {
                var p = pos[k];
                var v = (p - prev[k]) * Damping;
                prev[k] = p;
                pos[k] = new Vector3(p.x + v.x, p.y + v.y - g, p.z + v.z);
            }
            for (int it = 0; it < Iterations; it++)
            {
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i < cols; i++)
                    {
                        int k = j * cols + i;
                        if (i + 1 < cols) Keep(k, k + 1, dx, 1f);
                        if (j + 1 < rows) Keep(k, k + cols, dy, 1f);
                        if (i + 1 < cols && j + 1 < rows)
                        {
                            Keep(k, k + cols + 1, diag, 0.5f);
                            Keep(k + 1, k + cols, diag, 0.5f);
                        }
                        if (i + 2 < cols) Keep(k, k + 2, 2 * dx, 0.2f);
                        if (j + 2 < rows) Keep(k, k + 2 * cols, 2 * dy, 0.2f);
                    }
                foreach (var (a, b, r) in near) Push(a, b, r + Margin);
                for (int k = cols; k < n; k++)
                {
                    var p = pos[k];
                    p.x = Mathf.Clamp(p.x, -w / 2, w / 2);
                    p.z = Mathf.Clamp(p.z, zBack, zFront);
                    p.y = Mathf.Min(p.y, 0f);
                    pos[k] = p;
                }
            }
        }

        /// <summary>Two points drawn toward (or apart to) their length, by `stiff` of the way; a pinned one stays.</summary>
        void Keep(int a, int b, float len, float stiff)
        {
            bool pa = a < cols, pb = b < cols;
            if (pa && pb) return;
            var d = pos[b] - pos[a];
            float l = d.magnitude;
            if (l < 1e-6f) return;
            var corr = d * ((l - len) / l * stiff);
            if (pa) pos[b] -= corr;
            else if (pb) pos[a] += corr;
            else
            {
                pos[a] += corr * 0.5f;
                pos[b] -= corr * 0.5f;
            }
        }

        /// <summary>The points within `r` of a body's axis put out on its surface (straight out from the axis; on the
        /// axis itself, out through the sheet's face).</summary>
        void Push(Vector3 a, Vector3 b, float r)
        {
            var ab = b - a;
            float len2 = Mathf.Max(1e-8f, ab.sqrMagnitude);
            for (int k = cols; k < n; k++)
            {
                var p = pos[k];
                float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
                var q = a + ab * t;
                var d = p - q;
                float l2 = d.sqrMagnitude;
                if (l2 >= r * r) continue;
                float l = Mathf.Sqrt(l2);
                if (l < 1e-5f)
                {
                    d = new Vector3(0, 0, p.z >= q.z ? 1f : -1f);
                    l = 1f;
                }
                pos[k] = q + d * (r / l);
            }
        }

        /// <summary>The two sides from the points: the front's normal from the grid (across × down), the back's the other way.</summary>
        void Shape()
        {
            for (int k = 0; k < n; k++)
            {
                int i = k % cols, j = k / cols;
                var across = pos[i + 1 < cols ? k + 1 : k] - pos[i > 0 ? k - 1 : k];
                var down = pos[j + 1 < rows ? k + cols : k] - pos[j > 0 ? k - cols : k];
                var nf = Vector3.Cross(across, down);
                nf = nf.sqrMagnitude > 1e-12f ? nf.normalized : Vector3.back;
                verts[k] = verts[n + k] = pos[k];
                normals[k] = nf;
                normals[n + k] = -nf;
            }
        }
    }
}
