using Godot;

namespace StreamerLyfe;

/// <summary>
/// A streamer holding a selfie stick. The camera sits on the end of the stick: front-facing (looking
/// back at your own face, the default) or flipped outward with C. The owning peer simulates movement
/// and sends its state to everyone else; remote copies interpolate.
/// </summary>
public partial class PlayerController : CharacterBody3D
{
    public long PeerId { get; private set; }
    public string DisplayName { get; private set; } = "";
    public Appearance Look { get; private set; } = new();
    public bool IsLocal { get; private set; }
    public bool FrontCamera { get; private set; } = true;
    public bool IsStunned => _stun > 0;

    private CharacterVisual _visual;
    private Node3D _stickPivot;
    private Node3D _stickTip;
    private Camera3D _camera;
    private Label3D _nameLabel;
    private Label3D _bubble;
    private float _bubbleTimer;

    private float _pitch = 0.15f;
    private float _camBlend = 1f;       // 1 = selfie view (looking back at your face), 0 = outward view
    private float _stun;
    private float _shoveCooldown;
    private Vector3 _knockback;
    private float _syncAccum;

    // Remote interpolation targets
    private Vector3 _netPos;
    private float _netYaw;
    private float _netPitch;
    private bool _hasNet;
    private Vector3 _lastPos;

    public void Setup(long peerId, string displayName, Appearance look)
    {
        PeerId = peerId;
        DisplayName = displayName;
        Look = look;
        Name = $"P{peerId}";
        SetMultiplayerAuthority((int)peerId);
    }

