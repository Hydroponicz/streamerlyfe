using Godot;

namespace StreamerLyfe;

/// <summary>A physics prop that can be shoved around for havoc. Simulated on the host, mirrored on clients.</summary>
public partial class Prop : RigidBody3D
{
    public int Index { get; set; }
    public string Label { get; set; } = "thing";
    public float HavocValue { get; set; } = 1f;

    // Host-side havoc bookkeeping
    public long LastShover;
    public Vector3 ShoveStartPos;
    public double EvalAt = -1;

    private Transform3D _net;
    private bool _hasNet;

    public void ConfigureForPeer(bool isHost)
    {
        CollisionLayer = 1u << 3;
        CollisionMask = (1u << 0) | (1u << 1) | (1u << 2) | (1u << 3);
        if (!isHost)
        {
            FreezeMode = FreezeModeEnum.Kinematic;
            Freeze = true;
        }
    }

    public void ApplyNet(Vector3 pos, Vector3 euler)
    {
        _net = new Transform3D(Basis.FromEuler(euler), pos);
        if (!_hasNet) GlobalTransform = _net;
        _hasNet = true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_hasNet || Multiplayer.IsServer()) return;
        float t = Mathf.Clamp((float)delta * 12f, 0f, 1f);
        var cur = GlobalTransform;
        var q = cur.Basis.GetRotationQuaternion().Slerp(_net.Basis.GetRotationQuaternion(), t);
        GlobalTransform = new Transform3D(new Basis(q), cur.Origin.Lerp(_net.Origin, t));
    }

    public bool IsTipped => GlobalTransform.Basis.Y.Dot(Vector3.Up) < 0.5f;
}
