using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Development aid, enabled with "--npc-traffic[=SECONDS]" on the host. Watches the walking NPCs during a
/// match and reports each time one stays in place for several seconds while it should be walking
/// (stuck on another NPC, a player or a wall), then prints a summary and quits.
/// Example: --host --autostart=1 --no-ai --npc-traffic=120
/// </summary>
public partial class NpcTraffic : Node
{
    private const float Window = 3f;      // seconds an NPC must stay put to count as stuck
    private const float MinMove = 0.5f;   // metres it must cover in that time

    private float _seconds;
    private float _t;
    private float _sample;
    private readonly Dictionary<Npc, (Vector3 pos, float since, bool reported)> _last = new();
    private readonly Dictionary<string, int> _stuckCount = new();
    private readonly Dictionary<string, float> _distance = new();
    private int _events;

    public override void _Ready() => _seconds = CmdArgs.GetInt("npc-traffic", 90);

    public override void _PhysicsProcess(double delta)
    {
        var match = MatchManager.Instance;
        if (match?.World == null || !match.Running || !Multiplayer.IsServer()) return;
        float dt = (float)delta;
        _t += dt;
        _sample += dt;
        if (_sample < 0.25f) return;
        _sample = 0;

        foreach (var npc in match.World.Npcs.Where(n => n.IsWalker))
        {
            var pos = npc.GlobalPosition with { Y = 0 };
            if (!_last.TryGetValue(npc, out var l)) { _last[npc] = (pos, _t, false); continue; }
            if (npc.TalkHold > 0 || npc.ChaseTarget != 0 || npc.IsPausing) { _last[npc] = (pos, _t, false); continue; }

            float moved = pos.DistanceTo(l.pos);
            if (moved >= MinMove)
            {
                _distance[npc.DisplayName] = _distance.GetValueOrDefault(npc.DisplayName) + moved;
                _last[npc] = (pos, _t, false);
            }
            else if (!l.reported && _t - l.since >= Window)
            {
                _events++;
                _stuckCount[npc.DisplayName] = _stuckCount.GetValueOrDefault(npc.DisplayName) + 1;
                var near = match.World.Npcs.Where(o => o != npc && o.GlobalPosition.DistanceTo(npc.GlobalPosition) < 1.5f)
                    .Select(o => o.DisplayName).ToList();
                GD.Print($"[Traffic] {_t,6:0.0}s {npc.DisplayName} stuck at ({pos.X:0.0}, {pos.Z:0.0})" +
                         (near.Count > 0 ? $" next to {string.Join(", ", near)}" : ""));
                _last[npc] = (l.pos, l.since, true);
            }
        }

        if (_t >= _seconds)
        {
            GD.Print($"[Traffic] {_seconds:0}s: {_events} stuck event(s)");
            foreach (var npc in match.World.Npcs.Where(n => n.IsWalker))
                GD.Print($"[Traffic]   {npc.DisplayName,-14} walked {_distance.GetValueOrDefault(npc.DisplayName),5:0}m, " +
                         $"stuck {_stuckCount.GetValueOrDefault(npc.DisplayName)}x, stepped aside {npc.Sidesteps}x, skipped a waypoint {npc.Skips}x");
            GetTree().Quit();
        }
    }
}
