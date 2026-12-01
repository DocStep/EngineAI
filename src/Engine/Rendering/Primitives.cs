using System.Numerics;

namespace Engine;

/// <summary>Procedural mesh generation with outward-facing CCW winding.</summary>
public static class Primitives
{
    public static MeshData Plane(float halfSize)
    {
        Vector3 up = Vector3.UnitY;
        Vertex[] vertices =
        [
            new(new Vector3(-halfSize, 0f, -halfSize), up),
            new(new Vector3(halfSize, 0f, -halfSize), up),
            new(new Vector3(halfSize, 0f, halfSize), up),
            new(new Vector3(-halfSize, 0f, halfSize), up),
        ];
        uint[] indices = [0, 3, 2, 0, 2, 1];
        return new MeshData(vertices, indices);
    }

    public static MeshData Box(Vector3 size)
    {
        var vertices = new List<Vertex>(24);
        var indices = new List<uint>(36);
        Vector3 half = size * 0.5f;

        AddFace(vertices, indices, Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY, half);
        AddFace(vertices, indices, -Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, half);
        AddFace(vertices, indices, Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ, half);
        AddFace(vertices, indices, -Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, half);
        AddFace(vertices, indices, Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, half);
        AddFace(vertices, indices, -Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY, half);

        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    private static void AddFace(
        List<Vertex> vertices,
        List<uint> indices,
        Vector3 normal,
        Vector3 tangent,
        Vector3 bitangent,
        Vector3 half)
    {
        uint start = (uint)vertices.Count;
        Vector3 center = normal * half;
        Vector3 u = tangent * half;
        Vector3 v = bitangent * half;

        vertices.Add(new Vertex(center - u - v, normal));
        vertices.Add(new Vertex(center + u - v, normal));
        vertices.Add(new Vertex(center + u + v, normal));
        vertices.Add(new Vertex(center - u + v, normal));

        indices.Add(start);
        indices.Add(start + 1);
        indices.Add(start + 2);
        indices.Add(start);
        indices.Add(start + 2);
        indices.Add(start + 3);
    }

    public static MeshData Sphere(float radius, int segments = 48, int rings = 24)
    {
        segments = Math.Max(segments, 3);
        rings = Math.Max(rings, 2);

        var vertices = new List<Vertex>((rings + 1) * (segments + 1));
        var indices = new List<uint>(rings * segments * 6);
        int stride = segments + 1;

        for (int i = 0; i <= rings; i++)
        {
            float theta = MathF.PI * i / rings;
            float sinTheta = MathF.Sin(theta);
            float cosTheta = MathF.Cos(theta);
            for (int j = 0; j <= segments; j++)
            {
                float phi = MathF.Tau * j / segments;
                Vector3 normal = new(sinTheta * MathF.Cos(phi), cosTheta, sinTheta * MathF.Sin(phi));
                vertices.Add(new Vertex(normal * radius, normal));
            }
        }

        for (int i = 0; i < rings; i++)
        {
            for (int j = 0; j < segments; j++)
            {
                uint a = (uint)(i * stride + j);
                uint b = a + 1;
                uint c = a + (uint)stride + 1;
                uint d = a + (uint)stride;
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
                indices.Add(a);
                indices.Add(c);
                indices.Add(d);
            }
        }

        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    public static MeshData Torus(float majorRadius, float minorRadius, int majorSegments = 64, int minorSegments = 24)
    {
        majorSegments = Math.Max(majorSegments, 3);
        minorSegments = Math.Max(minorSegments, 3);

        var vertices = new List<Vertex>((majorSegments + 1) * (minorSegments + 1));
        var indices = new List<uint>(majorSegments * minorSegments * 6);
        int stride = minorSegments + 1;

        for (int i = 0; i <= majorSegments; i++)
        {
            float u = MathF.Tau * i / majorSegments;
            float cosU = MathF.Cos(u);
            float sinU = MathF.Sin(u);
            for (int j = 0; j <= minorSegments; j++)
            {
                float v = MathF.Tau * j / minorSegments;
                float cosV = MathF.Cos(v);
                float sinV = MathF.Sin(v);

                Vector3 normal = new(cosV * cosU, sinV, cosV * sinU);
                float ring = majorRadius + cosV * minorRadius;
                Vector3 position = new(cosU * ring, sinV * minorRadius, sinU * ring);
                vertices.Add(new Vertex(position, normal));
            }
        }

        for (int i = 0; i < majorSegments; i++)
        {
            for (int j = 0; j < minorSegments; j++)
            {
                uint a = (uint)(i * stride + j);
                uint b = a + 1;
                uint c = a + (uint)stride + 1;
                uint d = a + (uint)stride;
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
                indices.Add(a);
                indices.Add(c);
                indices.Add(d);
            }
        }

        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    public static MeshData Cylinder(float radius, float height, int segments = 48)
    {
        segments = Math.Max(segments, 3);
        float half = height * 0.5f;
        var vertices = new List<Vertex>();
        var indices = new List<uint>();

        for (int j = 0; j <= segments; j++)
        {
            float phi = MathF.Tau * j / segments;
            Vector3 radial = new(MathF.Cos(phi), 0f, MathF.Sin(phi));
            vertices.Add(new Vertex(new Vector3(radial.X * radius, -half, radial.Z * radius), radial));
            vertices.Add(new Vertex(new Vector3(radial.X * radius, half, radial.Z * radius), radial));
        }

        for (int j = 0; j < segments; j++)
        {
            uint b0 = (uint)(j * 2);
            uint t0 = b0 + 1;
            uint b1 = b0 + 2;
            uint t1 = b0 + 3;
            indices.Add(b0);
            indices.Add(t0);
            indices.Add(t1);
            indices.Add(b0);
            indices.Add(t1);
            indices.Add(b1);
        }

        AddCap(vertices, indices, segments, radius, -half, -1f);
        AddCap(vertices, indices, segments, radius, half, 1f);
        return new MeshData(vertices.ToArray(), indices.ToArray());
    }

    private static void AddCap(List<Vertex> vertices, List<uint> indices, int segments, float radius, float y, float direction)
    {
        Vector3 normal = new(0f, direction, 0f);
        uint center = (uint)vertices.Count;
        vertices.Add(new Vertex(new Vector3(0f, y, 0f), normal));

        for (int j = 0; j <= segments; j++)
        {
            float phi = MathF.Tau * j / segments;
            vertices.Add(new Vertex(new Vector3(MathF.Cos(phi) * radius, y, MathF.Sin(phi) * radius), normal));
        }

        for (int j = 0; j < segments; j++)
        {
            uint rim0 = center + 1 + (uint)j;
            uint rim1 = rim0 + 1;
            indices.Add(center);
            if (direction > 0f)
            {
                indices.Add(rim1);
                indices.Add(rim0);
            }
            else
            {
                indices.Add(rim0);
                indices.Add(rim1);
            }
        }
    }
}
