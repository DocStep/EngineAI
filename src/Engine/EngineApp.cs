using System.Numerics;
using System.Text;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;

namespace Engine;

public static class EngineApp
{
    /// <param name="capturePath">When set, a frame is captured to this path and the window closes.</param>
    /// <param name="rayTracedCapture">Use the path tracer instead of the forward renderer for the capture.</param>
    public static void Run(string? capturePath = null, bool rayTracedCapture = true)
    {
        Console.WriteLine($"capturePath={capturePath ?? "(none)"} rayTracedCapture={rayTracedCapture}");
        WindowOptions options = WindowOptions.Default;
        options.Size = new Vector2D<int>(1440, 810);
        options.Title = "Engine";
        options.VSync = false;
        options.Samples = 4;
        options.PreferredDepthBufferBits = 24;
        options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.Default, new APIVersion(3, 3));

        IWindow window = Window.Create(options);
        var camera = new FlyCamera();

        Renderer? renderer = null;
        InputState? input = null;
        DemoScene? demo = null;
        GL? captureGl = null;
        int captureFrames = 0;
        float time = 0f;

        window.Load += () =>
        {
            GL gl = window.CreateOpenGL();
            captureGl = gl;
            renderer = new Renderer(gl);
            if (capturePath is not null && rayTracedCapture) renderer.RayTracing = true;
            input = new InputState(window);
            demo = DemoScene.Build(gl);

            input.KeyPressed += key =>
            {
                switch (key)
                {
                    case Key.Escape:
                        window.Close();
                        break;
                    case Key.Tab:
                        input.SetCapture(!input.MouseCaptured);
                        break;
                    case Key.R:
                        camera.Reset();
                        break;
                    case Key.F:
                        renderer.Wireframe = !renderer.Wireframe;
                        break;
                    case Key.L:
                        renderer.ShadowsEnabled = !renderer.ShadowsEnabled;
                        break;
                    case Key.T:
                        renderer.RayTracing = !renderer.RayTracing;
                        break;
                    case Key.LeftBracket:
                        renderer.RayTracingResolutionScale *= 0.8f;
                        break;
                    case Key.RightBracket:
                        renderer.RayTracingResolutionScale *= 1.25f;
                        break;
                    case Key.N:
                        renderer.RayTracingDenoise = !renderer.RayTracingDenoise;
                        break;
                }
            };

            Console.WriteLine($"""
                Engine running: {gl.GetStringS(StringName.Version)} on {gl.GetStringS(StringName.Renderer)}

                  WASD        move
                  E / Q       up / down  (Space / Left Ctrl also work)
                  Shift       boost speed (4x)
                  Mouse       look
                  Wheel       adjust move speed
                  Tab         release / capture mouse
                  R           reset camera
                  F           wireframe
                  L           shadows
                  T           ray tracing
                  [ / ]       ray tracing resolution
                  N           ray tracing denoise
                  Esc         quit
                """);
        };

        window.Update += delta =>
        {
            if (input is null || demo is null) return;
            float dt = (float)delta;
            time += dt;

            if (input.MouseCaptured) camera.Look(input.MouseDelta);

            if (input.ScrollDelta != 0f)
            {
                camera.MoveSpeed = Math.Clamp(camera.MoveSpeed * MathF.Pow(1.15f, input.ScrollDelta), 1f, 150f);
            }

            var axes = new Vector2(
                (input.IsDown(Key.D) ? 1f : 0f) - (input.IsDown(Key.A) ? 1f : 0f),
                (input.IsDown(Key.W) ? 1f : 0f) - (input.IsDown(Key.S) ? 1f : 0f));

            bool down = input.IsDown(Key.Q) || input.IsDown(Key.ControlLeft);
            bool up = input.IsDown(Key.E) || input.IsDown(Key.Space);
            bool boost = input.IsDown(Key.ShiftLeft);

            camera.Update(dt, axes, down, up, boost);
            demo.Update(time);
            input.EndFrame();
        };

        double fpsAccumulator = 0;
        int fpsFrames = 0;

        window.Render += delta =>
        {
            if (renderer is null || demo is null) return;
            Vector2D<int> framebuffer = window.FramebufferSize;
            Console.WriteLine($"render frame {captureFrames} rt={renderer.RayTracing} t={Environment.TickCount64}");
            try
            {
                renderer.Render(demo.Scene, camera, framebuffer.X, framebuffer.Y);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"render failed: {ex}");
                window.Close();
                return;
            }

            if (capturePath is not null && captureGl is not null && ++captureFrames == 5)
            {
                Console.WriteLine("capturing frame");
                try
                {
                    CaptureFrame(captureGl, framebuffer.X, framebuffer.Y, capturePath);
                    Console.WriteLine("capture written");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"capture failed: {ex}");
                }
                window.Close();
            }

            fpsAccumulator += delta;
            fpsFrames++;
            if (fpsAccumulator >= 0.25)
            {
                double fps = fpsFrames / fpsAccumulator;
                Vector3 p = camera.Position;
                window.Title = $"Engine - {fps:0} fps | {p.X:0.0} {p.Y:0.0} {p.Z:0.0} | speed {camera.MoveSpeed:0.0}"
                    + $" | shadows {(renderer.ShadowsEnabled ? "on" : "off")}"
                    + (renderer.RayTracing ? $" | ray tracing {renderer.RayTracingResolutionScale:0.00}x{(renderer.RayTracingDenoise ? " + denoise" : "")}" : "");
                fpsAccumulator = 0;
                fpsFrames = 0;
            }
        };

        // GPU resources must be released while the GL context is still current,
        // which is true during Closing but no longer true after Run returns.
        window.Closing += () =>
        {
            window.GLContext?.MakeCurrent();
            demo?.Dispose();
            demo = null;
            renderer?.Dispose();
            renderer = null;
            input?.Dispose();
            input = null;
        };

        window.Run();
        window.Dispose();
    }

    private static unsafe void CaptureFrame(GL gl, int width, int height, string path)
    {
        byte[] pixels = new byte[width * height * 3];
        fixed (byte* pointer = pixels)
        {
            gl.PixelStore(PixelStoreParameter.PackAlignment, 1);
            gl.ReadPixels(0, 0, (uint)width, (uint)height, (GLEnum)PixelFormat.Rgb, (GLEnum)PixelType.UnsignedByte, pointer);
        }

        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n"));
        for (int y = height - 1; y >= 0; y--)
        {
            writer.Write(pixels, y * width * 3, width * 3);
        }
    }
}
