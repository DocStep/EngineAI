using System.Numerics;
using Silk.NET.OpenGL;

namespace Engine;

/// <summary>Forward renderer: shadow map pass, procedural sky, directional light with fog.</summary>
public sealed class Renderer : IDisposable
{
    private const int ShadowSize = 2048;

    private readonly GL _gl;
    private readonly Shader _sceneShader;
    private readonly Shader _skyShader;
    private readonly Shader _depthShader;
    private readonly PathTracer _pathTracer;
    private readonly uint _skyVao;
    private readonly uint _shadowFbo;
    private readonly uint _shadowTexture;

    private Matrix4x4 _lightViewProjection;
    private bool _disposed;

    public bool ShadowsEnabled { get; set; } = true;
    public bool Wireframe { get; set; }
    public bool RayTracing
    {
        get => _pathTracer.Enabled;
        set => _pathTracer.Enabled = value;
    }

    /// <summary>Ray-traced image resolution as a fraction of the window (0.1 - 2.0).</summary>
    public float RayTracingResolutionScale
    {
        get => _pathTracer.RenderScale;
        set => _pathTracer.RenderScale = Math.Clamp(value, 0.1f, 2f);
    }

    /// <summary>Multi-pass à-trous wavelet denoise applied to the ray-traced image.</summary>
    public bool RayTracingDenoise
    {
        get => _pathTracer.Denoise;
        set => _pathTracer.Denoise = value;
    }

    public float FogDensity { get; set; } = 0.0105f;

    public Vector3 SunDirection { get; } = Vector3.Normalize(new Vector3(0.42f, -0.80f, 0.34f));
    public Vector3 SunColor { get; } = new(1.05f, 0.95f, 0.82f);
    public Vector3 ZenithColor { get; } = new(0.045f, 0.085f, 0.20f);
    public Vector3 HorizonColor { get; } = new(0.30f, 0.37f, 0.50f);
    public Vector3 AmbientSky { get; } = new(0.30f, 0.38f, 0.52f);
    public Vector3 AmbientGround { get; } = new(0.11f, 0.10f, 0.09f);

