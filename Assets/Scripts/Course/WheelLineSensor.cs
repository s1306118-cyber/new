using System.Collections.Generic;
using UnityEngine;

namespace DrivingClass
{
    // Thin painted strips and pipe meshes are tested on the road plane so suspension
    // height and non-convex collider queries cannot make a wheel pass through them.
    public sealed class WheelLineSensor
    {
        const float TireHalfWidth = 0.12f;
        const float VerticalClearance = 0.65f;
        readonly Bounds _bounds;
        readonly Vector2[] _vertices;
        readonly int[] _triangles;

        public WheelLineSensor(MeshFilter source, bool sidesOnly = false)
        {
            _bounds = source.GetComponent<Renderer>().bounds;
            var mesh = source.sharedMesh;
            var vertices = mesh.vertices;
            _vertices = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = source.transform.TransformPoint(vertices[i]);
                _vertices[i] = new Vector2(point.x, point.z);
                vertices[i] = point;
            }
            var triangles = mesh.triangles;
            _triangles = sidesOnly ? SelectSides(vertices, triangles) : triangles;
        }

        static int[] SelectSides(Vector3[] vertices, int[] triangles)
        {
            var sides = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (normal.sqrMagnitude < 1e-12f || Mathf.Abs(normal.normalized.y) > 0.65f) continue;
                sides.Add(a);
                sides.Add(b);
                sides.Add(c);
            }
            return sides.ToArray();
        }

        public bool Touches(Vector3 previous, Vector3 current)
        {
            if (Mathf.Min(previous.x, current.x) > _bounds.max.x + TireHalfWidth ||
                Mathf.Max(previous.x, current.x) < _bounds.min.x - TireHalfWidth ||
                Mathf.Min(previous.z, current.z) > _bounds.max.z + TireHalfWidth ||
                Mathf.Max(previous.z, current.z) < _bounds.min.z - TireHalfWidth ||
                Mathf.Min(previous.y, current.y) > _bounds.max.y + VerticalClearance ||
                Mathf.Max(previous.y, current.y) < _bounds.min.y - VerticalClearance)
                return false;

            var start = new Vector2(previous.x, previous.z);
            var end = new Vector2(current.x, current.z);
            for (int i = 0; i < _triangles.Length; i += 3)
            {
                var a = _vertices[_triangles[i]];
                var b = _vertices[_triangles[i + 1]];
                var c = _vertices[_triangles[i + 2]];
                if (InsideTriangle(start, a, b, c) || InsideTriangle(end, a, b, c) ||
                    TouchesEdge(start, end, a, b) || TouchesEdge(start, end, b, c) || TouchesEdge(start, end, c, a))
                    return true;
            }
            return false;
        }

        static float Cross(Vector2 a, Vector2 b) { return a.x * b.y - a.y * b.x; }

        static bool InsideTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float area = Cross(b - a, c - a);
            if (Mathf.Abs(area) < 0.000001f) return false;
            return Cross(b - a, p - a) * area >= 0f && Cross(c - b, p - b) * area >= 0f &&
                   Cross(a - c, p - c) * area >= 0f;
        }

        static bool TouchesEdge(Vector2 start, Vector2 end, Vector2 a, Vector2 b)
        {
            var travel = end - start;
            var edge = b - a;
            float cross = Cross(travel, edge);
            if (Mathf.Abs(cross) > 0.000001f)
            {
                float alongWheel = Cross(a - start, edge) / cross;
                float alongEdge = Cross(a - start, travel) / cross;
                if (alongWheel >= 0f && alongWheel <= 1f && alongEdge >= 0f && alongEdge <= 1f) return true;
            }

            const float widthSquared = TireHalfWidth * TireHalfWidth;
            return DistanceSquared(start, a, b) <= widthSquared || DistanceSquared(end, a, b) <= widthSquared ||
                   DistanceSquared(a, start, end) <= widthSquared || DistanceSquared(b, start, end) <= widthSquared;
        }

        static float DistanceSquared(Vector2 point, Vector2 start, Vector2 end)
        {
            var edge = end - start;
            float length = edge.sqrMagnitude;
            if (length < 0.000001f) return (point - start).sqrMagnitude;
            float along = Mathf.Clamp01(Vector2.Dot(point - start, edge) / length);
            return (point - (start + edge * along)).sqrMagnitude;
        }
    }
}
