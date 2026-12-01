using System.Numerics;

namespace Engine;

internal static class MathUtil
{
    public const float Deg2Rad = MathF.PI / 180f;

    /// <summary>Right-handed perspective projection matching OpenGL's -1..1 depth range.</summary>
    public static Matrix4x4 PerspectiveGl(float fovYRadians, float aspect, float near, float far)
    {
        float f = 1f / MathF.Tan(fovYRadians * 0.5f);
        return new Matrix4x4(
            f / aspect, 0, 0, 0,
            0, f, 0, 0,
            0, 0, (far + near) / (near - far), -1f,
            0, 0, 2f * far * near / (near - far), 0);
    }

    public static Matrix4x4 OrthographicGl(float left, float right, float bottom, float top, float near, float far)
    {
        return new Matrix4x4(
            2f / (right - left), 0, 0, 0,
            0, 2f / (top - bottom), 0, 0,
            0, 0, -2f / (far - near), 0,
            -(right + left) / (right - left), -(top + bottom) / (top - bottom), -(far + near) / (far - near), 1);
    }

    /// <summary>Scale, then rotate, then translate (row-vector convention, same as HLSL/DirectXMath).</summary>
    public static Matrix4x4 Trs(Vector3 position, Quaternion rotation, Vector3 scale)
        => Matrix4x4.CreateScale(scale)
           * Matrix4x4.CreateFromQuaternion(rotation)
           * Matrix4x4.CreateTranslation(position);

    /// <summary>Framerate independent exponential smoothing.</summary>
    public static Vector3 ExpSmooth(Vector3 current, Vector3 target, float ratePerSecond, float dt)
        => target + (current - target) * MathF.Exp(-ratePerSecond * dt);
}
