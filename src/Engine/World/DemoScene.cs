using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine;

/// <summary>Showcase scene: checkered ground, platform, emissive core, orbiting cubes and floating spheres.</summary>
public sealed class DemoScene : IDisposable
{
    private static readonly Vector3[] Rainbow =
    [
        new(0.95f, 0.28f, 0.24f),
        new(0.96f, 0.62f, 0.16f),
        new(0.95f, 0.85f, 0.22f),
        new(0.40f, 0.85f, 0.35f),
        new(0.24f, 0.80f, 0.78f),
        new(0.28f, 0.55f, 0.95f),
        new(0.55f, 0.38f, 0.92f),
        new(0.90f, 0.35f, 0.70f),
    ];

    private readonly SceneObject _core;
    private readonly SceneObject _coreRing;
    private readonly SceneObject _topTorus;
    private readonly SceneObject[] _orbiters;
    private readonly SceneObject[] _floaters;

    public Scene Scene { get; }

    private DemoScene(Scene scene, SceneObject core, SceneObject coreRing, SceneObject topTorus, SceneObject[] orbiters, SceneObject[] floaters)
    {
        Scene = scene;
        _core = core;
        _coreRing = coreRing;
        _topTorus = topTorus;
        _orbiters = orbiters;
        _floaters = floaters;
    }

    public static DemoScene Build(GL gl)
    {
        var scene = new Scene { ShadowCenter = new Vector3(0f, 2f, 0f), ShadowRadius = 24f };

        Mesh groundMesh = scene.Adopt(new Mesh(gl, Primitives.Plane(150f)));
        Mesh platformMesh = scene.Adopt(new Mesh(gl, Primitives.Cylinder(4.6f, 0.6f, 72)));
        Mesh sphereMesh = scene.Adopt(new Mesh(gl, Primitives.Sphere(1f, 48, 24)));
        Mesh cubeMesh = scene.Adopt(new Mesh(gl, Primitives.Box(new Vector3(1.1f))));
        Mesh ringMesh = scene.Adopt(new Mesh(gl, Primitives.Torus(2.6f, 0.09f, 128, 12)));
        Mesh bigTorusMesh = scene.Adopt(new Mesh(gl, Primitives.Torus(3.6f, 0.30f, 128, 24)));
        Mesh pillarMesh = scene.Adopt(new Mesh(gl, Primitives.Cylinder(0.55f, 7.5f, 40)));

        scene.Objects.Add(new SceneObject
        {
            Mesh = groundMesh,
            Albedo = new Vector3(0.27f, 0.29f, 0.33f),
            Specular = 0.06f,
            Shininess = 8f,
            Pattern = 1,
            CastShadow = false,
        });

        scene.Objects.Add(new SceneObject
        {
            Mesh = platformMesh,
            Position = new Vector3(0f, 0.30f, 0f),
            Albedo = new Vector3(0.33f, 0.33f, 0.36f),
            Specular = 0.30f,
            Shininess = 48f,
        });

        var core = new SceneObject
        {
            Mesh = sphereMesh,
            Position = new Vector3(0f, 2.45f, 0f),
            Scale = new Vector3(1.15f),
            Albedo = new Vector3(1.0f, 0.62f, 0.25f),
            Emissive = 1.3f,
            Specular = 0f,
            CastShadow = false,
        };
        scene.Objects.Add(core);

        var coreRing = new SceneObject
        {
            Mesh = ringMesh,
            Position = core.Position,
            Albedo = new Vector3(0.95f, 0.78f, 0.45f),
            Emissive = 0.45f,
            Specular = 0.4f,
            Shininess = 64f,
        };
        scene.Objects.Add(coreRing);

        var topTorus = new SceneObject
        {
            Mesh = bigTorusMesh,
            Position = new Vector3(0f, 5.7f, 0f),
            Albedo = new Vector3(0.55f, 0.63f, 0.74f),
            Specular = 0.85f,
            Shininess = 96f,
        };
        scene.Objects.Add(topTorus);

        var pillars = new SceneObject[4];
        Vector2[] pillarSpots = [new(-11f, -11f), new(11f, -11f), new(11f, 11f), new(-11f, 11f)];
        for (int i = 0; i < pillarSpots.Length; i++)
        {
            var pillar = new SceneObject
            {
                Mesh = pillarMesh,
                Position = new Vector3(pillarSpots[i].X, 3.75f, pillarSpots[i].Y),
                Albedo = new Vector3(0.52f, 0.50f, 0.47f),
                Specular = 0.2f,
                Shininess = 24f,
            };
            scene.Objects.Add(pillar);
            pillars[i] = pillar;
        }

        var orbiters = new SceneObject[Rainbow.Length];
        for (int i = 0; i < Rainbow.Length; i++)
        {
            var cube = new SceneObject
            {
                Mesh = cubeMesh,
                Albedo = Rainbow[i],
                Specular = 0.5f,
                Shininess = 64f,
            };
            scene.Objects.Add(cube);
            orbiters[i] = cube;
        }

        var floaters = new SceneObject[6];
        for (int i = 0; i < floaters.Length; i++)
        {
            var ball = new SceneObject
            {
                Mesh = sphereMesh,
                Scale = new Vector3(0.42f),
                Albedo = Rainbow[(i * 3 + 2) % Rainbow.Length],
                Specular = 0.7f,
                Shininess = 80f,
            };
            scene.Objects.Add(ball);
            floaters[i] = ball;
        }

        scene.Objects.Add(new SceneObject
        {
            Mesh = sphereMesh,
            Position = new Vector3(-9f, 1.7f, 6.2f),
            Scale = new Vector3(1.7f),
            Albedo = new Vector3(0.52f, 0.58f, 0.66f),
            Specular = 0.9f,
            Shininess = 120f,
        });

        scene.Objects.Add(new SceneObject
        {
            Mesh = sphereMesh,
            Position = new Vector3(8.6f, 1.7f, -5.4f),
            Scale = new Vector3(1.7f),
            Albedo = new Vector3(0.62f, 0.50f, 0.42f),
            Specular = 0.9f,
            Shininess = 120f,
        });

        scene.Objects.Add(new SceneObject
        {
            Mesh = sphereMesh,
            Position = new Vector3(5.2f, 1.55f, 8.2f),
            Scale = new Vector3(1.25f),
            Albedo = new Vector3(0.86f, 0.94f, 1.0f),
            Transmission = 1f,
            Ior = 1.45f,
            Roughness = 0.02f,
            CastShadow = false,
        });

        scene.Objects.Add(new SceneObject
        {
            Mesh = sphereMesh,
            Position = new Vector3(-5.2f, 1.55f, 8.2f),
            Scale = new Vector3(1.25f),
            Albedo = new Vector3(0.94f, 0.94f, 0.97f),
            Metallic = 1f,
            Roughness = 0.03f,
            CastShadow = false,
        });

        return new DemoScene(scene, core, coreRing, topTorus, orbiters, floaters);
    }

