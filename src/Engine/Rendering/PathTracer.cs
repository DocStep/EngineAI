using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine;

/// <summary>
/// Fragment-shader path tracer. Traces the real scene meshes through a two-level BVH
/// (per-instance bounds + per-mesh BVH), with diffuse GI, glossy metals, glass and
/// next-event estimation for the sun. Accumulates a linear HDR buffer that is tone mapped
/// into the default framebuffer.
/// </summary>
internal sealed class PathTracer : IDisposable
{
    private const int MaxInstances = 64;
    private const int NodeFloats = 12;
    private const int TriangleFloats = 24;

    private readonly GL _gl;
    private readonly Shader _traceShader;
    private readonly Shader _resolveShader;
    private readonly Shader _denoiseShader;
    private readonly uint _fullscreenVao;

    private readonly Dictionary<Mesh, MeshEntry> _meshEntries = [];
    private readonly List<Instance> _instances = [];
    private bool _geometryReady;

    private uint _nodeBuffer;
    private uint _nodeTexture;
    private uint _triangleBuffer;
    private uint _triangleTexture;

    private uint _hdrFbo;
    private uint _hdrTexture;
    private uint _denoiseFbo;
    private uint _denoiseTexture;
    private uint _denoiseTempFbo;
    private uint _denoiseTempTexture;
    private int _hdrWidth;
    private int _hdrHeight;

    private float _frame;
    private bool _disposed;

    private readonly record struct MeshEntry(MeshBvh Bvh, int NodeStart, int TriangleStart);
    private readonly record struct Instance(SceneObject Object, MeshEntry Entry);

    public bool Enabled { get; set; }
    public float RenderScale { get; set; } = 0.5f;
    public int SamplesPerPixel { get; set; } = 2;
    public float Exposure { get; set; } = 1.2f;
    public bool Denoise { get; set; } = true;
    public int DenoisePasses { get; set; } = 3;
    public float DenoiseEdgeStrength { get; set; } = 4f;

    public Vector3 SunDirection { get; set; } = Vector3.Normalize(new Vector3(0.42f, -0.80f, 0.34f));
    public Vector3 SunColor { get; set; } = new(1.05f, 0.95f, 0.82f);
    public Vector3 ZenithColor { get; set; } = new(0.045f, 0.085f, 0.20f);
    public Vector3 HorizonColor { get; set; } = new(0.30f, 0.37f, 0.50f);

    public PathTracer(GL gl)
    {
        _gl = gl;
        _traceShader = new Shader(gl, ShaderSources.RayTraceVertex, ShaderSources.RayTraceFragment, "path-trace");
        _resolveShader = new Shader(gl, ShaderSources.RayTraceVertex, ShaderSources.ResolveFragment, "resolve");
        _denoiseShader = new Shader(gl, ShaderSources.RayTraceVertex, ShaderSources.DenoiseFragment, "denoise");
        _fullscreenVao = gl.GenVertexArray();
    }

