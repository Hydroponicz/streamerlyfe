using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Builds the gray-box downtown in code so every peer gets an identical world (same prop and NPC
/// indices) without hand-authored scenes. Street runs along X; north side has the bar and coffee
/// shop, south side has the plaza with the hot dog stand. Forward is -Z.
/// </summary>
public static class DowntownBuilder
{
    private static readonly Color Asphalt = new(0.18f, 0.18f, 0.2f);
    private static readonly Color Sidewalk = new(0.62f, 0.62f, 0.6f);
    private static readonly Color Grass = new(0.35f, 0.55f, 0.3f);
    private static readonly Color Wall = new(0.78f, 0.74f, 0.68f);
    private static readonly Color Stripe = new(0.95f, 0.95f, 0.9f);

    private record PropKind(string Label, Shape3D Shape, Mesh Mesh, Color Color, float Mass, float Havoc, float HalfHeight);

    private static Dictionary<string, PropKind> _kinds;

    public static WorldData Build(Node3D root, bool isHost)
    {
        var w = new WorldData { Root = root };
        BuildEnvironment(root);
        BuildGround(root);
        BuildNorthSide(root, w);
        BuildSouthSide(root, w);
        BuildStreetDressing(root);
        BuildBounds(root);
        BuildProps(root, w, isHost);
        BuildNpcs(root, w);

        w.PlayersRoot = new Node3D { Name = "Players" };
        root.AddChild(w.PlayersRoot);

        w.PlayerSpawns.AddRange(new[]
        {
            new Vector3(-6, 0.1f, 6.5f), new Vector3(-2, 0.1f, 6.5f), new Vector3(2, 0.1f, 6.5f), new Vector3(6, 0.1f, 6.5f),
        });
        w.EjectPoints.AddRange(new[] { new Vector3(-40, 0.1f, 0), new Vector3(40, 0.1f, 0), new Vector3(0, 0.1f, 3) });

        w.Zones.Add(new Zone("The Tipsy Pixel bar", new Rect2(-30, -25, 20, 16), 1.5f));
        w.Zones.Add(new Zone("the Bean There coffee shop", new Rect2(10, -25, 16, 16), 1.3f));
        w.Zones.Add(new Zone("the plaza", new Rect2(-14, 9, 28, 16), 1.0f));
        return w;
    }

    // ------------------------------------------------------------------ environment

    private static void BuildEnvironment(Node3D root)
    {
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.35f, 0.55f, 0.9f),
            SkyHorizonColor = new Color(0.75f, 0.82f, 0.92f),
            GroundBottomColor = new Color(0.3f, 0.3f, 0.32f),
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.8f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            SsaoEnabled = false,
        };
        root.AddChild(new WorldEnvironment { Environment = env, Name = "Env" });
        root.AddChild(new DirectionalLight3D
        {
            Name = "Sun",
            RotationDegrees = new Vector3(-55, 35, 0),
            ShadowEnabled = true,
            LightEnergy = 1.1f,
        });
    }

    private static void BuildGround(Node3D root)
    {
        var ground = Solid(root, new Vector3(0, -0.5f, 0), new Vector3(220, 1, 220), Grass, "Ground");
        ground.Name = "Ground";
        Visual(root, new Vector3(0, 0.005f, 0), new Vector3(110, 0.01f, 10), Asphalt);                 // road
        Visual(root, new Vector3(0, 0.02f, -7), new Vector3(110, 0.03f, 4), Sidewalk);                 // north sidewalk
        Visual(root, new Vector3(0, 0.02f, 7), new Vector3(110, 0.03f, 4), Sidewalk);                  // south sidewalk
        for (float x = -50; x <= 50; x += 6)
            Visual(root, new Vector3(x, 0.015f, 0), new Vector3(3, 0.01f, 0.2f), Stripe);              // lane dashes
        foreach (float cx in new[] { -20f, 20f })
            for (float z = -4.2f; z <= 4.2f; z += 1.2f)
                Visual(root, new Vector3(cx, 0.016f, z), new Vector3(3.5f, 0.01f, 0.6f), Stripe);      // crosswalks
    }

    private static void BuildNorthSide(Node3D root, WorldData w)
    {
        // The Tipsy Pixel bar (enterable)
        Room(root, -30, -10, -25, -9, 5f, doorX: -20, doorW: 4, wall: new Color(0.45f, 0.25f, 0.3f), floor: new Color(0.3f, 0.2f, 0.15f));
        Sign(root, "THE TIPSY PIXEL", new Vector3(-20, 5.6f, -8.7f), 0f, new Color(1f, 0.4f, 0.8f));
        Solid(root, new Vector3(-20, 0.55f, -20.5f), new Vector3(14, 1.1f, 1.0f), new Color(0.35f, 0.2f, 0.1f));  // bar counter
        Solid(root, new Vector3(-20, 1.6f, -24.6f), new Vector3(16, 0.1f, 0.6f), new Color(0.35f, 0.2f, 0.1f));   // back shelf
        root.AddChild(new OmniLight3D { Position = new Vector3(-20, 4.2f, -17), OmniRange = 14, LightEnergy = 1.4f, LightColor = new Color(1f, 0.6f, 0.8f) });

        // Bean There coffee shop (enterable)
        Room(root, 10, 26, -25, -9, 4.5f, doorX: 18, doorW: 4, wall: new Color(0.55f, 0.4f, 0.28f), floor: new Color(0.7f, 0.6f, 0.45f));
        Sign(root, "BEAN THERE", new Vector3(18, 5.0f, -8.7f), 0f, new Color(0.3f, 1f, 0.5f));
        Solid(root, new Vector3(18, 0.55f, -20.5f), new Vector3(10, 1.1f, 1.0f), new Color(0.8f, 0.8f, 0.78f));   // coffee counter
        root.AddChild(new OmniLight3D { Position = new Vector3(18, 3.8f, -17), OmniRange = 12, LightEnergy = 1.2f, LightColor = new Color(1f, 0.9f, 0.7f) });

        // Solid blocks
        Solid(root, new Vector3(-41, 9, -17), new Vector3(18, 18, 16), new Color(0.55f, 0.6f, 0.68f));
        Sign(root, "MEGACORP TOWER", new Vector3(-41, 4, -8.95f), 0f, Colors.White);
        Solid(root, new Vector3(0, 4.5f, -17), new Vector3(16, 9, 16), new Color(0.8f, 0.78f, 0.7f));
        Sign(root, "FIRST BANK OF DOWNTOWN", new Vector3(0, 5, -8.95f), 0f, new Color(1f, 0.85f, 0.3f));
        Solid(root, new Vector3(39, 6, -17), new Vector3(22, 12, 16), new Color(0.7f, 0.5f, 0.45f));
        Sign(root, "SUNNYSIDE APARTMENTS", new Vector3(39, 4, -8.95f), 0f, Colors.White);
        // Gaps between blocks are filled so the map stays closed
        Solid(root, new Vector3(-31, 3, -24), new Vector3(2, 6, 2), Wall);
        Solid(root, new Vector3(-9, 3, -24), new Vector3(2, 6, 2), Wall);
        Solid(root, new Vector3(9, 3, -24), new Vector3(2, 6, 2), Wall);
        Solid(root, new Vector3(27, 3, -24), new Vector3(2, 6, 2), Wall);
    }

    private static void BuildSouthSide(Node3D root, WorldData w)
    {
        Solid(root, new Vector3(-32, 4.5f, 17), new Vector3(36, 9, 16), new Color(0.85f, 0.55f, 0.35f));
        Sign(root, "MEGAMART", new Vector3(-32, 5, 8.95f), Mathf.Pi, Colors.White);
        Solid(root, new Vector3(32, 7, 17), new Vector3(36, 14, 16), new Color(0.5f, 0.55f, 0.6f));
        Sign(root, "GRAND HOTEL", new Vector3(32, 6, 8.95f), Mathf.Pi, new Color(1f, 0.85f, 0.3f));

        // Plaza
        Visual(root, new Vector3(0, 0.03f, 17), new Vector3(28, 0.02f, 16), new Color(0.72f, 0.68f, 0.6f));
        var fountain = Solid(root, new Vector3(0, 0.45f, 19), Vector3.Zero, new Color(0.6f, 0.6f, 0.65f), shape: new CylinderShape3D { Radius = 2.6f, Height = 0.9f },
            mesh: new CylinderMesh { TopRadius = 2.6f, BottomRadius = 2.6f, Height = 0.9f });
        fountain.AddChild(MeshKit.Cylinder(2.3f, 2.3f, 0.05f, new Color(0.3f, 0.6f, 0.95f, 0.85f), new Vector3(0, 0.46f, 0)));
        fountain.AddChild(MeshKit.Cylinder(0.3f, 0.4f, 1.6f, new Color(0.65f, 0.65f, 0.7f), new Vector3(0, 1.2f, 0)));
        foreach (var (x, z) in new[] { (-8f, 14f), (8f, 22f), (-8f, 22f) })
            Solid(root, new Vector3(x, 0.25f, z), new Vector3(3, 0.5f, 0.8f), new Color(0.45f, 0.3f, 0.2f));   // benches

        // Hot dog stand
        Solid(root, new Vector3(6, 0.6f, 13), new Vector3(2.4f, 1.2f, 1.2f), new Color(0.9f, 0.2f, 0.2f));
        Visual(root, new Vector3(6, 2.4f, 13.6f), new Vector3(3, 0.1f, 2.4f), new Color(1f, 0.85f, 0.2f));
        Visual(root, new Vector3(6, 1.5f, 13.6f), new Vector3(0.08f, 1.8f, 0.08f), new Color(0.3f, 0.3f, 0.3f));
        Sign(root, "BIG TONY'S DOGS", new Vector3(6, 1.4f, 12.35f), Mathf.Pi, Colors.Yellow, 48);
    }

    private static void BuildStreetDressing(Node3D root)
    {
        // Lamp posts
        for (float x = -45; x <= 45; x += 15)
        {
            foreach (float z in new[] { -8.6f, 8.6f })
            {
                Solid(root, new Vector3(x, 2, z), new Vector3(0.18f, 4, 0.18f), new Color(0.2f, 0.2f, 0.22f));
                Visual(root, new Vector3(x, 4.05f, z), new Vector3(0.6f, 0.15f, 0.35f), new Color(1f, 0.95f, 0.7f));
            }
        }
        // Parked cars (static)
        var carColors = new[] { new Color(0.8f, 0.15f, 0.15f), new Color(0.15f, 0.4f, 0.8f), new Color(0.95f, 0.85f, 0.2f), new Color(0.2f, 0.7f, 0.35f) };
        var cars = new[] { (-38f, -3.7f), (-28f, 3.7f), (-6f, -3.7f), (12f, 3.7f), (30f, -3.7f), (42f, 3.7f) };
        for (int i = 0; i < cars.Length; i++)
        {
            var (x, z) = cars[i];
            var car = Solid(root, new Vector3(x, 0.55f, z), new Vector3(4.2f, 1.1f, 1.9f), carColors[i % carColors.Length]);
            car.AddChild(MeshKit.Box(new Vector3(2.2f, 0.7f, 1.7f), new Color(0.6f, 0.8f, 0.9f), new Vector3(-0.2f, 0.85f, 0)));
        }
    }

    private static void BuildBounds(Node3D root)
    {
        foreach (float x in new[] { -52f, 52f })
            Invisible(root, new Vector3(x, 5, 0), new Vector3(1, 10, 54));
        foreach (float z in new[] { -26f, 26f })
            Invisible(root, new Vector3(0, 5, z), new Vector3(106, 10, 1));
    }

    // ------------------------------------------------------------------ props

    private static void EnsureKinds()
    {
        if (_kinds != null) return;
        _kinds = new Dictionary<string, PropKind>
        {
            ["trash_can"] = new("trash can", new CylinderShape3D { Radius = 0.32f, Height = 0.9f }, new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.28f, Height = 0.9f }, new Color(0.25f, 0.4f, 0.3f), 8f, 1.0f, 0.45f),
            ["cone"] = new("traffic cone", new CylinderShape3D { Radius = 0.2f, Height = 0.7f }, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.25f, Height = 0.7f }, new Color(1f, 0.45f, 0.05f), 1.5f, 0.5f, 0.35f),
            ["crate"] = new("crate", new BoxShape3D { Size = new Vector3(0.8f, 0.8f, 0.8f) }, new BoxMesh { Size = new Vector3(0.8f, 0.8f, 0.8f) }, new Color(0.6f, 0.42f, 0.2f), 6f, 0.8f, 0.4f),
            ["news_box"] = new("newspaper box", new BoxShape3D { Size = new Vector3(0.5f, 1.0f, 0.45f) }, new BoxMesh { Size = new Vector3(0.5f, 1.0f, 0.45f) }, new Color(0.2f, 0.35f, 0.8f), 12f, 1.0f, 0.5f),
            ["stool"] = new("bar stool", new CylinderShape3D { Radius = 0.22f, Height = 0.75f }, new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.18f, Height = 0.75f }, new Color(0.75f, 0.15f, 0.2f), 4f, 1.2f, 0.375f),
            ["bottle"] = new("bottle", new CylinderShape3D { Radius = 0.06f, Height = 0.3f }, new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.06f, Height = 0.3f }, new Color(0.2f, 0.6f, 0.3f), 0.4f, 1.5f, 0.15f),
            ["table"] = new("table", new BoxShape3D { Size = new Vector3(1.2f, 0.75f, 1.2f) }, new BoxMesh { Size = new Vector3(1.2f, 0.75f, 1.2f) }, new Color(0.45f, 0.3f, 0.2f), 15f, 1.5f, 0.375f),
            ["chair"] = new("chair", new BoxShape3D { Size = new Vector3(0.5f, 0.9f, 0.5f) }, new BoxMesh { Size = new Vector3(0.5f, 0.9f, 0.5f) }, new Color(0.3f, 0.3f, 0.35f), 4f, 1.0f, 0.45f),
            ["cup"] = new("coffee cup", new CylinderShape3D { Radius = 0.06f, Height = 0.14f }, new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.05f, Height = 0.14f }, new Color(0.95f, 0.95f, 0.95f), 0.2f, 0.8f, 0.07f),
            ["flower_pot"] = new("flower pot", new CylinderShape3D { Radius = 0.3f, Height = 0.6f }, new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.25f, Height = 0.6f }, new Color(0.75f, 0.4f, 0.25f), 10f, 1.0f, 0.3f),
        };
    }

    private static void BuildProps(Node3D root, WorldData w, bool isHost)
    {
        EnsureKinds();
        var propsRoot = new Node3D { Name = "Props" };
        root.AddChild(propsRoot);

        var defs = new List<(string kind, float x, float baseY, float z)>();
        foreach (var (x, z) in new[] { (-44f, -7.5f), (-34f, 7.5f), (-12f, -7.5f), (2f, 7.8f), (12f, -7.5f), (24f, 7.5f), (36f, -7.5f), (46f, 7.5f) })
            defs.Add(("trash_can", x, 0, z));
        foreach (var (x, z) in new[] { (-5f, 2f), (-4f, 2.6f), (-3f, 2f), (30f, -2f), (31f, -2.6f) })
            defs.Add(("cone", x, 0, z));
        defs.Add(("crate", 44, 0, -8.2f)); defs.Add(("crate", 45, 0, -8.2f)); defs.Add(("crate", 44.5f, 0.8f, -8.2f));
        defs.Add(("news_box", -6, 0, -8.3f)); defs.Add(("news_box", 8, 0, 8.3f));
        // Bar interior
        for (float x = -26; x <= -14; x += 2) defs.Add(("stool", x, 0, -19.3f));
        foreach (float x in new[] { -25.5f, -23f, -20.5f, -17f, -14.5f }) defs.Add(("bottle", x, 1.1f, -20.6f));
        defs.Add(("table", -26, 0, -13)); defs.Add(("table", -14, 0, -13));
        foreach (var (x, z) in new[] { (-27.2f, -13f), (-24.8f, -13f), (-15.2f, -13f), (-12.8f, -13f) }) defs.Add(("chair", x, 0, z));
        // Coffee shop interior
        foreach (float x in new[] { 15f, 17f, 19.5f, 21f }) defs.Add(("cup", x, 1.1f, -20.6f));
        defs.Add(("table", 14, 0, -13)); defs.Add(("table", 22, 0, -13));
        foreach (var (x, z) in new[] { (12.8f, -13f), (15.2f, -13f), (20.8f, -13f), (23.2f, -13f) }) defs.Add(("chair", x, 0, z));
        // Plaza
        foreach (var (x, z) in new[] { (-4f, 15f), (4f, 15f), (-4f, 23f), (4f, 23f) }) defs.Add(("flower_pot", x, 0, z));

        for (int i = 0; i < defs.Count; i++)
        {
            var (kindId, x, baseY, z) = defs[i];
            var k = _kinds[kindId];
            var prop = new Prop
            {
                Name = $"Prop{i}",
                Index = i,
                Label = k.Label,
                HavocValue = k.Havoc,
                Mass = k.Mass,
                Position = new Vector3(x, baseY + k.HalfHeight + 0.01f, z),
            };
            prop.AddChild(new CollisionShape3D { Shape = k.Shape });
            prop.AddChild(new MeshInstance3D { Mesh = k.Mesh, MaterialOverride = MeshKit.Mat(k.Color) });
            prop.SetMeta("prop_id", i);
            prop.ConfigureForPeer(isHost);
            propsRoot.AddChild(prop);
            w.Props.Add(prop);
        }
    }

    // ------------------------------------------------------------------ NPCs

    private static void BuildNpcs(Node3D root, WorldData w)
    {
        var npcRoot = new Node3D { Name = "Npcs" };
        root.AddChild(npcRoot);

        var northLoop = new[] { new Vector3(-46, 0, -7), new Vector3(-10, 0, -7), new Vector3(10, 0, -7), new Vector3(46, 0, -7) };
        var southLoop = new[] { new Vector3(46, 0, 7), new Vector3(16, 0, 7), new Vector3(-16, 0, 7), new Vector3(-46, 0, 7) };
        var plazaLoop = new[] { new Vector3(-10, 0, 11), new Vector3(10, 0, 11), new Vector3(10, 0, 24), new Vector3(-10, 0, 24) };
        var fullLoop = new[] { new Vector3(-44, 0, -7), new Vector3(44, 0, -7), new Vector3(44, 0, 7), new Vector3(-44, 0, 7) };

        // (index in NpcCast, start position, home yaw, waypoints)
        var placements = new List<(int cast, Vector3 pos, float yaw, Vector3[] path)>
        {
            (0, new Vector3(-20, 0.1f, -22.5f), Mathf.Pi, null),                  // Gus behind the bar, facing the room (+Z)
            (1, new Vector3(18, 0.1f, -22.5f), Mathf.Pi, null),                   // Marisol behind the counter
            (2, new Vector3(6, 0.1f, 14.4f), 0f, null),                           // Big Tony behind his stand, facing the street (-Z)
            (3, new Vector3(-30, 0.1f, -7f), 0f, fullLoop),                       // Officer Dobbs patrols everything
            (4, new Vector3(-40, 0.1f, -7f), 0f, northLoop),
            (5, new Vector3(-6, 0.1f, 11f), 0f, plazaLoop),
            (6, new Vector3(30, 0.1f, 7f), 0f, southLoop),
            (7, new Vector3(20, 0.1f, -7f), 0f, Reverse(northLoop)),
            (8, new Vector3(-20, 0.1f, 7f), 0f, Reverse(southLoop)),
            (9, new Vector3(8, 0.1f, 22f), 0f, Reverse(plazaLoop)),
            (10, new Vector3(-3, 0.1f, 15.5f), 0f, new[] { new Vector3(-3, 0, 15.5f), new Vector3(-5, 0, 19), new Vector3(-3, 0, 22.5f) }),
            (11, new Vector3(12, 0.1f, 9.5f), Mathf.Pi, null),                    // Lucy busks near the plaza entrance
        };

        foreach (var (castIdx, pos, yaw, path) in placements)
        {
            var npc = new Npc
            {
                Name = $"Npc{w.Npcs.Count}",
                Index = w.Npcs.Count,
                Persona = NpcCast.All[castIdx],
                HomeYaw = yaw,
                Position = pos,
            };
            if (path != null) npc.Waypoints.AddRange(path);
            else npc.Waypoints.Add(pos with { Y = 0 });
            npc.SetMeta("npc_id", npc.Index);
            npcRoot.AddChild(npc);
            w.Npcs.Add(npc);
        }
    }

    private static Vector3[] Reverse(Vector3[] a)
    {
        var r = (Vector3[])a.Clone();
        System.Array.Reverse(r);
        return r;
    }

    // ------------------------------------------------------------------ helpers

    private static void Room(Node3D root, float x0, float x1, float z0, float z1, float h, float doorX, float doorW, Color wall, Color floor)
    {
        const float t = 0.4f;
        float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, wdt = x1 - x0, dep = z1 - z0;
        Visual(root, new Vector3(cx, 0.025f, cz), new Vector3(wdt, 0.02f, dep), floor);
        Solid(root, new Vector3(cx, h / 2, z0), new Vector3(wdt, h, t), wall);                 // back
        Solid(root, new Vector3(x0, h / 2, cz), new Vector3(t, h, dep), wall);                 // left
        Solid(root, new Vector3(x1, h / 2, cz), new Vector3(t, h, dep), wall);                 // right
        float dl = doorX - doorW / 2, dr = doorX + doorW / 2;
        Solid(root, new Vector3((x0 + dl) / 2, h / 2, z1), new Vector3(dl - x0, h, t), wall);  // front left of door
        Solid(root, new Vector3((dr + x1) / 2, h / 2, z1), new Vector3(x1 - dr, h, t), wall);  // front right of door
        Solid(root, new Vector3(doorX, h - 0.6f, z1), new Vector3(doorW, 1.2f, t), wall);      // lintel
        Solid(root, new Vector3(cx, h + 0.1f, cz), new Vector3(wdt + 0.4f, 0.2f, dep + 0.4f), wall.Darkened(0.2f)); // roof
        // Windows (visual glass strips on the facade)
        Visual(root, new Vector3((x0 + dl) / 2, h / 2, z1 + 0.21f), new Vector3((dl - x0) * 0.7f, h * 0.35f, 0.02f), new Color(0.6f, 0.8f, 0.95f, 0.7f));
        Visual(root, new Vector3((dr + x1) / 2, h / 2, z1 + 0.21f), new Vector3((x1 - dr) * 0.7f, h * 0.35f, 0.02f), new Color(0.6f, 0.8f, 0.95f, 0.7f));
    }

    private static StaticBody3D Solid(Node3D root, Vector3 center, Vector3 size, Color c, string name = null, Shape3D shape = null, Mesh mesh = null)
    {
        var body = new StaticBody3D { Position = center, CollisionLayer = 1, CollisionMask = 0 };
        if (name != null) body.Name = name;
        body.AddChild(new CollisionShape3D { Shape = shape ?? new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = mesh ?? new BoxMesh { Size = size }, MaterialOverride = MeshKit.Mat(c) });
        root.AddChild(body);
        return body;
    }

    private static void Visual(Node3D root, Vector3 center, Vector3 size, Color c)
    {
        var m = MeshKit.Box(size, c, center);
        m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        root.AddChild(m);
    }

    private static void Invisible(Node3D root, Vector3 center, Vector3 size)
    {
        var body = new StaticBody3D { Position = center, CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        root.AddChild(body);
    }

    private static void Sign(Node3D root, string text, Vector3 pos, float yaw, Color color, int size = 96)
    {
        root.AddChild(new Label3D
        {
            Text = text, Position = pos, Rotation = new Vector3(0, yaw, 0),
            FontSize = size, OutlineSize = 16, PixelSize = 0.01f, Modulate = color,
        });
    }
}
