using System.Numerics;

namespace Tessera.Common;

public struct Camera
{
    public WorldPos Position;
    public float Yaw;
    public float Pitch;
    public float FovY;
    public float Near;
    public float Far;

    public Camera(WorldPos position, float yaw, float pitch, float fovY = MathF.PI / 3f, float near = 0.1f, float far = 100f)
    {
        Position = position;
        Yaw = yaw;
        Pitch = pitch;
        FovY = fovY;
        Near = near;
        Far = far;
    }

    public Vector3 Forward
    {
        get
        {
            var cosPitch = MathF.Cos(Pitch);
            return new Vector3(
                MathF.Sin(Yaw) * cosPitch,
                MathF.Sin(Pitch),
                -MathF.Cos(Yaw) * cosPitch);
        }
    }

    public Vector3 Right => Vector3.Normalize(Vector3.Cross(Forward, Vector3.UnitY));

    public Matrix4x4 ViewMatrix() => Matrix4x4.CreateLookAt(Vector3.Zero, Forward, Vector3.UnitY);

    public Matrix4x4 ProjectionMatrix(float aspect) =>
        Matrix4x4.CreatePerspectiveFieldOfView(FovY, aspect, Near, Far);

    public Matrix4x4 ViewProjection(float aspect) => ViewMatrix() * ProjectionMatrix(aspect);

    public Vector3 OffsetTo(WorldPos origin) => new(
        (float)(origin.x - Position.x),
        (float)(origin.y - Position.y),
        (float)(origin.z - Position.z));
}
