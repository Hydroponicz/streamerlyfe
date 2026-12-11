using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

/// <summary>
/// Autoload "Match". Host-authoritative match state: timer, audience numbers, havoc, security,
/// NPC memory and the chat challenge cycle. Clients send requests; the host decides and broadcasts.
/// Conversations themselves run on each player's own PC (see LocalSession).
/// </summary>
public partial class MatchManager : Node
{
    public static MatchManager Instance { get; private set; }

    public MatchConfig Config { get; private set; } = new();
    public bool Running { get; private set; }
    public float TimeLeft { get; private set; }
    public WorldData World { get; private set; }
    public readonly Dictionary<long, PlayerController> Players = new();
    public readonly Dictionary<long, PlayerScore> Scores = new();
    public LiveChatHub LiveChat { get; private set; }

    // Challenge state mirrored on every peer
    public ChallengePhase ChallengePhase { get; private set; }
    public List<Challenge> VoteOptions { get; private set; } = new();
    public int[] VoteCounts { get; private set; } = Array.Empty<int>();
    public Challenge ActiveChallenge { get; private set; }
    public float ChallengeTimeLeft { get; private set; }
    public readonly List<long> ChallengeFinishers = new();

    public event Action<MatchConfig> LoadRequested;
    public event Action Started;
    public event Action<List<PlayerScore>> Ended;
    public event Action ScoresUpdated;
    public event Action ChallengeChanged;
    public event Action<string, string, int> Notified;   // kind, text, data (local player only)
    public event Action<string> Feed;                         // global feed lines
    public event Action<int, string, long> NpcSpoke;          // npc index, text, talking-to peer
    public event Action<long, string> PlayerSpoke;
    public event Action<long> PlayerLeft;

    private ChallengeDirector _director;
    private readonly List<LiveChatMessage> _preMatchIdeas = new();
    private readonly HashSet<long> _loaded = new();
    private float _loadTimeout;
    private float _syncAccum, _secondAccum;
    private readonly HashSet<(long, long)> _collabPairs = new();
    private readonly RandomNumberGenerator _rng = new();

    private bool IsHost => NetworkManager.Instance.IsHost;
    public long LocalId => Multiplayer.GetUniqueId();
    public PlayerScore LocalScore => Scores.TryGetValue(LocalId, out var s) ? s : null;
    public Npc Security => World?.Npcs.FirstOrDefault(n => n.IsSecurity);

    public override void _Ready()
    {
        Instance = this;
        LiveChat = new LiveChatHub { Name = "LiveChat" };
        AddChild(LiveChat);
        LiveChat.MessageReceived += OnLiveChat;
        NetworkManager.Instance.PeerLeft += OnPeerLeft;
    }

    // ================================================================== lifecycle

