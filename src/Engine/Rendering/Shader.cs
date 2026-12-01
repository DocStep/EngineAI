using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;

namespace Engine;

/// <summary>Compiled GLSL program with a cached uniform location table.</summary>
public sealed class Shader : IDisposable
{
    private readonly GL _gl;
    private readonly Dictionary<string, int> _locations = new(StringComparer.Ordinal);

    public uint Handle { get; }

    public Shader(GL gl, string vertexSource, string fragmentSource, string name = "shader")
    {
        _gl = gl;
        uint vertex = Compile(ShaderType.VertexShader, vertexSource, name);
        uint fragment;
        try
        {
            fragment = Compile(ShaderType.FragmentShader, fragmentSource, name);
        }
        catch
        {
            _gl.DeleteShader(vertex);
            throw;
        }

        Handle = _gl.CreateProgram();
        _gl.AttachShader(Handle, vertex);
        _gl.AttachShader(Handle, fragment);
        _gl.LinkProgram(Handle);
        _gl.GetProgram(Handle, ProgramPropertyARB.LinkStatus, out int linked);
        if (linked == 0)
        {
            string log = _gl.GetProgramInfoLog(Handle);
            throw new InvalidOperationException($"[{name}] link failed:\n{log}");
        }

        _gl.DetachShader(Handle, vertex);
        _gl.DetachShader(Handle, fragment);
        _gl.DeleteShader(vertex);
        _gl.DeleteShader(fragment);
    }

    private uint Compile(ShaderType type, string source, string name)
    {
        uint id = _gl.CreateShader(type);
        _gl.ShaderSource(id, source);
        _gl.CompileShader(id);
        _gl.GetShader(id, ShaderParameterName.CompileStatus, out int ok);
        if (ok == 0)
        {
            string log = _gl.GetShaderInfoLog(id);
            _gl.DeleteShader(id);
            throw new InvalidOperationException($"[{name}] {type} compile failed:\n{log}");
        }
        return id;
    }

    public void Use() => _gl.UseProgram(Handle);

    private int Location(string name)
    {
        if (_locations.TryGetValue(name, out int location)) return location;
        location = _gl.GetUniformLocation(Handle, name);
        if (location < 0) Console.WriteLine($"[warn] uniform not found: {name}");
        _locations[name] = location;
        return location;
    }

    public void Set(string name, int value) => _gl.Uniform1(Location(name), value);
    public void Set(string name, float value) => _gl.Uniform1(Location(name), value);
    public void Set(string name, Vector2 value) => _gl.Uniform2(Location(name), value.X, value.Y);
    public void Set(string name, Vector3 value) => _gl.Uniform3(Location(name), value.X, value.Y, value.Z);
    public void Set(string name, Vector4 value) => _gl.Uniform4(Location(name), value.X, value.Y, value.Z, value.W);

    public void Set(string name, Matrix4x4 value)
        => _gl.UniformMatrix4(Location(name), false, MemoryMarshal.CreateReadOnlySpan(ref value.M11, 16));

    public void Dispose() => _gl.DeleteProgram(Handle);
}
