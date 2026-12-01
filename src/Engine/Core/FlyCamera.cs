using System.Numerics;

namespace Engine;

/// <summary>First-person fly camera with yaw/pitch mouse look and smoothed movement.</summary>
public sealed class FlyCamera
{
    private Vector3 _velocity;

    public Vector3 Position = new(0f, 3.4f, 15f);
    public float Yaw;
    public float Pitch = -0.12f;
    public float FovYDegrees = 60f;
    public float NearPlane = 0.08f;
    public float FarPlane = 900f;
    public float MoveSpeed = 9f;
    public float LookSensitivity = 0.0022f;

    public Vector3 Forward => new(
        MathF.Sin(Yaw) * MathF.Cos(Pitch),
        MathF.Sin(Pitch),
        -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    public Vector3 Right => Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY));

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, Position + Forward, Vector3.UnitY);

    public Matrix4x4 Projection(float aspect)
        => MathUtil.PerspectiveGl(FovYDegrees * MathUtil.Deg2Rad, aspect, NearPlane, FarPlane);

    /// <summary>Applies raw mouse movement (pixels) to yaw and pitch.</summary>
    public void Look(Vector2 pixelDelta)
    {
        Yaw += pixelDelta.X * LookSensitivity;
        Pitch -= pixelDelta.Y * LookSensitivity;
        float limit = 89f * MathUtil.Deg2Rad;
        Pitch = Math.Clamp(Pitch, -limit, limit);

        if (Yaw > MathF.PI) Yaw -= MathF.Tau;
        else if (Yaw < -MathF.PI) Yaw += MathF.Tau;
    }

    /// <param name="moveAxes">x = strafe right, y = forward.</param>
    public void Update(float dt, Vector2 moveAxes, bool down, bool up, bool boost)
    {
        Vector3 wish = Right * moveAxes.X + Forward * moveAxes.Y;
        wish += Vector3.UnitY * ((up ? 1f : 0f) - (down ? 1f : 0f));
        if (wish.LengthSquared() > 1f) wish = Vector3.Normalize(wish);

        float speed = MoveSpeed * (boost ? 4f : 1f);
        _velocity = MathUtil.ExpSmooth(_velocity, wish * speed, 14f, dt);
        Position += _velocity * dt;
    }

    public void Reset()
    {
        Position = new Vector3(0f, 3.4f, 15f);
        Yaw = 0f;
        Pitch = -0.12f;
        MoveSpeed = 9f;
        _velocity = Vector3.Zero;
    }
}