    public void HostStartMatch(MatchConfig cfg)
    {
        if (!IsHost) return;
        cfg.Seed = (int)(GD.Randi() & 0x7fffffff);
        NetworkManager.Instance.InMatch = true;
        Rpc(MethodName.LoadMatchRpc, JsonUtil.ToJson(cfg));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void LoadMatchRpc(string cfgJson)
    {
        Config = JsonUtil.FromJson<MatchConfig>(cfgJson);
        ContentFilter.Level = Config.Filter;
        NetworkManager.Instance.InMatch = true;
        Running = false;
        Scores.Clear();
        _loaded.Clear();
        _loadTimeout = 20f;
        ResetChallengeMirror();
        LoadRequested?.Invoke(Config);
    }

    /// <summary>Called by Main once the world and players are built on this peer.</summary>
    public void AttachWorld(WorldData world)
    {
        World = world;
        if (IsHost) HostClientLoaded(1);
        else RpcId(1, MethodName.ClientLoadedRpc);
    }

    public void DetachWorld()
    {
        Running = false;
        World = null;
        Players.Clear();
        _director = null;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ClientLoadedRpc() => HostClientLoaded(Multiplayer.GetRemoteSenderId());

    private void HostClientLoaded(long id)
    {
        if (!IsHost) return;
        _loaded.Add(id);
        if (NetworkManager.Instance.Roster.Keys.All(_loaded.Contains))
            HostBegin();
    }

    private void HostBegin()
    {
        if (Running) return;
        _director = new ChallengeDirector(this, Config.Seed);
        Rpc(MethodName.BeginRpc, Config.Seconds);
        // Challenge ideas chat sent while everyone was in the lobby go into the first vote's pool.
        foreach (var idea in _preMatchIdeas) _director.OnChat(idea);
        _preMatchIdeas.Clear();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BeginRpc(float seconds)
    {
        TimeLeft = seconds;
        Scores.Clear();
        foreach (var p in NetworkManager.Instance.Roster.Values)
            Scores[p.Id] = new PlayerScore { Id = p.Id, Name = p.Name };
        Running = true;
        GD.Print($"[Match] Started, {seconds}s");
        Started?.Invoke();
        ScoresUpdated?.Invoke();
    }

    private void HostEnd()
    {
        var results = Scores.Values.OrderByDescending(s => s.Followers).ToList();
        Rpc(MethodName.EndedRpc, JsonUtil.ToJson(results));
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void EndedRpc(string json)
    {
        Running = false;
        var results = JsonUtil.FromJson<List<PlayerScore>>(json);
        GD.Print($"[Match] Ended. Winner: {(results.Count > 0 ? results[0].Name : "nobody")}");
        Ended?.Invoke(results);
    }

    private void OnPeerLeft(long id)
    {
        Scores.Remove(id);
        if (Players.Remove(id, out var node) && IsInstanceValid(node))
            node.QueueFree();
        PlayerLeft?.Invoke(id);
        if (IsHost && !Running && World != null && NetworkManager.Instance.Roster.Keys.All(_loaded.Contains))
            HostBegin();
    }

    // ================================================================== frame updates

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (World == null) return;

        if (!Running)
        {
            if (IsHost && _loaded.Count > 0)
            {
                _loadTimeout -= dt;
                if (_loadTimeout <= 0) HostBegin();
            }
            return;
        }

        TimeLeft = Mathf.Max(0, TimeLeft - dt);
        if (ChallengePhase != ChallengePhase.Idle) ChallengeTimeLeft = Mathf.Max(0, ChallengeTimeLeft - dt);
        if (!IsHost) return;

        HostEvaluateHavoc();
        HostSecurityCatch();

        _syncAccum += dt;
        if (_syncAccum >= 0.1f)
        {
            _syncAccum = 0;
            HostSyncWorld();
        }

        _secondAccum += dt;
        if (_secondAccum >= 1f)
        {
            _secondAccum -= 1f;
            HostSecondTick();
        }

        if (TimeLeft <= 0) HostEnd();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Running || World == null || !IsHost) return;
        foreach (var npc in World.Npcs)
            npc.HostTick(delta, this);
    }

    public Vector3? PlayerPosition(long id)
        => Players.TryGetValue(id, out var p) && IsInstanceValid(p) ? p.GlobalPosition : null;

    // ================================================================== world sync

    private readonly Dictionary<int, Vector3> _propSent = new();
    private float _propFullResync;

    private void HostSyncWorld()
    {
        var npcPos = new Vector3[World.Npcs.Count];
        var npcYaw = new float[World.Npcs.Count];
        for (int i = 0; i < World.Npcs.Count; i++)
        {
            npcPos[i] = World.Npcs[i].GlobalPosition;
            npcYaw[i] = World.Npcs[i].Rotation.Y;
        }
        Rpc(MethodName.SyncNpcsRpc, npcPos, npcYaw);

        // Props: only send the ones that moved (plus a slow full resync), in packets that fit the MTU.
        _propFullResync -= 0.1f;
        bool full = _propFullResync <= 0;
        if (full) _propFullResync = 3f;
        var ids = new List<int>();
        var pos = new List<Vector3>();
        var rot = new List<Vector3>();
        foreach (var prop in World.Props)
        {
            var p = prop.GlobalPosition;
            if (!full && _propSent.TryGetValue(prop.Index, out var last) && last.DistanceSquaredTo(p) < 0.0001f && prop.Sleeping)
                continue;
            _propSent[prop.Index] = p;
            ids.Add(prop.Index);
            pos.Add(p);
            rot.Add(prop.GlobalRotation);
            if (ids.Count == 40)
            {
                Rpc(MethodName.SyncPropsRpc, ids.ToArray(), pos.ToArray(), rot.ToArray());
                ids.Clear(); pos.Clear(); rot.Clear();
            }
        }
        if (ids.Count > 0)
            Rpc(MethodName.SyncPropsRpc, ids.ToArray(), pos.ToArray(), rot.ToArray());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 1)]
    private void SyncNpcsRpc(Vector3[] npcPos, float[] npcYaw)
    {
        if (World == null) return;
        for (int i = 0; i < Math.Min(npcPos.Length, World.Npcs.Count); i++)
            World.Npcs[i].ApplyNet(npcPos[i], npcYaw[i]);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 3)]
    private void SyncPropsRpc(int[] ids, Vector3[] propPos, Vector3[] propRot)
    {
        if (World == null) return;
        for (int i = 0; i < ids.Length; i++)
            if (ids[i] >= 0 && ids[i] < World.Props.Count)
                World.Props[ids[i]].ApplyNet(propPos[i], propRot[i]);
    }

