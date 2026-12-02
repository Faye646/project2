using UnityEngine;

namespace BianHe
{
    /// <summary>
    /// The ground round the shop, which only takes its shadow (the user, 2026-11-30: "不要那些土路和建筑了，你给地面上加上一
    /// 大块阴影，符合整个建筑物的的那种"). The street with the road and the neighbours is gone again; in its place a wide
    /// plane at the foot of the shop's plinth, drawn by Resources/Shaders/GroundShadow: the paper stays as it was, and the
    /// whole shop's shadow (its walls, posts, steps, stairs and upper floor, as the sun casts them) lies on it in the cool
    /// shade the floors take. It casts no shadow itself and nothing collides with it.
    /// </summary>
    public static class GroundShadow
    {
        const float Size = 220f;    // metres a side: every shop and the widest view, never out to the cook set (300 m away)
        const float Below = 0.005f; // just under the ground the plinths and the stepping stones stand on

        /// <summary>The ground, centred under `centre`; null in a copy without the shader.</summary>
        public static GameObject Make(Vector3 centre)
        {
            var shader = Resources.Load<Shader>("Shaders/GroundShadow");
            if (!shader) return null;
            float h = Size / 2;
            var mesh = new Mesh { name = "GroundShadow" };
            mesh.SetVertices(new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) });
            mesh.SetNormals(new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            var go = new GameObject("GroundShadow");
            go.transform.position = new Vector3(centre.x, -Below, centre.z);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(shader) { name = "GroundShadow" };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            return go;
        }
    }
}
