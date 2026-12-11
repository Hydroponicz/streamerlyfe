using Godot;

namespace StreamerLyfe;

/// <summary>
/// A streamer holding a selfie stick. The camera sits on the end of the stick: front-facing (looking
/// back at your own face, the default) or flipped outward with C. The mouse swings the stick around
/// you (the body follows when it is swung far), the wheel extends it and Q holds it up high. The stick
/// has weight: it lags behind on a spring, bounces with your steps and shakes a little in your hand.
/// The owning peer simulates movement and sends its state to everyone else; remote copies interpolate.
/// </summary>
public partial class PlayerController : CharacterBody3D
{
    public long PeerId { get; private set; }
    public string DisplayName { get; private set; } = "";
    public Appearance Look { get; private set; } = new();
    public bool IsLocal { get; private set; }
    public bool FrontCamera { get; private set; } = true;
    public bool IsStunned => _stun > 0;
    /// <summary>The stick is being held up high (Q).</summary>
    public bool StickRaised => _raiseHeld;

    private CharacterVisual _visual;
    private Node3D _stickPivot;
    private Node3D _stickTip;
    private MeshInstance3D _stickMesh;
    private Camera3D _camera;
    private Label3D _nameLabel;
    private Label3D _bubble;
    private float _bubbleTimer;