    // ================================================================== per-second simulation (host)

    private void HostSecondTick()
    {
        var security = Security;
        var ids = Scores.Keys.ToList();

        foreach (var id in ids)
        {
            var s = Scores[id];
            s.Heat = Mathf.Max(0, s.Heat - Tuning.HeatDecayPerSec);
            s.StunLeft = Mathf.Max(0, s.StunLeft - 1f);

            if (s.BanLeft > 0)
            {
                s.BanLeft = Mathf.Max(0, s.BanLeft - 1f);
                s.Viewers = Mathf.Lerp(s.Viewers, 0, 0.5f);
                if (s.BanLeft <= 0) Notify(id, "unbanned", "Your ban is over. You're back live!");
                continue;
            }

            s.Hype = Mathf.MoveToward(s.Hype, 0, Tuning.HypeDecayPerSec);
            s.Collab = HostCollabCheck(id);
            float target = (Tuning.BaseViewers + s.Followers * Tuning.ViewersPerFollower) * (1f + s.Hype)
                           * (s.Collab ? Tuning.CollabViewerMult : 1f);
            s.Viewers = Mathf.Lerp(s.Viewers, Mathf.Max(0, target), Tuning.ViewerLerpPerSec);
            s.Followers = Mathf.Max(0, s.Followers + s.Viewers * Tuning.FollowRate * (s.Hype + Tuning.HypeOffset));
        }

        // Security target selection
        if (security != null)
        {
            if (security.ChaseTarget != 0)
            {
                var t = security.ChaseTarget;
                if (!Scores.TryGetValue(t, out var ts) || ts.Heat < Tuning.HeatChaseThreshold * 0.4f || ts.BanLeft > 0 || ts.StunLeft > 0)
                {
                    security.ChaseTarget = 0;
                    if (ts != null)
                    {
                        ts.Chased = false;
                        Notify(t, "escaped", "Officer Dobbs lost interest in you.");
                    }
                }
            }
            if (security.ChaseTarget == 0)
            {
                var suspect = Scores.Values.Where(s => s.Heat >= Tuning.HeatChaseThreshold && s.BanLeft <= 0 && s.StunLeft <= 0)
                    .OrderByDescending(s => s.Heat).FirstOrDefault();
                if (suspect != null)
                {
                    security.ChaseTarget = suspect.Id;
                    suspect.Chased = true;
                    Notify(suspect.Id, "security_chase", "Officer Dobbs is chasing you! Get away before he catches you.");
                    HostFeed($"Security is chasing {suspect.Name}!");
                }
            }
        }

        // NPC grudges fade slowly
        foreach (var npc in World.Npcs)
            foreach (var k in npc.Grudge.Keys.ToList())
                npc.Grudge[k] = Mathf.Max(0, npc.Grudge[k] - Tuning.GrudgeDecayPerSec);

        _director?.Tick(1f, Scores.Count);
        Rpc(MethodName.SyncScoresRpc, JsonUtil.ToJson(Scores.Values.ToList()), TimeLeft);
    }

