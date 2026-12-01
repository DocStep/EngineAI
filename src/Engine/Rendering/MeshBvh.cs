using System.Numerics;

namespace Engine;

/// <summary>Flattened BVH for one mesh, packed as texels for the path tracer.</summary>
internal sealed class MeshBvh
{
    public Vector3 Min { get; init; }
    public Vector3 Max { get; init; }
    /// <summary>12 floats per node: min.xyz, left, max.xyz, right, first, count, pad, pad.</summary>
    public float[] Nodes { get; init; } = [];
    /// <summary>24 floats per triangle: p0, n0, p1, n1, p2, n2 (each vec4).</summary>
    public float[] Triangles { get; init; } = [];
}

/// <summary>Median-split BVH over a mesh's triangles, emitted in traversal order.</summary>
internal static class MeshBvhBuilder
{
    private const int LeafSize = 4;
    private const int NodeFloats = 12;
    private const int TriangleFloats = 24;

    private struct Node
    {
        public Vector3 Min;
        public Vector3 Max;
        public int Left;
        public int Right;
        public int First;
        public int Count;
    }

    private struct Triangle
    {
        public Vector3 Min;
        public Vector3 Max;
        public Vector3 Centroid;
    }

    private sealed class AxisComparer(Triangle[] triangles, int axis) : IComparer<int>
    {
        public int Compare(int a, int b)
            => Component(triangles[a].Centroid, axis).CompareTo(Component(triangles[b].Centroid, axis));
    }

    private static float Component(Vector3 value, int axis) => axis switch
    {
        0 => value.X,
        1 => value.Y,
        _ => value.Z,
    };

    public static MeshBvh Build(MeshData data)
    {
        int triangleCount = data.Indices.Length / 3;
        var triangles = new Triangle[triangleCount];
        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);

        for (int i = 0; i < triangleCount; i++)
        {
            Vector3 a = data.Vertices[(int)data.Indices[i * 3]].Position;
            Vector3 b = data.Vertices[(int)data.Indices[i * 3 + 1]].Position;
            Vector3 c = data.Vertices[(int)data.Indices[i * 3 + 2]].Position;
            Vector3 tmin = Vector3.Min(a, Vector3.Min(b, c));
            Vector3 tmax = Vector3.Max(a, Vector3.Max(b, c));
            triangles[i] = new Triangle
            {
                Min = tmin,
                Max = tmax,
                Centroid = (a + b + c) / 3f,
            };
            min = Vector3.Min(min, tmin);
            max = Vector3.Max(max, tmax);
        }

        int[] order = new int[triangleCount];
        for (int i = 0; i < triangleCount; i++) order[i] = i;

        var nodes = new List<Node>();
        BuildNode(nodes, triangles, order, 0, triangleCount);

        var nodeData = new float[nodes.Count * NodeFloats];
        for (int i = 0; i < nodes.Count; i++)
        {
            Node node = nodes[i];
            int o = i * NodeFloats;
            nodeData[o + 0] = node.Min.X;
            nodeData[o + 1] = node.Min.Y;
            nodeData[o + 2] = node.Min.Z;
            nodeData[o + 3] = node.Left;
            nodeData[o + 4] = node.Max.X;
            nodeData[o + 5] = node.Max.Y;
            nodeData[o + 6] = node.Max.Z;
            nodeData[o + 7] = node.Right;
            nodeData[o + 8] = node.First;
            nodeData[o + 9] = node.Count;
        }

        var triangleData = new float[triangleCount * TriangleFloats];
        for (int slot = 0; slot < triangleCount; slot++)
        {
            int source = order[slot];
            int o = slot * TriangleFloats;
            WriteVertex(triangleData, o, data, data.Indices[source * 3]);
            WriteVertex(triangleData, o + 8, data, data.Indices[source * 3 + 1]);
            WriteVertex(triangleData, o + 16, data, data.Indices[source * 3 + 2]);
        }

        return new MeshBvh
        {
            Min = min,
            Max = max,
            Nodes = nodeData,
            Triangles = triangleData,
        };
    }

    private static int BuildNode(List<Node> nodes, Triangle[] triangles, int[] order, int start, int count)
    {
        int index = nodes.Count;
        nodes.Add(default);

        Vector3 min = new(float.MaxValue);
        Vector3 max = new(float.MinValue);
        Vector3 centroidMin = new(float.MaxValue);
        Vector3 centroidMax = new(float.MinValue);

        for (int i = start; i < start + count; i++)
        {
            Triangle triangle = triangles[order[i]];
            min = Vector3.Min(min, triangle.Min);
            max = Vector3.Max(max, triangle.Max);
            centroidMin = Vector3.Min(centroidMin, triangle.Centroid);
            centroidMax = Vector3.Max(centroidMax, triangle.Centroid);
        }

        if (count <= LeafSize)
        {
            nodes[index] = new Node
            {
                Min = min,
                Max = max,
                Left = -1,
                Right = -1,
                First = start,
                Count = count,
            };
            return index;
        }

        Vector3 extent = centroidMax - centroidMin;
        int axis = extent.X >= extent.Y && extent.X >= extent.Z ? 0
            : extent.Y >= extent.Z ? 1
            : 2;

        Array.Sort(order, start, count, new AxisComparer(triangles, axis));
        int mid = start + count / 2;
        int left = BuildNode(nodes, triangles, order, start, mid - start);
        int right = BuildNode(nodes, triangles, order, mid, start + count - mid);

        nodes[index] = new Node
        {
            Min = min,
            Max = max,
            Left = left,
            Right = right,
            First = 0,
            Count = 0,
        };
        return index;
    }

    private static void WriteVertex(float[] target, int offset, MeshData data, uint vertexIndex)
    {
        Vertex vertex = data.Vertices[(int)vertexIndex];
        target[offset + 0] = vertex.Position.X;
        target[offset + 1] = vertex.Position.Y;
        target[offset + 2] = vertex.Position.Z;
        target[offset + 3] = 0f;
        target[offset + 4] = vertex.Normal.X;
        target[offset + 5] = vertex.Normal.Y;
        target[offset + 6] = vertex.Normal.Z;
        target[offset + 7] = 0f;
    }
}