    public void Update(float time)
    {
        float bob = MathF.Sin(time * 1.3f);
        _core.Position = new Vector3(0f, 2.45f + bob * 0.2f, 0f);
        _core.Rotation = Quaternion.CreateFromYawPitchRoll(time * 0.6f, time * 0.25f, 0f);

        _coreRing.Position = _core.Position;
        _coreRing.Rotation = Quaternion.CreateFromYawPitchRoll(0f, time * 0.9f, time * 0.35f);

        _topTorus.Position = new Vector3(0f, 5.7f + MathF.Sin(time * 0.8f) * 0.25f, 0f);
        _topTorus.Rotation = Quaternion.CreateFromYawPitchRoll(time * 0.45f, time * 0.7f, 0f);

        for (int i = 0; i < _orbiters.Length; i++)
        {
            float angle = time * 0.28f + i * MathF.Tau / _orbiters.Length;
            SceneObject orbiter = _orbiters[i];
            orbiter.Position = new Vector3(
                MathF.Cos(angle) * 7.4f,
                1.6f + MathF.Sin(time * 1.2f + i) * 0.28f,
                MathF.Sin(angle) * 7.4f);
            orbiter.Rotation = Quaternion.CreateFromYawPitchRoll(time * 1.1f + i, time * 0.65f + i * 0.4f, 0f);
        }

        for (int i = 0; i < _floaters.Length; i++)
        {
            float angle = -time * 0.35f + i * MathF.Tau / _floaters.Length;
            SceneObject floater = _floaters[i];
            floater.Position = new Vector3(
                MathF.Cos(angle) * 5.6f,
                1.0f + MathF.Sin(time * 1.7f + i * 0.8f) * 0.35f,
                MathF.Sin(angle) * 5.6f);
        }
    }

    public void Dispose() => Scene.Dispose();
}