    private bool HostCollabCheck(long id)
    {
        var p = PlayerPosition(id);
        if (!p.HasValue) return false;
        bool any = false;
        foreach (var (otherId, other) in Scores)
        {
            if (otherId == id || other.BanLeft > 0) continue;
            var q = PlayerPosition(otherId);
            if (!q.HasValue) continue;
            var key = id < otherId ? (id, otherId) : (otherId, id);
            if (p.Value.DistanceTo(q.Value) <= Tuning.CollabRange)
            {
                any = true;
                if (_collabPairs.Add(key))
                {
                    Notify(id, "collab", $"You're doing a collab with {NetworkManager.Instance.NameOf(otherId)}!");
                    Notify(otherId, "collab", $"You're doing a collab with {NetworkManager.Instance.NameOf(id)}!");
                }
            }
            else if (p.Value.DistanceTo(q.Value) > Tuning.CollabRange * 1.5f)
            {
                _collabPairs.Remove(key);
            }
        }
        return any;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncScoresRpc(string json, float timeLeft)
    {
        if (!IsHost)
        {
            Scores.Clear();
            foreach (var s in JsonUtil.FromJson<List<PlayerScore>>(json))
                Scores[s.Id] = s;
            TimeLeft = timeLeft;
        }
        ScoresUpdated?.Invoke();
    }

    // ================================================================== havoc (host)

    private void HostEvaluateHavoc()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        foreach (var prop in World.Props)
        {
            if (prop.EvalAt < 0 || now < prop.EvalAt) continue;
            prop.EvalAt = -1;
            if (prop.GlobalPosition.DistanceTo(prop.ShoveStartPos) < 0.7f && !prop.IsTipped) continue;
            HostOnHavoc(prop.LastShover, prop);
        }
    }

    private void HostOnHavoc(long shover, Prop prop)
    {
        if (!Scores.TryGetValue(shover, out var s)) return;
        var zone = World.ZoneAt(prop.GlobalPosition);
        float heat = prop.HavocValue * zone.HavocMultiplier;
        var sec = Security;
        if (sec != null && sec.GlobalPosition.DistanceTo(prop.GlobalPosition) < Tuning.SecurityAwarenessRange)
            heat += Tuning.HeatNearSecurityBonus;
        s.Heat += heat;
        if (s.BanLeft <= 0) s.Followers += Tuning.HavocFollowerBonus;

        string name = NetworkManager.Instance.NameOf(shover);
        foreach (var npc in World.Npcs)
        {
            if (npc.GlobalPosition.DistanceTo(prop.GlobalPosition) > 5f) continue;
            npc.Grudge[shover] = npc.GrudgeAgainst(shover) + Tuning.GrudgeNearbyHavoc;
            HostAddMemory(npc, $"{name} (a streamer) knocked over a {prop.Label} right next to you.");
        }
        Notify(shover, "havoc", $"You knocked over a {prop.Label} in {zone.Name}.", prop.Index);
    }

    private void HostSecurityCatch()
    {
        var sec = Security;
        if (sec == null || sec.ChaseTarget == 0) return;
        var p = PlayerPosition(sec.ChaseTarget);
        if (p.HasValue && p.Value.DistanceTo(sec.GlobalPosition) <= Tuning.SecurityCatchRange)
            HostEject(sec.ChaseTarget, sec);
    }

