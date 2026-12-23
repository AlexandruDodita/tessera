using System.Numerics;

namespace Tessera.Common.Tests;

public class CameraTests
{
    [Fact]
    public void Forward_follows_yaw_and_pitch()
    {
        AssertVector(new Vector3(0, 0, -1), new Camera(default, 0, 0).Forward);
        AssertVector(new Vector3(1, 0, 0), new Camera(default, MathF.PI / 2, 0).Forward);
        AssertVector(new Vector3(0, 1, 0), new Camera(default, 0, MathF.PI / 2).Forward);
    }

    [Fact]
    public void Right_is_forward_cross_up()
    {
        AssertVector(new Vector3(1, 0, 0), new Camera(default, 0, 0).Right);
        AssertVector(new Vector3(0, 0, 1), new Camera(default, MathF.PI / 2, 0).Right);
    }

    [Fact]
    public void OffsetTo_subtracts_in_double_before_the_float_cast()
    {
        var camera = new Camera(new WorldPos(1_000_000_000, 0, 0), 0, 0);
        var offset = camera.OffsetTo(new WorldPos(1_000_000_001, 0, 0));

        Assert.Equal(1f, offset.X);
    }

    [Fact]
    public void OffsetTo_is_object_minus_camera()
    {
        var camera = new Camera(new WorldPos(3, 2.5, 3), 0, 0);
        var offset = camera.OffsetTo(new WorldPos(0, 0, 0));

        AssertVector(new Vector3(-3, -2.5f, -3), offset);
    }

    [Fact]
    public void Point_along_forward_projects_to_clip_center()
    {
        var camera = new Camera(new WorldPos(12, 5, -8), yaw: 0.3f, pitch: -0.2f);
        var pointInFront = camera.Forward * 10;

        var clip = Vector4.Transform(new Vector4(pointInFront, 1), camera.ViewProjection(aspect: 1.5f));

        Assert.Equal(0f, clip.X / clip.W, 4);
        Assert.Equal(0f, clip.Y / clip.W, 4);
        Assert.InRange(clip.Z / clip.W, 0f, 1f);
    }

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 4);
        Assert.Equal(expected.Y, actual.Y, 4);
        Assert.Equal(expected.Z, actual.Z, 4);
    }
}