    public void Render(Scene scene, FlyCamera camera, int width, int height)
    {
        EnsureGeometry(scene);
        EnsureTargets(width, height);

        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        _frame += 1f;

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _hdrFbo);
        _gl.Viewport(0, 0, (uint)_hdrWidth, (uint)_hdrHeight);
        _gl.ClearColor(0f, 0f, 0f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit);
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);
        _gl.Disable(EnableCap.Blend);

        Vector3 forward = camera.Forward;
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));

        Shader shader = _traceShader;
        shader.Use();
        shader.Set("uCameraPosition", camera.Position);
        shader.Set("uForward", forward);
        shader.Set("uRight", right);
        shader.Set("uUp", up);
        shader.Set("uTanHalfFov", MathF.Tan(camera.FovYDegrees * MathUtil.Deg2Rad * 0.5f));
        shader.Set("uAspect", _hdrWidth / (float)_hdrHeight);
        shader.Set("uResolution", new Vector2(_hdrWidth, _hdrHeight));
        shader.Set("uFrame", _frame);
        shader.Set("uSamples", Math.Clamp(SamplesPerPixel, 1, 8));
        shader.Set("uSunDirection", SunDirection);
        shader.Set("uSunColor", SunColor * 2.5f);
        shader.Set("uZenithColor", ZenithColor);
        shader.Set("uHorizonColor", HorizonColor);

        UploadInstances(shader);

        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.TextureBuffer, _nodeTexture);
        _gl.ActiveTexture(TextureUnit.Texture1);
        _gl.BindTexture(TextureTarget.TextureBuffer, _triangleTexture);
        shader.Set("uNodes", 0);
        shader.Set("uTriangles", 1);

        _gl.BindVertexArray(_fullscreenVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);

        uint colorSource = _hdrTexture;
        if (Denoise)
        {
            _gl.Disable(EnableCap.DepthTest);
            _gl.Disable(EnableCap.Blend);
            _gl.Viewport(0, 0, (uint)_hdrWidth, (uint)_hdrHeight);

            _denoiseShader.Use();
            _denoiseShader.Set("uColor", 0);
            _denoiseShader.Set("uTexelSize", new Vector2(1f / _hdrWidth, 1f / _hdrHeight));
            _denoiseShader.Set("uEdgeStrength", DenoiseEdgeStrength);
            _gl.ActiveTexture(TextureUnit.Texture0);
            _gl.BindVertexArray(_fullscreenVao);

            // Ping-pong between the two denoise targets, doubling the step each
            // pass so the effective filter radius grows quickly.
            uint source = _hdrTexture;
            uint destination = _denoiseTexture;
            uint destinationFbo = _denoiseFbo;
            int step = 1;
            int passes = Math.Clamp(DenoisePasses, 1, 5);
            for (int pass = 0; pass < passes; pass++)
            {
                _gl.BindFramebuffer(FramebufferTarget.Framebuffer, destinationFbo);
                _gl.BindTexture(TextureTarget.Texture2D, source);
                _denoiseShader.Set("uStep", (float)step);
                _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);

                source = destination;
                if (destination == _denoiseTexture)
                {
                    destination = _denoiseTempTexture;
                    destinationFbo = _denoiseTempFbo;
                }
                else
                {
                    destination = _denoiseTexture;
                    destinationFbo = _denoiseFbo;
                }
                step *= 2;
            }

            _gl.BindVertexArray(0);
            colorSource = source;
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.ClearColor(0.05f, 0.08f, 0.14f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit);

        _resolveShader.Use();
        _resolveShader.Set("uExposure", Exposure);
        _resolveShader.Set("uColor", 0);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, colorSource);
        _gl.BindVertexArray(_fullscreenVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);

        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);
    }

    private void EnsureGeometry(Scene scene)
    {
        if (_geometryReady) return;

        var nodeData = new List<float>();
        var triangleData = new List<float>();
        _instances.Clear();

        foreach (SceneObject obj in scene.Objects)
        {
            if (obj.Mesh is not { } mesh) continue;

            if (!_meshEntries.TryGetValue(mesh, out MeshEntry entry))
            {
                MeshBvh bvh = MeshBvhBuilder.Build(mesh.Data);
                entry = new MeshEntry(bvh, nodeData.Count / 4, triangleData.Count / 4);
                nodeData.AddRange(bvh.Nodes);
                triangleData.AddRange(bvh.Triangles);
                _meshEntries.Add(mesh, entry);
            }

            _instances.Add(new Instance(obj, entry));
        }

        UploadBufferTexture(nodeData.ToArray(), ref _nodeBuffer, ref _nodeTexture);
        UploadBufferTexture(triangleData.ToArray(), ref _triangleBuffer, ref _triangleTexture);
        _geometryReady = true;
    }

    private unsafe void UploadBufferTexture(float[] data, ref uint buffer, ref uint texture)
    {
        if (buffer != 0) _gl.DeleteBuffer(buffer);
        if (texture != 0) _gl.DeleteTexture(texture);

        buffer = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.TextureBuffer, buffer);
        fixed (float* pointer = data)
        {
            _gl.BufferData(
                BufferTargetARB.TextureBuffer,
                (nuint)(data.Length * sizeof(float)),
                pointer,
                BufferUsageARB.StaticDraw);
        }

        texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.TextureBuffer, texture);
        _gl.TexBuffer((GLEnum)TextureTarget.TextureBuffer, (GLEnum)InternalFormat.Rgba32f, buffer);
        _gl.BindTexture(TextureTarget.TextureBuffer, 0);
        _gl.BindBuffer(BufferTargetARB.TextureBuffer, 0);
    }

    private void UploadInstances(Shader shader)
    {
        int count = Math.Min(_instances.Count, MaxInstances);
        shader.Set("uInstanceCount", count);

        for (int i = 0; i < count; i++)
        {
            SceneObject obj = _instances[i].Object;
            MeshEntry entry = _instances[i].Entry;

            Matrix4x4 transform = obj.Transform;
            if (!Matrix4x4.Invert(transform, out Matrix4x4 inverse))
            {
                inverse = Matrix4x4.Identity;
            }

            Matrix4x4 normalMatrix = Matrix4x4.Transpose(inverse);
            TransformBounds(entry.Bvh.Min, entry.Bvh.Max, transform, out Vector3 boundsMin, out Vector3 boundsMax);

            shader.Set($"uInstInv[{i}]", inverse);
            shader.Set($"uInstNormal[{i}]", normalMatrix);
            shader.Set($"uInstBoundsMin[{i}]", new Vector4(boundsMin, 0f));
            shader.Set($"uInstBoundsMax[{i}]", new Vector4(boundsMax, obj.Pattern));
            shader.Set($"uInstAlbedo[{i}]", obj.Albedo);
            shader.Set($"uInstMaterial[{i}]", new Vector4(obj.Roughness, obj.Metallic, obj.Transmission, obj.Ior));
            shader.Set($"uInstEmissive[{i}]", obj.Emissive);
            shader.Set($"uInstNodeStart[{i}]", entry.NodeStart);
            shader.Set($"uInstTriStart[{i}]", entry.TriangleStart);
        }
    }

    private static void TransformBounds(Vector3 min, Vector3 max, in Matrix4x4 transform,
                                        out Vector3 worldMin, out Vector3 worldMax)
    {
        Vector3 center = (min + max) * 0.5f;
        Vector3 extents = (max - min) * 0.5f;
        Vector3 worldCenter = Vector3.Transform(center, transform);
        Vector3 worldExtents = new(
            MathF.Abs(transform.M11) * extents.X + MathF.Abs(transform.M21) * extents.Y + MathF.Abs(transform.M31) * extents.Z,
            MathF.Abs(transform.M12) * extents.X + MathF.Abs(transform.M22) * extents.Y + MathF.Abs(transform.M32) * extents.Z,
            MathF.Abs(transform.M13) * extents.X + MathF.Abs(transform.M23) * extents.Y + MathF.Abs(transform.M33) * extents.Z);
        worldMin = worldCenter - worldExtents;
        worldMax = worldCenter + worldExtents;
    }

    private void EnsureTargets(int width, int height)
    {
        int targetWidth = Math.Max(1, (int)(width * RenderScale));
        int targetHeight = Math.Max(1, (int)(height * RenderScale));
        if (_hdrTexture != 0 && targetWidth == _hdrWidth && targetHeight == _hdrHeight) return;

        if (_hdrTexture != 0) _gl.DeleteTexture(_hdrTexture);
        if (_hdrFbo != 0) _gl.DeleteFramebuffer(_hdrFbo);
        if (_denoiseTexture != 0) _gl.DeleteTexture(_denoiseTexture);
        if (_denoiseFbo != 0) _gl.DeleteFramebuffer(_denoiseFbo);
        if (_denoiseTempTexture != 0) _gl.DeleteTexture(_denoiseTempTexture);
        if (_denoiseTempFbo != 0) _gl.DeleteFramebuffer(_denoiseTempFbo);

        _hdrWidth = targetWidth;
        _hdrHeight = targetHeight;

        (_hdrTexture, _hdrFbo) = CreateColorTarget(_hdrWidth, _hdrHeight);
        (_denoiseTexture, _denoiseFbo) = CreateColorTarget(_hdrWidth, _hdrHeight);
        (_denoiseTempTexture, _denoiseTempFbo) = CreateColorTarget(_hdrWidth, _hdrHeight);
    }

    private unsafe (uint Texture, uint Fbo) CreateColorTarget(int width, int height)
    {
        uint texture = _gl.GenTexture();
        _gl.BindTexture(TextureTarget.Texture2D, texture);
        _gl.TexImage2D(
            TextureTarget.Texture2D,
            0,
            InternalFormat.Rgba16f,
            (uint)width,
            (uint)height,
            0,
            PixelFormat.Rgba,
            PixelType.Float,
            null);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (float)(int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (float)(int)GLEnum.Linear);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (float)(int)GLEnum.ClampToEdge);
        _gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (float)(int)GLEnum.ClampToEdge);

        uint fbo = _gl.GenFramebuffer();
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, fbo);
        _gl.FramebufferTexture2D(
            FramebufferTarget.Framebuffer,
            FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D,
            texture,
            0);
        _gl.DrawBuffer(DrawBufferMode.ColorAttachment0);

        GLEnum status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete)
        {
            throw new InvalidOperationException($"Path tracer framebuffer incomplete: {status}");
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.BindTexture(TextureTarget.Texture2D, 0);
        return (texture, fbo);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _traceShader.Dispose();
        _resolveShader.Dispose();
        _denoiseShader.Dispose();
        _gl.DeleteVertexArray(_fullscreenVao);

        if (_nodeBuffer != 0) _gl.DeleteBuffer(_nodeBuffer);
        if (_nodeTexture != 0) _gl.DeleteTexture(_nodeTexture);
        if (_triangleBuffer != 0) _gl.DeleteBuffer(_triangleBuffer);
        if (_triangleTexture != 0) _gl.DeleteTexture(_triangleTexture);
        if (_hdrFbo != 0) _gl.DeleteFramebuffer(_hdrFbo);
        if (_hdrTexture != 0) _gl.DeleteTexture(_hdrTexture);
        if (_denoiseFbo != 0) _gl.DeleteFramebuffer(_denoiseFbo);
        if (_denoiseTexture != 0) _gl.DeleteTexture(_denoiseTexture);
        if (_denoiseTempFbo != 0) _gl.DeleteFramebuffer(_denoiseTempFbo);
        if (_denoiseTempTexture != 0) _gl.DeleteTexture(_denoiseTempTexture);
    }
}