    private void HostEject(long id, Npc guard)
    {
        if (!Scores.TryGetValue(id, out var s)) return;
        guard.ChaseTarget = 0;
        s.Chased = false;
        s.Heat = 0;
        s.StunLeft = Tuning.EjectStunSeconds + 3f;
        s.Strikes++;
        var point = World.EjectPoints[_rng.RandiRange(0, World.EjectPoints.Count - 1)];
        if (Players.TryGetValue(id, out var player))
            player.SendTeleportAndStun(point, Tuning.EjectStunSeconds);

        string name = NetworkManager.Instance.NameOf(id);
        guard.StartTalk(id, 3f);
        var lines = new[] { "You're outta here, streamer!", "Stream's over, pal. Move along!", "Not on my watch!", "Case closed. Scram!" };
        Rpc(MethodName.NpcSaidRpc, guard.Index, lines[_rng.RandiRange(0, lines.Length - 1)], id);
        HostAddMemory(guard, $"You caught and threw out {name}, a troublemaking streamer.");
        guard.Grudge[id] = guard.GrudgeAgainst(id) + 0.3f;

        if (s.Strikes >= Tuning.StrikesForBan)
        {
            s.Strikes = 0;
            s.BanLeft = Tuning.StreamBanSeconds;
            s.Followers *= 1f - Tuning.BanFollowerPenalty;
            Notify(id, "banned", $"Three strikes! Your stream got banned for {Tuning.StreamBanSeconds:0} seconds and you lost followers.");
            HostFeed($"{name}'s stream got BANNED!");
        }
        else
        {
            Notify(id, "ejected", $"Officer Dobbs threw you out! Strike {s.Strikes}/{Tuning.StrikesForBan}.");
            HostFeed($"{name} got thrown out by security (strike {s.Strikes}).");
        }
    }

    // ================================================================== client -> host requests

    private void ToHost(StringName method, params Variant[] args)
    {
        if (!NetworkManager.Instance.IsOnline) return;
        if (Multiplayer.IsServer()) Call(method, args);
        else RpcId(1, method, args);
    }

    private long Sender()
    {
        long s = Multiplayer.GetRemoteSenderId();
        return s == 0 ? 1 : s;
    }

