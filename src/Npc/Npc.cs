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

    /// <summary>Host only: one simulation step.</summary>
    public void HostTick(double delta, MatchManager match)
    {
        float dt = (float)delta;
        Vector3 desiredDir = Vector3.Zero;
        float speed = 0f;
        float? faceYaw = null;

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
        }
        else if (Waypoints.Count > 1)
        {
            if (_pause > 0) _pause -= dt;
            else
            {
                var wp = Waypoints[_wp];
                desiredDir = (wp - GlobalPosition) with { Y = 0 };
                speed = IsSecurity ? Tuning.SecurityWalkSpeed : 1.6f;
                if (desiredDir.Length() < 0.6f)
                {
                    _wp = (_wp + 1) % Waypoints.Count;
                    _pause = (float)GD.RandRange(0.5, IsSecurity ? 1.5 : 4.0);
                }
            }
        }
        else if (Waypoints.Count == 1)
        {
            // Workers drift back to their station.
            var d = (Waypoints[0] - GlobalPosition) with { Y = 0 };
            if (d.Length() > 0.4f) { desiredDir = d; speed = 1.5f; }
            else faceYaw = HomeYaw;
        }

        var vel = Vector3.Zero;
        if (desiredDir.LengthSquared() > 0.0001f)
        {
            vel = desiredDir.Normalized() * speed;
            faceYaw ??= Mathf.Atan2(-vel.X, -vel.Z);
        }
        vel += _knock;
        _knock = _knock.Lerp(Vector3.Zero, Mathf.Clamp(dt * 4f, 0, 1));
        vel.Y = IsOnFloor() ? -0.5f : Velocity.Y - Tuning.Gravity * dt;
        Velocity = vel;
        MoveAndSlide();

        if (faceYaw.HasValue)
            Rotation = new Vector3(0, Mathf.LerpAngle(Rotation.Y, faceYaw.Value, Mathf.Clamp(dt * 6f, 0, 1)), 0);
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
