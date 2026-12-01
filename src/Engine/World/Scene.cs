using System.Numerics;

namespace Engine;

public sealed class SceneObject
{
    public Mesh? Mesh { get; init; }
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Scale { get; set; } = Vector3.One;

    public Vector3 Albedo { get; set; } = new(0.8f, 0.8f, 0.85f);
    public float Specular { get; set; } = 0.25f;
    public float Shininess { get; set; } = 32f;
    public float Emissive { get; set; }
    /// <summary>0 = uniform albedo, 1 = checkered ground with grid lines.</summary>
    public int Pattern { get; set; }
    public bool CastShadow { get; set; } = true;

    /// <summary>Path-tracer surface roughness (0 = mirror, 1 = fully rough).</summary>
    public float Roughness { get; set; } = 0.5f;
    /// <summary>1 = metallic reflection, 0 = dielectric diffuse.</summary>
    public float Metallic { get; set; }
    /// <summary>1 = glass: refracts and reflects light.</summary>
    public float Transmission { get; set; }
    /// <summary>Index of refraction used when Transmission is enabled.</summary>
    public float Ior { get; set; } = 1.5f;

    public Matrix4x4 Transform => MathUtil.Trs(Position, Rotation, Scale);
}

public sealed class Scene : IDisposable
{
    private readonly List<Mesh> _ownedMeshes = [];

    public List<SceneObject> Objects { get; } = [];
    public Vector3 ShadowCenter { get; set; } = new(0f, 2f, 0f);
    public float ShadowRadius { get; set; } = 24f;

    public Mesh Adopt(Mesh mesh)
    {
        _ownedMeshes.Add(mesh);
        return mesh;
    }

    public void Dispose()
    {
        foreach (Mesh mesh in _ownedMeshes) mesh.Dispose();
        _ownedMeshes.Clear();
    }
}
