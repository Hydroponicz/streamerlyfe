using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace StreamerLyfe;

public class PlayerInfo
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string LookJson { get; set; } = "";
    public bool Ready { get; set; }

    public Appearance Look => Appearance.FromJson(LookJson);
}

/// <summary>
/// Autoload "Net". ENet host/client, the lobby roster and appearance sync.
/// Topology: one player hosts (peer id 1), up to three others join by IP.
/// </summary>
public partial class NetworkManager : Node
{
    public const int MaxPlayers = 4;
    public const string ProtocolVersion = "0.1.0";

    public static NetworkManager Instance { get; private set; }

    public readonly Dictionary<long, PlayerInfo> Roster = new();

    public event Action RosterChanged;
    public event Action Connected;
    public event Action<string> Disconnected;
    public event Action LobbyReturned;
    public event Action<long> PeerLeft;

    public bool IsOnline { get; private set; }
    public bool IsHost => IsOnline && Multiplayer.IsServer();
    public long LocalId => Multiplayer.GetUniqueId();
    public bool InMatch { get; set; }
    public Appearance LocalLook { get; private set; } = Appearance.Random(new Random());

    private string _kickReason;

    public override void _Ready()
    {
        Instance = this;
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public PlayerInfo Get(long id) => Roster.TryGetValue(id, out var p) ? p : null;

    public string NameOf(long id) => Get(id)?.Name ?? $"Player{id}";

    public IEnumerable<PlayerInfo> OrderedRoster => Roster.Values.OrderBy(p => p.Id == 1 ? 0 : 1).ThenBy(p => p.Id);

    // ---------------------------------------------------------------- host / join / leave

    public Error Host(int port)
    {
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateServer(port, MaxPlayers - 1);
        if (err != Error.Ok)
            return err;
        Multiplayer.MultiplayerPeer = peer;
        IsOnline = true;
        InMatch = false;
        Roster.Clear();
        Roster[1] = new PlayerInfo { Id = 1, Name = CleanName(Settings.Current.PlayerName), LookJson = LocalLook.ToJson() };
        GD.Print($"[Net] Hosting on port {port}");
        Connected?.Invoke();
        RosterChanged?.Invoke();
        return Error.Ok;
    }

    public Error Join(string address, int port)
    {
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(address, port);
        if (err != Error.Ok)
            return err;
        Multiplayer.MultiplayerPeer = peer;
        _kickReason = null;
        GD.Print($"[Net] Connecting to {address}:{port}");
        return Error.Ok;
    }

    public void Leave()
    {
        if (Multiplayer.MultiplayerPeer is ENetMultiplayerPeer enet)
            enet.Close();
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        IsOnline = false;
        InMatch = false;
        Roster.Clear();
    }

    private void OnConnectedToServer()
    {
        IsOnline = true;
        GD.Print($"[Net] Connected as peer {LocalId}");
        RpcId(1, MethodName.RegisterPlayer, ProtocolVersion, Settings.Current.PlayerName, LocalLook.ToJson());
        Connected?.Invoke();
    }

    private void OnConnectionFailed()
    {
        Leave();
        Disconnected?.Invoke("Could not connect to the host.");
    }

    private void OnServerDisconnected()
    {
        var reason = _kickReason ?? "The host left the game.";
        Leave();
        Disconnected?.Invoke(reason);
    }

    private void OnPeerConnected(long id)
    {
        if (IsHost)
            GD.Print($"[Net] Peer {id} connected, waiting for registration");
    }

    private void OnPeerDisconnected(long id)
    {
        if (!IsOnline) return;
        Roster.Remove(id);
        GD.Print($"[Net] Peer {id} left");
        PeerLeft?.Invoke(id);
        if (IsHost)
            BroadcastRoster();
        else
            RosterChanged?.Invoke();
    }

    // ---------------------------------------------------------------- roster RPCs

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RegisterPlayer(string version, string name, string lookJson)
    {
        if (!Multiplayer.IsServer()) return;
        long sender = Multiplayer.GetRemoteSenderId();

        string reject = null;
        if (version != ProtocolVersion) reject = $"Version mismatch (host {ProtocolVersion}, you {version}).";
        else if (InMatch) reject = "A match is already in progress.";
        else if (Roster.Count >= MaxPlayers) reject = "The lobby is full.";
        if (reject != null)
        {
            RpcId(sender, MethodName.Kicked, reject);
            GetTree().CreateTimer(0.5).Timeout += () => Multiplayer.MultiplayerPeer?.DisconnectPeer((int)sender);
            return;
        }

        Roster[sender] = new PlayerInfo { Id = sender, Name = UniqueName(CleanName(name), sender), LookJson = lookJson };
        BroadcastRoster();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Kicked(string reason) => _kickReason = reason;

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void UpdatePlayer(string name, string lookJson, bool ready)
    {
        if (!Multiplayer.IsServer()) return;
        long sender = Multiplayer.GetRemoteSenderId();
        if (!Roster.TryGetValue(sender, out var p)) return;
        p.Name = UniqueName(CleanName(name), sender);
        p.LookJson = lookJson;
        p.Ready = ready;
        BroadcastRoster();
    }

    private void BroadcastRoster()
    {
        var json = JsonUtil.ToJson(Roster.Values.ToList());
        Rpc(MethodName.SyncRoster, json);
        RosterChanged?.Invoke();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void SyncRoster(string json)
    {
        var list = JsonUtil.FromJson<List<PlayerInfo>>(json);
        Roster.Clear();
        foreach (var p in list)
            Roster[p.Id] = p;
        RosterChanged?.Invoke();
    }

    /// <summary>Send this player's name, look and ready state to everyone (via the host).</summary>
    public void PushLocalPlayer(Appearance look, bool ready)
    {
        LocalLook = look;
        if (!IsOnline) return;
        if (IsHost)
        {
            var me = Roster[1];
            me.Name = CleanName(Settings.Current.PlayerName);
            me.LookJson = look.ToJson();
            me.Ready = ready;
            BroadcastRoster();
        }
        else
        {
            RpcId(1, MethodName.UpdatePlayer, Settings.Current.PlayerName, look.ToJson(), ready);
        }
    }

    public void SetLocalLook(Appearance look) => LocalLook = look;

    public bool AllReady => Roster.Count > 0 && Roster.Values.All(p => p.Id == 1 || p.Ready);

    // ---------------------------------------------------------------- back to lobby

    public void HostReturnToLobby()
    {
        if (!IsHost) return;
        Rpc(MethodName.GoToLobby);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void GoToLobby()
    {
        InMatch = false;
        foreach (var p in Roster.Values) p.Ready = false;
        LobbyReturned?.Invoke();
        RosterChanged?.Invoke();
    }

    // ---------------------------------------------------------------- helpers

    private static string CleanName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) name = "Streamer";
        if (name.Length > 16) name = name[..16];
        return ContentFilter.Clean(name);
    }

    private string UniqueName(string name, long forId)
    {
        string candidate = name;
        int n = 2;
        while (Roster.Values.Any(p => p.Id != forId && p.Name == candidate))
            candidate = $"{name}{n++}";
        return candidate;
    }
}
