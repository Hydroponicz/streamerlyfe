using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// A downtown NPC. The host simulates movement and sends positions to everyone; conversations run on
/// each player's own PC (their own LLM), and memories/grudges are kept by the host and synced.
/// </summary>
public partial class Npc : CharacterBody3D
{
    public int Index { get; set; }
    public NpcPersona Persona { get; set; }
    public float HomeYaw { get; set; }

    // Host-owned simulation state
    public readonly List<Vector3> Waypoints = new();
    public float TalkHold;
    public long TalkingTo;
    public long ChaseTarget;
    private int _wp;
    private float _pause;
    private Vector3 _knock;

    // Synced memory (host authoritative)
    public readonly Dictionary<long, float> Grudge = new();
    public readonly List<string> Memories = new();

    // Client interpolation
    private Vector3 _netPos;
    private float _netYaw;
    private bool _hasNet;
    private Vector3 _lastPos;

    private CharacterVisual _visual;
    private Label3D _nameLabel;
    private Label3D _bubble;
    private float _bubbleTimer;
    private AudioStreamPlayer3D _voice;

    public bool IsSecurity => Persona.Role == NpcRole.Security;
    public bool IsWorker => Persona.Role is NpcRole.Bartender or NpcRole.Barista or NpcRole.Vendor;
    public string DisplayName => Persona.Name;
    /// <summary>Follows a route (as opposed to staying at a work station).</summary>
    public bool IsWalker => Waypoints.Count > 1;
    /// <summary>Standing still on purpose at a waypoint.</summary>
    public bool IsPausing => _pause > 0;

