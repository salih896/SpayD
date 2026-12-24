using System.Collections.Generic;
using UnityEngine;

namespace GameClient
{
    /// <summary>Çizgi film dış çizgisi için yumuşatılmış normaller: aynı noktadaki köşelerin normal ortalaması tanjanta yazılır (Toon.shader okur).</summary>
    public static class ToonMesh
    {
        public static void Smooth(Mesh m)
        {
            var v = m.vertices; var n = m.normals;
            if (n.Length != v.Length) return;
            var sum = new Dictionary<Vector3Int, Vector3>();
            float q = 4000f / Mathf.Max(1e-6f, m.bounds.size.magnitude);
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * q);
            var seen = new HashSet<(Vector3Int, Vector3Int)>(); // aynı yön birden çok üçgende geçse de bir kez sayılır (küp köşesi eğilmesin)
            for (int i = 0; i < v.Length; i++)
            {
                var k = Key(v[i]);
                if (!seen.Add((k, Vector3Int.RoundToInt(n[i] * 50f)))) continue;
                sum.TryGetValue(k, out var s); sum[k] = s + n[i];
            }
            var t = new Vector4[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var s = sum[Key(v[i])];
                var d = s.sqrMagnitude > 1e-6f ? s.normalized : n[i];
                t[i] = new Vector4(d.x, d.y, d.z, 1f);
            }
            m.tangents = t;
        }
    }
}