    public override void _Ready()
    {
        IsLocal = PeerId == Multiplayer.GetUniqueId();
        CollisionLayer = 1u << 1;
        CollisionMask = (1u << 0) | (1u << 1) | (1u << 2) | (1u << 3);
        FloorSnapLength = 0.3f;

        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.42f, Height = 1.7f },
            Position = new Vector3(0, 0.85f, 0),
        });

        _visual = new CharacterVisual { Name = "Visual" };
        AddChild(_visual);
        _visual.Build(Look, holdsStick: true);

        // Selfie stick: pivots at the hand, extends forward and up.
        _stickPivot = new Node3D { Name = "StickPivot", Position = new Vector3(0.5f, 1.2f, -0.38f) };
        AddChild(_stickPivot);
        var stick = MeshKit.Cylinder(0.018f, 0.025f, Tuning.StickLength, new Color(0.15f, 0.15f, 0.18f), new Vector3(0, 0, -Tuning.StickLength / 2));
        stick.RotationDegrees = new Vector3(90, 0, 0);
        _stickPivot.AddChild(stick);
        _stickTip = new Node3D { Name = "Tip", Position = new Vector3(0, 0, -Tuning.StickLength) };
        _stickPivot.AddChild(_stickTip);
        var phone = MeshKit.Box(new Vector3(0.09f, 0.16f, 0.015f), new Color(0.08f, 0.08f, 0.1f));
        _stickTip.AddChild(phone);

        _camera = new Camera3D { Name = "SelfieCam", Fov = 78, Near = 0.05f, Current = IsLocal };
        _stickTip.AddChild(_camera);

        _nameLabel = new Label3D
        {
            Text = DisplayName, Position = new Vector3(0, 2.05f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 44, OutlineSize = 10, PixelSize = 0.004f, Modulate = new Color(1f, 0.55f, 0.9f), Visible = !IsLocal,
        };
        AddChild(_nameLabel);
        _bubble = new Label3D
        {
            Position = new Vector3(0, 2.55f, 0), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40, OutlineSize = 12, PixelSize = 0.004f, AutowrapMode = TextServer.AutowrapMode.WordSmart, Width = 700,
            VerticalAlignment = VerticalAlignment.Bottom, Visible = false,
        };
        AddChild(_bubble);

        _netPos = GlobalPosition;
        _netYaw = Rotation.Y;
        _lastPos = GlobalPosition;
        ApplyStickPose();
        if (IsLocal) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    // ------------------------------------------------------------------ input (local only)

    public override void _UnhandledInput(InputEvent e)
    {
        if (!IsLocal || UiState.Blocking) return;

        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float sens = Settings.Current.MouseSensitivity;
            RotateY(-mm.Relative.X * sens);
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * sens, -0.7f, 1.0f);
            ApplyStickPose();
        }
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            GetViewport().SetInputAsHandled();
            return;
        }

        if (e.IsActionPressed("flip_camera"))
        {
            FrontCamera = !FrontCamera;
            LocalSession.Instance?.OnCameraFlipped(FrontCamera);
        }
        else if (e.IsActionPressed("shove") && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            TryShove();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (IsLocal) LocalMove(dt);
        else RemoteFollow(dt);

        // Smoothly swing the camera between selfie and outward views.
        _camBlend = Mathf.MoveToward(_camBlend, FrontCamera ? 1f : 0f, dt * 5f);
        ApplyStickPose();
    }

    public override void _Process(double delta)
    {
        if (_bubbleTimer > 0)
        {
            _bubbleTimer -= (float)delta;
            if (_bubbleTimer <= 0) _bubble.Visible = false;
        }
        var flat = (GlobalPosition - _lastPos) with { Y = 0 };
        _visual.Animate(delta, flat.Length() / Mathf.Max((float)delta, 0.0001f));
        _lastPos = GlobalPosition;
    }

    private void LocalMove(float dt)
    {
        _shoveCooldown -= dt;
        if (_stun > 0) _stun -= dt;

        var vel = Velocity;
        vel.Y = IsOnFloor() ? Mathf.Max(vel.Y, -0.5f) : vel.Y - Tuning.Gravity * dt;

        Vector3 wish = Vector3.Zero;
        bool canMove = _stun <= 0 && !UiState.Blocking;
        if (canMove)
        {
            var input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
            wish = Transform.Basis * new Vector3(input.X, 0, input.Y);
            if (wish.LengthSquared() > 1) wish = wish.Normalized();
            if (Input.IsActionJustPressed("jump") && IsOnFloor()) vel.Y = Tuning.JumpVelocity;
        }
        float speed = Input.IsActionPressed("sprint") ? Tuning.SprintSpeed : Tuning.WalkSpeed;
        var horiz = wish * speed + _knockback;
        _knockback = _knockback.Lerp(Vector3.Zero, Mathf.Clamp(dt * 3.5f, 0, 1));
        vel.X = horiz.X;
        vel.Z = horiz.Z;
        Velocity = vel;
        MoveAndSlide();

        if (GlobalPosition.Y < -10) GlobalPosition = new Vector3(0, 1, 6.5f);

        _syncAccum += dt;
        if (_syncAccum >= 0.05f && NetworkManager.Instance.IsOnline)
        {
            _syncAccum = 0;
            Rpc(MethodName.NetState, GlobalPosition, Rotation.Y, _pitch, FrontCamera);
        }
    }

    private void RemoteFollow(float dt)
    {
        if (!_hasNet) return;
        float t = Mathf.Clamp(dt * 14f, 0, 1);
        GlobalPosition = GlobalPosition.Lerp(_netPos, t);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, _netYaw, t), 0);
        _pitch = Mathf.Lerp(_pitch, _netPitch, t);
    }

    private void ApplyStickPose()
    {
        if (_stickPivot == null || !IsInsideTree()) return;
        _stickPivot.Rotation = new Vector3(_pitch, 0, 0);
        // Selfie view aims at the face; outward view looks where the character faces, tilted by the stick.
        var camPos = _stickTip.GlobalPosition;
        var toHead = GlobalPosition + Vector3.Up * 1.3f - camPos;
        var frontBasis = toHead.LengthSquared() > 0.01f ? Basis.LookingAt(toHead.Normalized(), Vector3.Up) : GlobalBasis;
        var outwardBasis = GlobalBasis * Basis.FromEuler(new Vector3(_pitch * 0.6f, 0, 0));
        var q = outwardBasis.GetRotationQuaternion().Slerp(frontBasis.GetRotationQuaternion(), _camBlend);
        _camera.GlobalBasis = new Basis(q);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 2)]
    private void NetState(Vector3 pos, float yaw, float pitch, bool frontCam)
    {
        _netPos = pos;
        _netYaw = yaw;
        _netPitch = pitch;
        FrontCamera = frontCam;
        if (!_hasNet) GlobalPosition = pos;
        _hasNet = true;
    }

    // ------------------------------------------------------------------ shove

    /// <summary>Used by the dev test bot.</summary>
    public void DebugShove() => TryShove();

    private void TryShove()
    {
        if (_shoveCooldown > 0 || _stun > 0) return;
        _shoveCooldown = Tuning.ShoveCooldown;
        _visual.PlayShove();

        var forward = -GlobalTransform.Basis.Z;
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = 0.9f },
            Transform = new Transform3D(Basis.Identity, GlobalPosition + Vector3.Up * 0.9f + forward * Tuning.ShoveRange * 0.6f),
            CollisionMask = (1u << 1) | (1u << 2) | (1u << 3),
            Exclude = new Godot.Collections.Array<Rid> { GetRid() },
        };
        var hits = GetWorld3D().DirectSpaceState.IntersectShape(query, 8);
        var match = MatchManager.Instance;
        bool any = false;
        foreach (var hit in hits)
        {
            var obj = hit["collider"].AsGodotObject();
            switch (obj)
            {
                case Prop prop:
                    match.RequestShoveProp(prop.Index, forward);
                    any = true;
                    break;
                case Npc npc:
                    match.RequestShoveNpc(npc.Index, forward);
                    any = true;
                    break;
                case PlayerController other when other != this:
                    match.RequestShovePlayer(other.PeerId, forward);
                    any = true;
                    break;
            }
        }
        if (!any) LocalSession.Instance?.Log.Add("action", "You swung your arms at nothing.");
    }

    // ------------------------------------------------------------------ host -> owner effects

    public void SendKnockback(Vector3 v)
    {
        if (IsLocal) ApplyKnockback(v);
        else RpcId(PeerId, MethodName.ReceiveKnockback, v);
    }

    public void SendTeleportAndStun(Vector3 pos, float stun)
    {
        if (IsLocal) ApplyTeleport(pos, stun);
        else RpcId(PeerId, MethodName.ReceiveTeleport, pos, stun);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveKnockback(Vector3 v)
    {
        if (Multiplayer.GetRemoteSenderId() == 1) ApplyKnockback(v);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceiveTeleport(Vector3 pos, float stun)
    {
        if (Multiplayer.GetRemoteSenderId() == 1) ApplyTeleport(pos, stun);
    }

    private void ApplyKnockback(Vector3 v)
    {
        _knockback = v with { Y = 0 };
        Velocity = Velocity with { Y = Mathf.Max(Velocity.Y, v.Y) };
        _stun = Mathf.Max(_stun, 0.35f);
    }

    private void ApplyTeleport(Vector3 pos, float stun)
    {
        GlobalPosition = pos;
        Velocity = Vector3.Zero;
        _knockback = Vector3.Zero;
        _stun = stun;
    }

    public float StunLeft => Mathf.Max(0, _stun);

    public void ShowBubble(string text)
    {
        _bubble.Text = text;
        _bubble.Visible = true;
        _bubbleTimer = 3f + text.Length * 0.05f;
    }
}