    public override void _Ready()
    {
        CollisionLayer = 1u << 2;
        CollisionMask = (1u << 0) | (1u << 1) | (1u << 2) | (1u << 3);
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.42f, Height = 1.7f },
            Position = new Vector3(0, 0.85f, 0),
        });

        _visual = new CharacterVisual { Name = "Visual" };
        AddChild(_visual);
        _visual.Build(Persona.ToAppearance(), holdsStick: false);

        string roleTag = Persona.Role == NpcRole.Pedestrian ? "" : $"\n({Persona.Role})";
        _nameLabel = new Label3D
        {
            Text = Persona.Name + roleTag,
            Position = new Vector3(0, 2.05f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 40, OutlineSize = 10, PixelSize = 0.004f,
            Modulate = IsSecurity ? new Color(0.6f, 0.8f, 1f) : Colors.White,
        };
        AddChild(_nameLabel);

        _bubble = new Label3D
        {
            Position = new Vector3(0, 2.6f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 44, OutlineSize = 12, PixelSize = 0.004f,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, Width = 700,
            VerticalAlignment = VerticalAlignment.Bottom,
            Modulate = new Color(1f, 0.95f, 0.6f),
            Visible = false,
        };
        AddChild(_bubble);

        _voice = new AudioStreamPlayer3D { UnitSize = 6f, MaxDistance = 30f, Position = new Vector3(0, 1.5f, 0) };
        AddChild(_voice);

        Rotation = new Vector3(0, HomeYaw, 0);
        _netPos = GlobalPosition;
        _netYaw = HomeYaw;
        _lastPos = GlobalPosition;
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

    public override void _PhysicsProcess(double delta)
    {
        if (Multiplayer.IsServer() || !_hasNet) return;
        float t = Mathf.Clamp((float)delta * 10f, 0f, 1f);
        GlobalPosition = GlobalPosition.Lerp(_netPos, t);
        Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, _netYaw, t), 0);
    }

    // Walking: NPCs keep to the right of their route, steer around people and objects, and work
    // themselves loose if they still end up blocked.
    private const float LaneOffset = 0.6f;     // metres to the right of the route line
    private const float LookAhead = 3.5f;      // how far ahead people are noticed
    private const float PersonalSpace = 1.2f;  // closer than this, people push apart
    private const uint ObstacleMask = (1u << 0) | (1u << 3);   // world geometry and props
    private Vector3 _steerDir;
    private float _stuck;
    private float _sidestep;
    private float _sidestepSign = 1f;
    private float _giveUp;
    /// <summary>Dev counters for --npc-traffic: times this NPC had to step aside / abandon a waypoint.</summary>
    public int Sidesteps, Skips;

    /// <summary>Host only: one simulation step.</summary>
    public void HostTick(double delta, MatchManager match)
    {
        float dt = (float)delta;
        Vector3 desiredDir = Vector3.Zero;
        float speed = 0f;
        float? faceYaw = null;
        long ignorePlayer = 0;
        bool onRoute = false;

        if (_giveUp > 0) _giveUp -= dt;

        if (TalkHold > 0)
        {
            TalkHold -= dt;
            var p = match.PlayerPosition(TalkingTo);
            if (p.HasValue) faceYaw = YawToward(p.Value);
        }
        else if (IsSecurity && ChaseTarget != 0 && match.PlayerPosition(ChaseTarget) is Vector3 target)
        {
            desiredDir = (target - GlobalPosition) with { Y = 0 };
            speed = Tuning.SecurityChaseSpeed;
            ignorePlayer = ChaseTarget;   // run into the one being chased, around everyone else
        }
        else if (Waypoints.Count > 1)
        {
            if (_pause > 0) _pause -= dt;
            else
            {
                desiredDir = (LaneTarget() - GlobalPosition) with { Y = 0 };
                speed = IsSecurity ? Tuning.SecurityWalkSpeed : 1.6f;
                onRoute = true;
                if (desiredDir.Length() < 0.6f) NextWaypoint();
            }
        }
        else if (Waypoints.Count == 1 && _giveUp <= 0)
        {
            // Workers drift back to their station.
            var d = (Waypoints[0] - GlobalPosition) with { Y = 0 };
            if (d.Length() > 0.4f) { desiredDir = d; speed = 1.5f; }
            else faceYaw = HomeYaw;
        }

        var vel = Vector3.Zero;
        if (desiredDir.LengthSquared() > 0.0001f)
        {
            var dir = Steer(desiredDir.Normalized(), match, ignorePlayer);
            _steerDir = _steerDir == Vector3.Zero ? dir : _steerDir.Lerp(dir, Mathf.Clamp(dt * 8f, 0, 1)).Normalized();
            vel = _steerDir * speed;
            faceYaw ??= Mathf.Atan2(-vel.X, -vel.Z);
        }
        else _steerDir = Vector3.Zero;

        vel += _knock;
        _knock = _knock.Lerp(Vector3.Zero, Mathf.Clamp(dt * 4f, 0, 1));
        vel.Y = IsOnFloor() ? -0.5f : Velocity.Y - Tuning.Gravity * dt;
        Velocity = vel;
        var before = GlobalPosition;
        MoveAndSlide();

        if (speed > 0f && _knock.LengthSquared() < 0.25f)
            TrackStuck(dt, ((GlobalPosition - before) with { Y = 0 }).Length(), speed * dt, onRoute);
        else
            _stuck = 0f;

        if (faceYaw.HasValue)
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, faceYaw.Value, Mathf.Clamp(dt * 6f, 0, 1)), 0);
    }

    private void NextWaypoint()
    {
        _wp = (_wp + 1) % Waypoints.Count;
        _pause = (float)GD.RandRange(0.5, IsSecurity ? 1.5 : 4.0);
    }

    /// <summary>The current waypoint, moved to the right-hand side of the leg that leads to it.</summary>
    private Vector3 LaneTarget()
    {
        var wp = Waypoints[_wp];
        var prev = Waypoints[(_wp + Waypoints.Count - 1) % Waypoints.Count];
        var leg = (wp - prev) with { Y = 0 };
        if (leg.LengthSquared() < 0.01f) return wp;
        return wp + leg.Normalized().Cross(Vector3.Up) * LaneOffset;
    }

    /// <summary>
    /// Bends the wanted direction around people ahead (passing on the right, like people on a sidewalk)
    /// and around benches, bins and walls (three short feeler rays at knee height).
    /// </summary>
    private Vector3 Steer(Vector3 dir, MatchManager match, long ignorePlayer)
    {
        var right = dir.Cross(Vector3.Up);
        var pos = GlobalPosition with { Y = 0 };

        if (_sidestep > 0)
            return (right * _sidestepSign + dir * 0.3f).Normalized();

        var steer = Vector3.Zero;
        void Person(Vector3 other)
        {
            var rel = (other with { Y = 0 }) - pos;
            float dist = rel.Length();
            if (dist > LookAhead || dist < 0.01f) return;
            var away = -rel / dist;
            if (dist < PersonalSpace) steer += away * (PersonalSpace - dist) * 2f;
            float ahead = dir.Dot(rel) / dist;
            if (ahead <= 0.2f) return;
            // Someone clearly on our right: go left of them. Otherwise keep right.
            float side = right.Dot(rel) > 0.3f ? -1f : 1f;
            steer += right * side * ahead * (1f - dist / LookAhead) * 2.2f;
        }
        foreach (var npc in match.World.Npcs)
            if (npc != this) Person(npc.GlobalPosition);
        foreach (var (id, pc) in match.Players)
            if (id != ignorePlayer && IsInstanceValid(pc)) Person(pc.GlobalPosition);

        var space = GetWorld3D().DirectSpaceState;
        bool Blocked(Vector3 d, float len)
        {
            var from = GlobalPosition + new Vector3(0, 0.35f, 0);
            var q = PhysicsRayQueryParameters3D.Create(from, from + d * len, ObstacleMask, new Godot.Collections.Array<Rid> { GetRid() });
            return space.IntersectRay(q).Count > 0;
        }
        bool front = Blocked(dir, 1.4f);
        bool leftHit = Blocked((dir - right * 0.7f).Normalized(), 1.1f);
        bool rightHit = Blocked((dir + right * 0.7f).Normalized(), 1.1f);
        if (front) steer += (rightHit && !leftHit ? -right : right) * 2.5f;
        else if (leftHit && !rightHit) steer += right * 0.8f;
        else if (rightHit && !leftHit) steer -= right * 0.8f;

        var result = dir + steer;
        return result.LengthSquared() < 0.01f ? right : result.Normalized();
    }

    /// <summary>When an NPC barely moves although it is trying to walk: step sideways, then give up on that point.</summary>
    private void TrackStuck(float dt, float moved, float expected, bool onRoute)
    {
        if (_sidestep > 0) _sidestep -= dt;
        if (moved < expected * 0.35f) _stuck += dt;
        else _stuck = Mathf.Max(0f, _stuck - dt * 2f);

        if (_stuck > 0.8f && _sidestep <= 0)
        {
            _sidestep = 0.9f;
            _sidestepSign = -_sidestepSign;   // alternate sides if the first try did not help
            Sidesteps++;
        }
        if (_stuck > 4f)
        {
            _stuck = 0f;
            _sidestep = 0f;
            Skips++;
            if (onRoute) NextWaypoint();
            else if (Waypoints.Count == 1) _giveUp = 3f;   // workers stop trying for a moment
        }
    }

    public void Knock(Vector3 impulse) => _knock = impulse with { Y = 0 };

    public void StartTalk(long peer, float seconds)
    {
        TalkingTo = peer;
        TalkHold = Mathf.Max(TalkHold, seconds);
    }

    public void ApplyNet(Vector3 pos, float yaw)
    {
        _netPos = pos;
        _netYaw = yaw;
        if (!_hasNet) GlobalPosition = pos;
        _hasNet = true;
    }

    public float GrudgeAgainst(long peer) => Grudge.TryGetValue(peer, out var g) ? g : 0f;

    /// <summary>Show a speech bubble and, when close enough to the local player, speak it with TTS.</summary>
    public async void Say(string text, bool speakAloud)
    {
        _bubble.Text = text;
        _bubble.Visible = true;
        _bubbleTimer = 4f + text.Length * 0.06f;
        if (!speakAloud || !AiServices.Instance.Tts.IsAvailable) return;
        var wav = await AiServices.Instance.Tts.SynthesizeAsync(text, Persona.Voice);
        if (wav == null || !IsInstanceValid(this)) return;
        _voice.Stream = wav;
        _voice.Play();
    }

    private float YawToward(Vector3 p)
    {
        var d = (p - GlobalPosition) with { Y = 0 };
        return d.LengthSquared() < 0.0001f ? Rotation.Y : Mathf.Atan2(-d.X, -d.Z);
    }
}
