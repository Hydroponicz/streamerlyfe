using Godot;

namespace StreamerLyfe;

/// <summary>Tiny helpers for building gray-box and placeholder meshes in code.</summary>
public static class MeshKit
{
    public static StandardMaterial3D Mat(Color c, float roughness = 0.8f, bool unshaded = false)
    {
        var m = new StandardMaterial3D { AlbedoColor = c, Roughness = roughness };
        if (unshaded) m.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        if (c.A < 1f) m.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        return m;
    }

    public static Color C(string hex) => Color.FromHtml(hex);

    public static MeshInstance3D Box(Vector3 size, Color c, Vector3 pos = default)
        => Make(new BoxMesh { Size = size }, c, pos);

    public static MeshInstance3D Sphere(float r, Color c, Vector3 pos = default, float heightScale = 1f)
        => Make(new SphereMesh { Radius = r, Height = r * 2f * heightScale }, c, pos);

    public static MeshInstance3D Cylinder(float top, float bottom, float h, Color c, Vector3 pos = default)
        => Make(new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = h }, c, pos);

    public static MeshInstance3D Capsule(float r, float h, Color c, Vector3 pos = default)
        => Make(new CapsuleMesh { Radius = r, Height = h }, c, pos);

    public static MeshInstance3D Make(Mesh mesh, Color c, Vector3 pos)
    {
        return new MeshInstance3D { Mesh = mesh, MaterialOverride = Mat(c), Position = pos };
    }
}