    public void RequestShoveProp(int index, Vector3 dir) => ToHost(MethodName.ShovePropRpc, index, dir);
    public void RequestShoveNpc(int index, Vector3 dir) => ToHost(MethodName.ShoveNpcRpc, index, dir);
    public void RequestShovePlayer(long target, Vector3 dir) => ToHost(MethodName.ShovePlayerRpc, target, dir);
    public void ReportHype(float hype) => ToHost(MethodName.ReportHypeRpc, hype);
    public void ReportChallengeComplete(int id, string evidence) => ToHost(MethodName.ChallengeCompleteRpc, id, evidence);
    public void RequestNpcTalk(int npc) => ToHost(MethodName.NpcTalkRpc, npc);
    public void RequestAddNpcMemory(int npc, string note) => ToHost(MethodName.AddNpcMemoryRpc, npc, note);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShovePropRpc(int index, Vector3 dir)
    {
        if (!IsHost || World == null || index < 0 || index >= World.Props.Count) return;
        long who = Sender();
        var prop = World.Props[index];
        var pos = PlayerPosition(who);
        if (!pos.HasValue || pos.Value.DistanceTo(prop.GlobalPosition) > 4f) return;
        dir = (dir with { Y = 0 }).Normalized();
        prop.Sleeping = false;
        prop.ApplyCentralImpulse((dir * Tuning.ShovePropSpeed + Vector3.Up * 1.5f) * prop.Mass);
        prop.ApplyTorqueImpulse(Vector3.Up.Cross(dir) * prop.Mass * 0.6f);
        prop.LastShover = who;
        prop.ShoveStartPos = prop.GlobalPosition;
        prop.EvalAt = Time.GetTicksMsec() / 1000.0 + 1.5;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShoveNpcRpc(int index, Vector3 dir)
    {
        if (!IsHost || World == null || index < 0 || index >= World.Npcs.Count) return;
        long who = Sender();
        if (!Scores.TryGetValue(who, out var s)) return;
        var npc = World.Npcs[index];
        var pos = PlayerPosition(who);
        if (!pos.HasValue || pos.Value.DistanceTo(npc.GlobalPosition) > 4f) return;

        npc.Knock((dir with { Y = 0 }).Normalized() * Tuning.ShoveNpcKnockback);
        s.Heat += Tuning.HeatShoveNpc;
        var sec = Security;
        if (npc.IsSecurity) s.Heat = Mathf.Max(s.Heat, Tuning.HeatChaseThreshold + 1f);
        else if (sec != null && sec.GlobalPosition.DistanceTo(npc.GlobalPosition) < Tuning.SecurityAwarenessRange)
            s.Heat += Tuning.HeatNearSecurityBonus;
        if (s.BanLeft <= 0) s.Followers += Tuning.HavocFollowerBonus;

        npc.Grudge[who] = npc.GrudgeAgainst(who) + Tuning.GrudgeShove;
        HostAddMemory(npc, $"{NetworkManager.Instance.NameOf(who)} (a streamer) shoved you while filming you.");
        Notify(who, "npc_shoved", $"You shoved {npc.DisplayName}.", index);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShovePlayerRpc(long target, Vector3 dir)
    {
        if (!IsHost) return;
        long who = Sender();
        if (who == target || !Players.TryGetValue(target, out var victim)) return;
        var pos = PlayerPosition(who);
        if (!pos.HasValue || pos.Value.DistanceTo(victim.GlobalPosition) > 4f) return;

        victim.SendKnockback((dir with { Y = 0 }).Normalized() * Tuning.ShovePlayerKnockback + Vector3.Up * 3f);
        if (Scores.TryGetValue(who, out var a) && a.BanLeft <= 0) a.Followers += Tuning.PlayerShoveBonus;
        if (Scores.TryGetValue(target, out var b)) b.Followers = Mathf.Max(0, b.Followers - Tuning.PlayerShovedPenalty);
        string wn = NetworkManager.Instance.NameOf(who), tn = NetworkManager.Instance.NameOf(target);
        Notify(who, "shoved_player", $"You shoved {tn} on stream.");
        Notify(target, "got_shoved", $"{wn} shoved you on stream!");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReportHypeRpc(float hype)
    {
        if (!IsHost || !Scores.TryGetValue(Sender(), out var s) || s.BanLeft > 0) return;
        s.Hype = Mathf.Lerp(s.Hype, Mathf.Clamp(hype, -1f, 1f), 0.6f);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ChallengeCompleteRpc(int id, string evidence)
    {
        if (!IsHost || _director == null) return;
        HostAwardChallenge(Sender(), id, evidence);
    }

    private void HostAwardChallenge(long who, int id, string evidence)
    {
        int rank = _director.TryComplete(who, id);
        if (rank <= 0 || !Scores.TryGetValue(who, out var s)) return;
        int bonus = Tuning.ChallengeRewards[Math.Min(rank - 1, Tuning.ChallengeRewards.Length - 1)];
        s.Followers += bonus;
        s.ChallengesWon++;
        s.Hype = Mathf.Max(s.Hype, 0.8f);
        Rpc(MethodName.ChallengeCompletedRpc, who, rank, bonus, ContentFilter.Clean(Truncate(evidence ?? "", 120)));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void NpcTalkRpc(int index)
    {
        if (!IsHost || World == null || index < 0 || index >= World.Npcs.Count) return;
        World.Npcs[index].StartTalk(Sender(), 10f);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void AddNpcMemoryRpc(int index, string note)
    {
        if (!IsHost || World == null || index < 0 || index >= World.Npcs.Count) return;
        HostAddMemory(World.Npcs[index], ContentFilter.Clean(Truncate(note, 160)));
    }

    private void HostAddMemory(Npc npc, string note)
    {
        npc.Memories.Add(note);
        while (npc.Memories.Count > Tuning.MaxNpcMemories) npc.Memories.RemoveAt(0);
        var grudgeIds = npc.Grudge.Keys.ToArray();
        var grudgeVals = grudgeIds.Select(k => npc.Grudge[k]).ToArray();
        Rpc(MethodName.NpcMemoryRpc, npc.Index, npc.Memories.ToArray(), grudgeIds, grudgeVals);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void NpcMemoryRpc(int index, string[] memories, long[] grudgeIds, float[] grudgeVals)
    {
        if (World == null || index < 0 || index >= World.Npcs.Count) return;
        var npc = World.Npcs[index];
        npc.Memories.Clear();
        npc.Memories.AddRange(memories);
        npc.Grudge.Clear();
        for (int i = 0; i < Math.Min(grudgeIds.Length, grudgeVals.Length); i++)
            npc.Grudge[grudgeIds[i]] = grudgeVals[i];
    }

    // ================================================================== speech broadcasts (any peer)

    public void BroadcastNpcSaid(int npc, string text, long toPeer) => Rpc(MethodName.NpcSaidRpc, npc, text, toPeer);

    public void BroadcastPlayerSaid(long peer, string text) => Rpc(MethodName.PlayerSaidRpc, peer, text);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void NpcSaidRpc(int index, string text, long toPeer)
    {
        if (World == null || index < 0 || index >= World.Npcs.Count) return;
        text = ContentFilter.Clean(Truncate(text, 260));
        var npc = World.Npcs[index];
        var me = PlayerPosition(LocalId);
        bool nearby = me.HasValue && me.Value.DistanceTo(npc.GlobalPosition) < 18f;
        npc.Say(text, nearby);
        if (IsHost) npc.StartTalk(toPeer, 4f);
        NpcSpoke?.Invoke(index, text, toPeer);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void PlayerSaidRpc(long peer, string text)
    {
        text = ContentFilter.Clean(Truncate(text, 260));
        if (Players.TryGetValue(peer, out var p)) p.ShowBubble(text);
        PlayerSpoke?.Invoke(peer, text);
    }

    // ================================================================== notifications & feed

    private void Notify(long peer, string kind, string text, int data = -1)
    {
        if (peer == LocalId) NotifyRpc(kind, text, data);
        else if (NetworkManager.Instance.Roster.ContainsKey(peer)) RpcId(peer, MethodName.NotifyRpc, kind, text, data);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void NotifyRpc(string kind, string text, int data)
    {
        GD.Print($"[Notify {LocalId}] {kind}: {text}");
        Notified?.Invoke(kind, text, data);
    }

    public void HostFeed(string text) => Rpc(MethodName.FeedRpc, text);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void FeedRpc(string text)
    {
        GD.Print($"[Feed] {text}");
        Feed?.Invoke(text);
    }

    // ================================================================== challenges

    private void OnLiveChat(LiveChatMessage msg)
    {
        if (!IsHost) return;
        if (msg.Platform == "Debug" && msg.Text.StartsWith('/'))
        {
            HostDebugCommand(msg.Text);
            return;
        }
        if (_director != null) _director.OnChat(msg);
        else if (msg.Text.TrimStart().StartsWith("!challenge", StringComparison.OrdinalIgnoreCase))
        {
            _preMatchIdeas.RemoveAll(m => m.Platform == msg.Platform && m.UserId == msg.UserId);
            _preMatchIdeas.Add(msg);
            if (_preMatchIdeas.Count > 50) _preMatchIdeas.RemoveAt(0);
            GD.Print($"[LiveChat] Saved challenge idea for the next match from {msg.User} ({msg.Platform})");
        }
    }

    private void HostDebugCommand(string cmd)
    {
        var parts = cmd.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        switch (parts[0].ToLowerInvariant())
        {
            case "/vote":
                _director?.ForceVote();
                break;
            case "/award" when parts.Length > 1 && _director?.Active != null:
                var p = NetworkManager.Instance.Roster.Values.FirstOrDefault(r => r.Name.Equals(parts[1].Trim(), StringComparison.OrdinalIgnoreCase));
                if (p != null) HostAwardChallenge(p.Id, _director.Active.Id, "Awarded by the host");
                break;
            case "/end":
                TimeLeft = 0;
                break;
        }
    }

    public void HostAnnounceSubmission(string user, string text, string platform) => Rpc(MethodName.SubmissionRpc, user, text, platform);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SubmissionRpc(string user, string text, string platform) => FeedRpc($"[{platform}] {user} submitted: {text}");

    public void HostBroadcastVoteStart(List<Challenge> options, float seconds)
        => Rpc(MethodName.VoteStartRpc, JsonUtil.ToJson(options), seconds);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void VoteStartRpc(string optionsJson, float seconds)
    {
        ChallengePhase = ChallengePhase.Voting;
        VoteOptions = JsonUtil.FromJson<List<Challenge>>(optionsJson);
        VoteCounts = new int[VoteOptions.Count];
        GD.Print($"[Feed] Vote started: {string.Join(" | ", VoteOptions.Select(o => o.Text))}");
        ActiveChallenge = null;
        ChallengeTimeLeft = seconds;
        ChallengeFinishers.Clear();
        ChallengeChanged?.Invoke();
    }

    public void HostBroadcastVoteCounts(int[] counts, float timeLeft) => Rpc(MethodName.VoteCountsRpc, counts, timeLeft);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void VoteCountsRpc(int[] counts, float timeLeft)
    {
        VoteCounts = counts;
        ChallengeTimeLeft = timeLeft;
        ChallengeChanged?.Invoke();
    }

    public void HostBroadcastChallengeActive(Challenge c, float seconds, int votes)
        => Rpc(MethodName.ChallengeActiveRpc, JsonUtil.ToJson(c), seconds, votes);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ChallengeActiveRpc(string json, float seconds, int votes)
    {
        ChallengePhase = ChallengePhase.Active;
        ActiveChallenge = JsonUtil.FromJson<Challenge>(json);
        ChallengeTimeLeft = seconds;
        ChallengeFinishers.Clear();
        FeedRpc($"NEW CHALLENGE ({votes} votes): {ActiveChallenge.Text}");
        ChallengeChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ChallengeCompletedRpc(long peer, int rank, int bonus, string evidence)
    {
        ChallengeFinishers.Add(peer);
        string ord = rank switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{rank}th" };
        FeedRpc($"{NetworkManager.Instance.NameOf(peer)} completed the challenge {ord}! +{bonus} followers");
        if (peer == LocalId) Notified?.Invoke("challenge_done", $"Challenge complete ({ord})! +{bonus} followers. {evidence}", rank);
        ChallengeChanged?.Invoke();
    }

    public void HostBroadcastChallengeEnded() => Rpc(MethodName.ChallengeEndedRpc);

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ChallengeEndedRpc()
    {
        if (ActiveChallenge != null) FeedRpc("Challenge over.");
        ResetChallengeMirror();
        ChallengeChanged?.Invoke();
    }

    private void ResetChallengeMirror()
    {
        ChallengePhase = ChallengePhase.Idle;
        VoteOptions = new List<Challenge>();
        VoteCounts = Array.Empty<int>();
        ActiveChallenge = null;
        ChallengeFinishers.Clear();
    }

    public int ChallengePoolSize => _director?.PoolSize ?? _preMatchIdeas.Count;
    public float NextChallengeIn => _director?.Phase == ChallengePhase.Idle ? _director.Timer : 0f;

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];
}
