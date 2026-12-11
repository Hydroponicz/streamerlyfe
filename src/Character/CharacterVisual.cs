using Godot;

namespace StreamerLyfe;

/// <summary>
/// Placeholder "goofy bean" character built from primitives. Faces -Z. Roughly 1.75 m tall.
/// Swap this for real art later; everything else only talks to Build(appearance).
/// </summary>
public partial class CharacterVisual : Node3D
{
    public Node3D Body { get; private set; }
    public Node3D HandAnchor { get; private set; }
    private float _wobbleT;
    private float _speed;
    private Node3D _footL, _footR;
    private Node3D _stickArm, _stickHand;

    /// <summary>Smoothed walking speed (m/s) and the waddle cycle, for things that move along with the steps.</summary>
    public float Speed => _speed;
    public float StepPhase => _wobbleT;

    public static readonly Vector3 StickShoulder = new(0.36f, 1.08f, -0.08f);
    public static readonly Vector3 StickHandRest = new(0.5f, 1.2f, -0.38f);

    public void Build(Appearance a, bool holdsStick = true)
    {
        foreach (var child in GetChildren())
            child.QueueFree();

        Body = new Node3D { Name = "Body" };
        AddChild(Body);

        var skin = MeshKit.C(a.BodyColor);
        var shirt = MeshKit.C(a.ShirtColor);
        var pants = MeshKit.C(a.PantsColor);
        var hatColor = MeshKit.C(a.HatColor);
        var black = new Color(0.05f, 0.05f, 0.07f);
        var white = new Color(0.97f, 0.97f, 0.97f);

        // Bean body + clothes bands
        Body.AddChild(MeshKit.Capsule(0.42f, 1.5f, skin, new Vector3(0, 0.88f, 0)));
        Body.AddChild(MeshKit.Cylinder(0.445f, 0.445f, 0.42f, shirt, new Vector3(0, 0.88f, 0)));
        Body.AddChild(MeshKit.Cylinder(0.44f, 0.38f, 0.30f, pants, new Vector3(0, 0.52f, 0)));

        // Stubby feet
        _footL = MeshKit.Sphere(0.14f, pants.Darkened(0.3f), new Vector3(-0.17f, 0.08f, -0.06f), 0.7f);
        _footR = MeshKit.Sphere(0.14f, pants.Darkened(0.3f), new Vector3(0.17f, 0.08f, -0.06f), 0.7f);
        Body.AddChild(_footL);
        Body.AddChild(_footR);

        // Face (front is -Z)
        float eyeY = 1.33f, eyeZ = -0.36f;
        float eyeR = a.Face == FaceType.Googly ? 0.12f : 0.085f;
        for (int side = -1; side <= 1; side += 2)
        {
            var eye = MeshKit.Sphere(eyeR, white, new Vector3(0.14f * side, eyeY, eyeZ));
            Body.AddChild(eye);
            var pupilOffset = a.Face == FaceType.Googly ? new Vector3(0.03f * side, -0.03f, -0.08f) : new Vector3(0, 0, -0.06f);
            Body.AddChild(MeshKit.Sphere(eyeR * 0.5f, black, eye.Position + pupilOffset));
            if (a.Face == FaceType.Sleepy)
                Body.AddChild(MeshKit.Box(new Vector3(0.2f, 0.07f, 0.08f), skin.Darkened(0.15f), new Vector3(0.14f * side, eyeY + 0.05f, eyeZ - 0.06f)));
        }
        var mouth = MeshKit.Box(new Vector3(0.16f, 0.035f, 0.04f), black, new Vector3(0, 1.17f, -0.405f));
        if (a.Face == FaceType.Happy) mouth.Scale = new Vector3(1.2f, 1.4f, 1f);
        Body.AddChild(mouth);

        if (a.Sunglasses)
        {
            Body.AddChild(MeshKit.Box(new Vector3(0.46f, 0.1f, 0.05f), black, new Vector3(0, eyeY + 0.01f, eyeZ - 0.1f)));
        }

        BuildHat(a.Hat, hatColor);

        // Arm + hand that holds the selfie stick (right side)
        if (holdsStick)
        {
            _stickArm = MeshKit.Capsule(0.07f, 0.5f, skin, Vector3.Zero);
            Body.AddChild(_stickArm);
            HandAnchor = new Node3D { Name = "Hand", Position = StickHandRest };
            Body.AddChild(HandAnchor);
            _stickHand = MeshKit.Sphere(0.09f, skin, Vector3.Zero);
            HandAnchor.AddChild(_stickHand);
            PoseStickHand(StickHandRest);
        }
        else
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var arm = MeshKit.Capsule(0.07f, 0.45f, skin, new Vector3(0.45f * side, 0.85f, 0));
                arm.RotationDegrees = new Vector3(0, 0, 12 * side);
                Body.AddChild(arm);
            }
        }
    }

    private void BuildHat(HatType hat, Color c)
    {
        float top = 1.62f;
        switch (hat)
        {
            case HatType.Cap:
                Body.AddChild(MeshKit.Sphere(0.36f, c, new Vector3(0, top - 0.02f, 0), 0.55f));
                Body.AddChild(MeshKit.Box(new Vector3(0.36f, 0.04f, 0.3f), c.Darkened(0.15f), new Vector3(0, top - 0.06f, -0.38f)));
                break;
            case HatType.Beanie:
                Body.AddChild(MeshKit.Sphere(0.4f, c, new Vector3(0, top - 0.04f, 0), 0.75f));
                Body.AddChild(MeshKit.Sphere(0.09f, Colors.White, new Vector3(0, top + 0.27f, 0)));
                break;
            case HatType.TopHat:
                Body.AddChild(MeshKit.Cylinder(0.42f, 0.42f, 0.04f, c, new Vector3(0, top - 0.04f, 0)));
                Body.AddChild(MeshKit.Cylinder(0.26f, 0.26f, 0.5f, c, new Vector3(0, top + 0.22f, 0)));
                break;
            case HatType.TrafficCone:
                Body.AddChild(MeshKit.Cylinder(0.02f, 0.3f, 0.6f, new Color(1f, 0.45f, 0.05f), new Vector3(0, top + 0.2f, 0)));
                Body.AddChild(MeshKit.Cylinder(0.12f, 0.17f, 0.08f, Colors.White, new Vector3(0, top + 0.22f, 0)));
                break;
            case HatType.Crown:
                Body.AddChild(MeshKit.Cylinder(0.25f, 0.22f, 0.18f, new Color(1f, 0.82f, 0.1f), new Vector3(0, top + 0.02f, 0)));
                for (int i = 0; i < 5; i++)
                {
                    float ang = Mathf.Tau * i / 5f;
                    Body.AddChild(MeshKit.Cylinder(0f, 0.05f, 0.14f, new Color(1f, 0.82f, 0.1f),
                        new Vector3(Mathf.Cos(ang) * 0.22f, top + 0.16f, Mathf.Sin(ang) * 0.22f)));
                }
                break;
            case HatType.PartyHat:
                Body.AddChild(MeshKit.Cylinder(0.0f, 0.2f, 0.5f, c, new Vector3(0.05f, top + 0.18f, 0)));
                Body.AddChild(MeshKit.Sphere(0.06f, Colors.White, new Vector3(0.05f, top + 0.44f, 0)));
                break;
        }
    }

    /// <summary>Moves the stick hand (in Body space) and stretches the arm from the shoulder to it.</summary>
    public void PoseStickHand(Vector3 hand)
    {
        if (_stickArm == null) return;
        HandAnchor.Position = hand;
        var d = hand - StickShoulder;
        float len = Mathf.Max(d.Length(), 0.05f);
        var q = new Quaternion(Vector3.Up, d / len);
        // The capsule mesh is 0.5 m long along its Y axis.
        _stickArm.Transform = new Transform3D(new Basis(q) * Basis.FromScale(new Vector3(1, len / 0.5f, 1)), StickShoulder + d * 0.5f);
    }

    /// <summary>Called every frame with horizontal speed to make the bean waddle.</summary>
    public void Animate(double delta, float horizontalSpeed)
    {
        if (Body == null) return;
        _speed = Mathf.Lerp(_speed, horizontalSpeed, (float)delta * 10f);
        _wobbleT += (float)delta * (4f + _speed * 2.2f);
        float amount = Mathf.Clamp(_speed / Tuning.SprintSpeed, 0f, 1f);
        Body.Rotation = new Vector3(Body.Rotation.X, 0, Mathf.Sin(_wobbleT) * 0.12f * amount);
        Body.Position = new Vector3(0, Mathf.Abs(Mathf.Sin(_wobbleT)) * 0.08f * amount, 0);
        if (_footL != null)
        {
            _footL.Position = new Vector3(-0.17f, 0.08f, -0.06f + Mathf.Sin(_wobbleT) * 0.15f * amount);
            _footR.Position = new Vector3(0.17f, 0.08f, -0.06f - Mathf.Sin(_wobbleT) * 0.15f * amount);
        }
    }

    /// <summary>Quick lean forward used by the shove action.</summary>
    public void PlayShove()
    {
        if (Body == null) return;
        var tw = CreateTween();
        tw.TweenProperty(Body, "rotation:x", -0.5f, 0.08f);
        tw.TweenProperty(Body, "rotation:x", 0f, 0.2f);
    }
}
