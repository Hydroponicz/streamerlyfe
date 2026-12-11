using System.Collections.Generic;
using Godot;

namespace StreamerLyfe;

public record Zone(string Name, Rect2 Area, float HavocMultiplier);

/// <summary>Everything the match needs to reach in the built world. Identical on every peer.</summary>
public class WorldData
{
    public Node3D Root;
    public Node3D PlayersRoot;
    public readonly List<Prop> Props = new();
    public readonly List<Npc> Npcs = new();
    public readonly List<Vector3> PlayerSpawns = new();
    public readonly List<Vector3> EjectPoints = new();
    public readonly List<Zone> Zones = new();

    public Zone ZoneAt(Vector3 p)
    {
        var xz = new Vector2(p.X, p.Z);
        foreach (var z in Zones)
            if (z.Area.HasPoint(xz)) return z;
        return new Zone("the street", new Rect2(), 1f);
    }
}
