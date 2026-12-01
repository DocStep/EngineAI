# Engine

A small real-time 3D engine written in C# / .NET on top of OpenGL 3.3 (Silk.NET),
with a first-person fly camera and a demo scene to fly around in.

## Requirements

- .NET 11 SDK
- A GPU/driver exposing an OpenGL 3.3 core profile (Windows, macOS or Linux)

The NuGet packages (Silk.NET 2.23) are restored from the local NuGet cache; no
network access is needed once they are present.

## Run

Open `Engine.sln` in Visual Studio (set `Engine` as the startup project), or run from the command line:

```powershell
dotnet run --project src/Engine/Engine.csproj
```

Release build:

```powershell
dotnet run -c Release --project src/Engine/Engine.csproj
```

## Frame capture

Passing a path as the first argument renders a few frames, writes that frame as a
binary PPM and exits. By default the capture uses the path tracer; append `raster`
to capture the forward-rendered view instead.

```powershell
# ray-traced capture (default)
dotnet run -c Release --project src/Engine/Engine.csproj -- capture.ppm
# forward-rendered capture
dotnet run -c Release --project src/Engine/Engine.csproj -- capture.ppm raster
```

## Controls

| Input                                | Action                                    |
| ------------------------------------ | ----------------------------------------- |
| `W` `A` `S` `D`                      | Move forward / left / back / right        |
| `E` / `Q` (or `Space` / `Left Ctrl`) | Move up / down                            |
| `Shift`                              | Boost speed (4x)                          |
| Mouse                                | Look around (captured cursor)             |
| Mouse wheel                          | Adjust base move speed                    |
| `Tab`                                | Release / recapture the mouse             |
| `R`                                  | Reset camera                              |
| `F`                                  | Toggle wireframe                          |
| `L`                                  | Toggle shadows                            |
| `T`                                  | Toggle simple ray-traced view             |
| `[` / `]`                            | Decrease / increase ray-traced resolution |
| `N`                                  | Toggle ray-traced denoise                 |
| `Esc`                                | Quit                                      |

## Layout

| Path                                 | Contents                                       |
| ------------------------------------ | ---------------------------------------------- |
| `src/Engine/Program.cs`              | Entry point                                    |
| `src/Engine/EngineApp.cs`            | Window, main loop, camera/input wiring         |
| `src/Engine/Core/FlyCamera.cs`       | Fly camera (yaw/pitch look, smoothed movement) |
| `src/Engine/Core/InputState.cs`      | Keyboard/mouse polling and cursor capture      |
| `src/Engine/Core/MathUtil.cs`        | OpenGL-style projection/ortho and TRS helpers  |
| `src/Engine/Rendering/Renderer.cs`   | Shadow pass, sky, forward shading pass         |
| `src/Engine/Rendering/Shader.cs`     | GLSL program wrapper with cached uniforms      |
| `src/Engine/Rendering/Mesh.cs`       | VAO/VBO/EBO mesh                               |
| `src/Engine/Rendering/Primitives.cs` | Plane, box, sphere, torus, cylinder generators |
| `src/Engine/World/Scene.cs`          | Scene object list and ownership of meshes      |
| `src/Engine/World/DemoScene.cs`      | Demo scene construction and animation          |

## Rendering features

- Deferred-free forward renderer with directional light, hemisphere ambient, Blinn-Phong specular
- 2048x2048 shadow map with 3x3 PCF and polygon-offset bias
- Procedural sky with sun disk, matched distance fog
- Checkered ground with distance-faded grid lines
- 4x MSAA, gamma-corrected output, back-face culling
- Optional simple ray tracer (fragment shader) with sphere/plane intersections and hard shadows
- Adjustable ray-traced resolution scale (0.1x - 2.0x of the window, default 0.5x)
- Multi-pass à-trous wavelet denoise for the ray-traced image (toggle with `N`)