    public unsafe Renderer(GL gl)
    {
        _gl = gl;
        _sceneShader = new Shader(gl, ShaderSources.SceneVertex, ShaderSources.SceneFragment, "scene");
        _skyShader = new Shader(gl, ShaderSources.SkyVertex, ShaderSources.SkyFragment, "sky");
        _depthShader = new Shader(gl, ShaderSources.DepthVertex, ShaderSources.DepthFragment, "depth");
        _pathTracer = new PathTracer(gl);

        _skyVao = gl.GenVertexArray();

        _shadowTexture = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _shadowTexture);
        gl.TexImage2D(
            TextureTarget.Texture2D,
            0,
            InternalFormat.DepthComponent32f,
            ShadowSize,
            ShadowSize,
            0,
            PixelFormat.DepthComponent,
            PixelType.Float,
            null);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (float)(int)GLEnum.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (float)(int)GLEnum.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS, (float)(int)GLEnum.ClampToBorder);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT, (float)(int)GLEnum.ClampToBorder);

        float[] border = [1f, 1f, 1f, 1f];
        fixed (float* borderColor = border)
        {
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureBorderColor, borderColor);
        }

        _shadowFbo = gl.GenFramebuffer();
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowFbo);
        gl.FramebufferTexture2D(
            FramebufferTarget.Framebuffer,
            FramebufferAttachment.DepthAttachment,
            TextureTarget.Texture2D,
            _shadowTexture,
            0);
        gl.DrawBuffer(DrawBufferMode.None);
        gl.ReadBuffer(ReadBufferMode.None);

        GLEnum status = gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
        if (status != GLEnum.FramebufferComplete)
        {
            throw new InvalidOperationException($"Shadow framebuffer incomplete: {status}");
        }

        gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        gl.BindTexture(TextureTarget.Texture2D, 0);

        gl.Enable(EnableCap.DepthTest);
        gl.DepthFunc(DepthFunction.Less);
        gl.Enable(EnableCap.CullFace);
        gl.CullFace(TriangleFace.Back);
        gl.Enable(EnableCap.Multisample);
    }

    public void Render(Scene scene, FlyCamera camera, int width, int height)
    {
        width = Math.Max(width, 1);
        height = Math.Max(height, 1);
        float aspect = width / (float)height;

        if (RayTracing)
        {
            _pathTracer.SunDirection = SunDirection;
            _pathTracer.SunColor = SunColor;
            _pathTracer.ZenithColor = ZenithColor;
            _pathTracer.HorizonColor = HorizonColor;
            _pathTracer.Render(scene, camera, width, height);
            return;
        }

        Matrix4x4 viewProjection = camera.View * camera.Projection(aspect);
        UpdateLightMatrix(scene);

        if (ShadowsEnabled) RenderShadowPass(scene);

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.ClearColor(0.05f, 0.08f, 0.14f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        DrawSky(camera, aspect);

        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthFunc(DepthFunction.Less);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Back);

        Shader shader = _sceneShader;
        shader.Use();
        shader.Set("uViewProjection", viewProjection);
        shader.Set("uLightViewProjection", _lightViewProjection);
        shader.Set("uCameraPosition", camera.Position);
        shader.Set("uLightDirection", SunDirection);
        shader.Set("uLightColor", SunColor);
        shader.Set("uAmbientSky", AmbientSky);
        shader.Set("uAmbientGround", AmbientGround);
        shader.Set("uFogColor", HorizonColor);
        shader.Set("uFogDensity", FogDensity);
        shader.Set("uShadowTexel", 1f / ShadowSize);
        shader.Set("uShadowsEnabled", ShadowsEnabled ? 1 : 0);
        shader.Set("uShadowMap", 0);

        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2D, _shadowTexture);

        if (Wireframe) _gl.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Line);

        foreach (SceneObject obj in scene.Objects)
        {
            if (obj.Mesh is null) continue;
            shader.Set("uModel", obj.Transform);
            shader.Set("uAlbedo", obj.Albedo);
            shader.Set("uSpecular", obj.Specular);
            shader.Set("uShininess", obj.Shininess);
            shader.Set("uEmissive", obj.Emissive);
            shader.Set("uPattern", obj.Pattern);
            obj.Mesh.Draw();
        }

        if (Wireframe) _gl.PolygonMode(TriangleFace.FrontAndBack, PolygonMode.Fill);
    }

    private void UpdateLightMatrix(Scene scene)
    {
        Vector3 eye = scene.ShadowCenter - SunDirection * 90f;
        Matrix4x4 lightView = Matrix4x4.CreateLookAt(eye, scene.ShadowCenter, Vector3.UnitY);
        Matrix4x4 lightProjection = MathUtil.OrthographicGl(
            -scene.ShadowRadius,
            scene.ShadowRadius,
            -scene.ShadowRadius,
            scene.ShadowRadius,
            1f,
            240f);
        _lightViewProjection = lightView * lightProjection;
    }

    private void RenderShadowPass(Scene scene)
    {
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _shadowFbo);
        _gl.Viewport(0, 0, ShadowSize, ShadowSize);
        _gl.Clear(ClearBufferMask.DepthBufferBit);
        _gl.Enable(EnableCap.DepthTest);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.CullFace);
        _gl.CullFace(TriangleFace.Front);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(2.5f, 6f);

        _depthShader.Use();
        _depthShader.Set("uLightViewProjection", _lightViewProjection);
        foreach (SceneObject obj in scene.Objects)
        {
            if (obj.Mesh is null || !obj.CastShadow) continue;
            _depthShader.Set("uModel", obj.Transform);
            obj.Mesh.Draw();
        }

        _gl.Disable(EnableCap.PolygonOffsetFill);
        _gl.CullFace(TriangleFace.Back);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
    }

    private void DrawSky(FlyCamera camera, float aspect)
    {
        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.CullFace);

        Vector3 forward = camera.Forward;
        Vector3 right = camera.Right;
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));

        _skyShader.Use();
        _skyShader.Set("uForward", forward);
        _skyShader.Set("uRight", right);
        _skyShader.Set("uUp", up);
        _skyShader.Set("uTanHalfFov", MathF.Tan(camera.FovYDegrees * MathUtil.Deg2Rad * 0.5f));
        _skyShader.Set("uAspect", aspect);
        _skyShader.Set("uSunDirection", SunDirection);
        _skyShader.Set("uZenithColor", ZenithColor);
        _skyShader.Set("uHorizonColor", HorizonColor);
        _skyShader.Set("uSunColor", SunColor);

        _gl.BindVertexArray(_skyVao);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        _gl.BindVertexArray(0);

        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _sceneShader.Dispose();
        _skyShader.Dispose();
        _depthShader.Dispose();
        _pathTracer.Dispose();
        _gl.DeleteVertexArray(_skyVao);
        _gl.DeleteFramebuffer(_shadowFbo);
        _gl.DeleteTexture(_shadowTexture);
    }
}
