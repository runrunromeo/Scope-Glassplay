using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ScopeLensEffects
{
    internal static class GlassMesh
    {
        private sealed class Entry { public float[] Positions; public int[] Triangles; public string Why; }
        private static readonly Dictionary<Mesh, Entry> cache = new Dictionary<Mesh, Entry>();

        internal static bool Read(Mesh mesh, out float[] positions, out int[] triangles, out string why)
        {
            if (!cache.TryGetValue(mesh, out Entry e))
            {
                if (cache.Count > 300) cache.Clear();
                e = new Entry();
                try { Load(mesh, e); }
                catch (Exception error) { e.Positions = null; e.Why = "read failed: " + error.Message; }
                cache[mesh] = e;
            }
            positions = e.Positions;
            triangles = e.Triangles;
            why = e.Why;
            return positions != null && triangles != null;
        }

        internal static float[] Outline(float[] pos, int[] tri, Vector3 centre, Vector3 axisU, Vector3 axisV, float radius, int bins,
            out int samples, out double area)
        {
            samples = 0;
            area = 0;
            float cx = centre.x, cy = centre.y, cz = centre.z;
            float ux = axisU.x, uy = axisU.y, uz = axisU.z, vx = axisV.x, vy = axisV.y, vz = axisV.z;
            float r = Math.Max(radius, 1e-6f);
            int n = pos.Length / 3;
            var lx = new float[n];
            var ly = new float[n];
            for (int i = 0; i < n; i++)
            {
                float dx = pos[3 * i] - cx, dy = pos[3 * i + 1] - cy, dz = pos[3 * i + 2] - cz;
                lx[i] = (dx * ux + dy * uy + dz * uz) / r;
                ly[i] = (dx * vx + dy * vy + dz * vz) / r;
            }
            var radii = new float[bins];
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                area += Math.Abs((lx[b] - lx[a]) * (ly[c] - ly[a]) - (lx[c] - lx[a]) * (ly[b] - ly[a])) * 0.5;
                samples += SampleEdge(radii, lx[a], ly[a], lx[b], ly[b]);
                samples += SampleEdge(radii, lx[b], ly[b], lx[c], ly[c]);
                samples += SampleEdge(radii, lx[c], ly[c], lx[a], ly[a]);
            }
            return radii;
        }

        private static int SampleEdge(float[] radii, float ax, float ay, float bx, float by)
        {
            int bins = radii.Length;
            float ex = bx - ax, ey = by - ay;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(ex * ex + ey * ey) / 0.005));
            if (steps > 4000) steps = 4000;
            for (int s = 0; s <= steps; s++)
            {
                float f = (float)s / steps, x = ax + ex * f, y = ay + ey * f;
                double angle = Math.Atan2(y, x) / (2.0 * Math.PI);
                if (angle < 0.0) angle += 1.0;
                int k = (int)(angle * bins + 0.5) % bins;
                float d = (float)Math.Sqrt(x * x + y * y);
                if (d > radii[k]) radii[k] = d;
            }
            return steps + 1;
        }

        internal static float[] FillGaps(float[] radii)
        {
            int bins = radii.Length;
            var filled = (float[])radii.Clone();
            for (int k = 0; k < bins; k++)
            {
                if (radii[k] > 0f) continue;
                for (int step = 1; step < bins / 2; step++)
                {
                    float a = radii[(k + step) % bins], b = radii[(k - step + bins) % bins];
                    if (a > 0f || b > 0f) { filled[k] = Math.Max(a, b); break; }
                }
            }
            return filled;
        }

        private static void Load(Mesh mesh, Entry e)
        {
            if (!mesh.HasVertexAttribute(VertexAttribute.Position)) { e.Why = "no positions"; return; }
            int count = mesh.vertexCount;
            if (count <= 0 || count > 300000) { e.Why = count + " vertices"; return; }
            int stream = mesh.GetVertexAttributeStream(VertexAttribute.Position);
            int offset = mesh.GetVertexAttributeOffset(VertexAttribute.Position);
            VertexAttributeFormat format = mesh.GetVertexAttributeFormat(VertexAttribute.Position);
            int stride = mesh.GetVertexBufferStride(stream);
            if (format != VertexAttributeFormat.Float32 && format != VertexAttributeFormat.Float16) { e.Why = "position format " + format; return; }
            IntPtr native = UnityEngine.Object.MarshalledUnityObject.MarshalNotNull(mesh);
            if (native == IntPtr.Zero) { e.Why = "no engine mesh"; return; }
            byte[] raw = ReadBuffer(Mesh.GetVertexBufferImpl_Injected(native, stream), stride * count);
            if (raw == null) { e.Why = "vertex buffer not read"; return; }
            var pos = new float[count * 3];
            for (int i = 0; i < count; i++)
            {
                int o = i * stride + offset;
                if (format == VertexAttributeFormat.Float32)
                {
                    pos[3 * i] = BitConverter.ToSingle(raw, o);
                    pos[3 * i + 1] = BitConverter.ToSingle(raw, o + 4);
                    pos[3 * i + 2] = BitConverter.ToSingle(raw, o + 8);
                }
                else
                {
                    pos[3 * i] = (float)BitConverter.ToHalf(raw, o);
                    pos[3 * i + 1] = (float)BitConverter.ToHalf(raw, o + 2);
                    pos[3 * i + 2] = (float)BitConverter.ToHalf(raw, o + 4);
                }
            }
            if (!MatchesBounds(pos, mesh.bounds)) { e.Why = "vertex data does not fill the mesh bounds"; return; }
            bool wide = mesh.indexFormat == IndexFormat.UInt32;
            int total = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                SubMeshDescriptor d = mesh.GetSubMesh(s);
                total = Math.Max(total, d.indexStart + d.indexCount);
            }
            if (total <= 0) { e.Why = "no indices"; return; }
            byte[] indexRaw = ReadBuffer(Mesh.GetIndexBufferImpl_Injected(native), total * (wide ? 4 : 2));
            if (indexRaw == null) { e.Why = "index buffer not read"; return; }
            var tris = new List<int>(total);
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                SubMeshDescriptor d = mesh.GetSubMesh(s);
                if (d.topology != MeshTopology.Triangles) continue;
                int end = Math.Min(d.indexStart + d.indexCount, total);
                for (int k = d.indexStart; k + 2 < end; k += 3)
                    for (int c = 0; c < 3; c++)
                    {
                        int at = k + c;
                        int index = (wide ? (int)BitConverter.ToUInt32(indexRaw, at * 4) : BitConverter.ToUInt16(indexRaw, at * 2)) + d.baseVertex;
                        if (index < 0 || index >= count) { e.Why = "index out of range"; return; }
                        tris.Add(index);
                    }
            }
            if (tris.Count == 0) { e.Why = "no triangles"; return; }
            e.Positions = pos;
            e.Triangles = tris.ToArray();
        }

        private static unsafe byte[] ReadBuffer(IntPtr buffer, int bytes)
        {
            if (buffer == IntPtr.Zero) return null;
            try
            {
                if (!GraphicsBuffer.IsValidBuffer_Injected(buffer)) return null;
                if ((long)GraphicsBuffer.get_count_Injected(buffer) * GraphicsBuffer.get_stride_Injected(buffer) < bytes) return null;
                var own = new byte[bytes];
                fixed (byte* p = own)
                {
                    var span = new UnityEngine.Bindings.ManagedSpanWrapper(p, bytes);
                    GraphicsBuffer.InternalGetData_Injected(buffer, ref span, 0, 0, bytes, 1);
                }
                return own;
            }
            finally
            {
                GraphicsBuffer.DestroyBuffer_Injected(buffer);
            }
        }

        private static bool MatchesBounds(float[] pos, Bounds expected)
        {
            float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i + 2 < pos.Length; i += 3)
            {
                float x = pos[i], y = pos[i + 1], z = pos[i + 2];
                if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z)) return false;
                minX = Math.Min(minX, x); minY = Math.Min(minY, y); minZ = Math.Min(minZ, z);
                maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); maxZ = Math.Max(maxZ, z);
            }
            Vector3 eMin = expected.min, eMax = expected.max, size = expected.size;
            float tolerance = 0.002f + (float)Math.Sqrt(size.x * size.x + size.y * size.y + size.z * size.z) * 0.05f;
            float dMin = (float)Math.Sqrt((minX - eMin.x) * (minX - eMin.x) + (minY - eMin.y) * (minY - eMin.y) + (minZ - eMin.z) * (minZ - eMin.z));
            float dMax = (float)Math.Sqrt((maxX - eMax.x) * (maxX - eMax.x) + (maxY - eMax.y) * (maxY - eMax.y) + (maxZ - eMax.z) * (maxZ - eMax.z));
            return dMin <= tolerance && dMax <= tolerance;
        }
    }
}
