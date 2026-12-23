using System.Numerics;
using System.Runtime.InteropServices;

namespace Tessera.Render;

[StructLayout(LayoutKind.Sequential)]
struct CameraUniforms
{
    public Matrix4x4  mvp;
    public Vector4 offset;  
};