    private float _pitch = 0.15f;       // stick angle up/down (radians, + = up)
    private float _stickYaw;            // stick swing relative to the body (radians, + = left)
    private float _length = Tuning.StickLengthDefault;
    private float _lengthNow = Tuning.StickLengthDefault;
    private bool _raiseHeld;
    private float _raise;               // 0 = held in front, 1 = held up high
    // Where the stick actually points (world yaw/pitch); it chases the wanted angle on a spring.
    private float _swingYaw, _swingPitch, _swingYawVel, _swingPitchVel;
    private bool _swingReady;
    private float _shakeT;
    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1f };
    private float _camBlend = 1f;       // 1 = selfie view (looking back at your face), 0 = outward view
    private float _stun;
    private float _shoveCooldown;
    private Vector3 _knockback;
    private float _syncAccum;

    // Remote interpolation targets
    private Vector3 _netPos;
    private float _netYaw;
    private float _netPitch;
    private float _netStickYaw;
    private float _netLength = Tuning.StickLengthDefault;
    private bool _netRaise;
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
        // A 1 m stick, stretched to the current length every frame.
        _stickMesh = MeshKit.Cylinder(0.018f, 0.025f, 1f, new Color(0.15f, 0.15f, 0.18f), new Vector3(0, 0, -0.5f));
        _stickMesh.RotationDegrees = new Vector3(90, 0, 0);
        _stickPivot.AddChild(_stickMesh);
        _stickTip = new Node3D { Name = "Tip", Position = new Vector3(0, 0, -_lengthNow) };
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
        UpdateStick(0f);
        if (IsLocal) Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    // ------------------------------------------------------------------ input (local only)

    public override void _UnhandledInput(InputEvent e)
    {
        if (!IsLocal || UiState.Blocking) return;

        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            // The mouse swings the stick; past the limit it drags the body round with it.
            float sens = Settings.Current.MouseSensitivity;
            _stickYaw -= mm.Relative.X * sens;
            float max = Mathf.DegToRad(Tuning.StickMaxYawDeg);
            if (Mathf.Abs(_stickYaw) > max)
            {
                float over = _stickYaw - Mathf.Sign(_stickYaw) * max;
                RotateY(over);
                _stickYaw -= over;
            }
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * sens, -0.7f, 1.0f);
        }
        else if (e is InputEventMouseButton { Pressed: true } wheel && Input.MouseMode == Input.MouseModeEnum.Captured
                 && wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            float step = wheel.ButtonIndex == MouseButton.WheelUp ? Tuning.StickLengthStep : -Tuning.StickLengthStep;
            _length = Mathf.Clamp(_length + step, Tuning.StickLengthMin, Tuning.StickLengthMax);
            return;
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
        UpdateStick(dt);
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

        // A stick swung out past the free angle slowly turns the body toward it.
        float excess = Mathf.Abs(_stickYaw) - Mathf.DegToRad(Tuning.StickFreeYawDeg);
        if (excess > 0)
        {
            float turn = Mathf.Sign(_stickYaw) * excess * Mathf.Min(1f, Tuning.StickBodyFollow * dt);
            RotateY(turn);
            _stickYaw -= turn;
        }

        Vector3 wish = Vector3.Zero;
        bool canMove = _stun <= 0 && !UiState.Blocking;
        _raiseHeld = canMove && (Input.IsActionPressed("raise_stick") || _debugRaise);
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
            Rpc(MethodName.NetState, GlobalPosition, Rotation.Y, _pitch, _stickYaw, _length, _raiseHeld, FrontCamera);
        }
    }

    private void RemoteFollow(float dt)
    {
        if (!_hasNet) return;
        float t = Mathf.Clamp(dt * 14f, 0, 1);
        GlobalPosition = GlobalPosition.Lerp(_netPos, t);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, _netYaw, t), 0);
        _pitch = Mathf.Lerp(_pitch, _netPitch, t);
        _stickYaw = Mathf.LerpAngle(_stickYaw, _netStickYaw, t);
        _length = _netLength;
        _raiseHeld = _netRaise;
    }

    /// <summary>
    /// Places the hand, stick, phone and camera. The stick chases the wanted angle on a spring (lag and
    /// overshoot when you swing it or turn), gets a push from every step, shakes slightly in the hand
    /// and is shortened when it would poke through a wall. dt = 0 snaps everything into place.
    /// </summary>
    private void UpdateStick(float dt)
    {
        if (_stickPivot == null || !IsInsideTree() || _visual?.Body == null) return;
        float wobble = Mathf.Clamp(Settings.Current.CameraWobble, 0f, 1.5f);
        _shakeT += dt;
        _raise = Mathf.MoveToward(_raise, _raiseHeld ? 1f : 0f, dt * 3.5f);
        _lengthNow = Mathf.Lerp(_lengthNow, _length, Mathf.Clamp(dt * 8f, 0f, 1f));

        float targetYaw = Rotation.Y + _stickYaw;
        float targetPitch = Mathf.Lerp(_pitch, Tuning.StickRaisedPitch, _raise);
        float walk = Mathf.Clamp(_visual.Speed / Tuning.SprintSpeed, 0f, 1f) * wobble;
        if (!_swingReady || dt <= 0f || wobble < 0.01f)
        {
            _swingYaw = targetYaw;
            _swingPitch = targetPitch;
            _swingYawVel = _swingPitchVel = 0f;
            _swingReady = true;
        }
        else
        {
            float k = Tuning.StickSpring / Mathf.Max(wobble, 0.2f);   // more wobble = softer, laggier stick
            float c = 2f * Mathf.Sqrt(k) * Tuning.StickDamping;
            float phase = _visual.StepPhase;
            float ay = k * Mathf.AngleDifference(_swingYaw, targetYaw) - c * _swingYawVel + Mathf.Sin(phase) * 6f * walk;
            float ap = k * (targetPitch - _swingPitch) - c * _swingPitchVel + Mathf.Cos(phase * 2f) * 25f * walk;
            _swingYawVel += ay * dt;
            _swingPitchVel += ap * dt;
            _swingYaw += _swingYawVel * dt;
            _swingPitch += _swingPitchVel * dt;
        }

        // The hand moves round the body with the stick, and up over the head when it is raised.
        float relYaw = Mathf.AngleDifference(Rotation.Y, _swingYaw);
        var hand = CharacterVisual.StickHandRest.Lerp(new Vector3(0.3f, 1.9f, -0.22f), _raise);
        hand = new Basis(Vector3.Up, relYaw * 0.75f) * hand;
        _visual.PoseStickHand(hand);
        var pivot = _visual.Body.GlobalTransform * hand;

        // Hand shake: a slow drift plus a small tremor, more on a long or raised stick and when walking.
        float amp = Tuning.StickShake * wobble * (0.6f + 0.4f * _lengthNow / Tuning.StickLengthMax + 0.8f * _raise) + walk * 0.004f;
        var shake = new Vector3(Noise(0), Noise(1), Noise(2) * 0.7f) * amp;

        var stickBasis = Basis.FromEuler(new Vector3(_swingPitch, _swingYaw, 0f));
        var dir = stickBasis * Vector3.Forward;
        float len = _lengthNow;
        var space = GetWorld3D().DirectSpaceState;
        var ray = PhysicsRayQueryParameters3D.Create(pivot, pivot + dir * len, 1u, new Godot.Collections.Array<Rid> { GetRid() });
        var hit = space.IntersectRay(ray);
        if (hit.Count > 0) len = Mathf.Max(0.25f, pivot.DistanceTo((Vector3)hit["position"]) - 0.12f);

        _stickPivot.GlobalTransform = new Transform3D(stickBasis * Basis.FromEuler(shake * 0.5f), pivot);
        _stickMesh.Scale = new Vector3(1f, len, 1f);
        _stickMesh.Position = new Vector3(0f, 0f, -len * 0.5f);
        _stickTip.Position = new Vector3(0f, 0f, -len);

        // Selfie view: the phone points back at your face. Because the phone hangs behind where the stick
        // is meant to be, your face drifts in the frame instead of staying glued to the centre.
        var camPos = _stickTip.GlobalPosition;
        var head = _visual.Body.GlobalTransform * new Vector3(0f, 1.3f, 0f);
        var idealTip = pivot + Basis.FromEuler(new Vector3(targetPitch, targetYaw, 0f)) * Vector3.Forward * len;
        // Held up high, the phone is aimed past you so the shot takes in you and the crowd behind.
        var behind = (head - camPos) with { Y = 0 };
        var aim = head + (behind.LengthSquared() > 0.01f ? behind.Normalized() * 1.1f * _raise : Vector3.Zero);
        var toHead = aim + (idealTip - camPos) * 0.5f - camPos;
        var frontBasis = toHead.LengthSquared() > 0.01f ? Basis.LookingAt(toHead.Normalized(), Vector3.Up) : GlobalBasis;
        // Outward view: looks where the stick points; held up high it looks down over the crowd.
        float outPitch = Mathf.Lerp(_swingPitch * 0.6f, -0.45f, _raise);
        var outwardBasis = Basis.FromEuler(new Vector3(outPitch, _swingYaw, 0f));
        var q = outwardBasis.GetRotationQuaternion().Slerp(frontBasis.GetRotationQuaternion(), _camBlend);
        float roll = Mathf.Clamp(_swingYawVel * 0.025f, -0.1f, 0.1f) * wobble;
        _camera.GlobalBasis = new Basis(q) * Basis.FromEuler(shake + new Vector3(0f, 0f, roll));
    }

    private float Noise(int axis)
        => _noise.GetNoise2D(_shakeT * 0.7f, axis * 100f) + 0.35f * _noise.GetNoise2D(_shakeT * 6f, axis * 100f + 50f);

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 2)]
    private void NetState(Vector3 pos, float yaw, float pitch, float stickYaw, float length, bool raised, bool frontCam)
    {
        _netPos = pos;
        _netYaw = yaw;
        _netPitch = pitch;
        _netStickYaw = stickYaw;
        _netLength = length;
        _netRaise = raised;
        FrontCamera = frontCam;
        if (!_hasNet) GlobalPosition = pos;
        _hasNet = true;
    }

    // ------------------------------------------------------------------ shove

    /// <summary>Dev (screenshots): pose the stick as if the mouse, wheel and Q had been used.</summary>
    public void DebugStick(float yawDeg, float pitch, bool raised, float length)
    {
        _stickYaw = Mathf.DegToRad(yawDeg);
        _pitch = pitch;
        _raiseHeld = _debugRaise = raised;
        _length = length;
    }

    private bool _debugRaise;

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
