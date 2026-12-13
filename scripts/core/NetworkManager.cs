using Godot;
using System;
using System.Collections.Generic;

namespace IronfallGodot.Core;

public partial class NetworkManager : Node
{
    public static NetworkManager Instance { get; private set; } = null!;

    public const int DefaultPort = 7777;
    public bool IsOnline { get; private set; }
    public bool IsHost => !IsOnline || Multiplayer.IsServer();
    public int LocalPeerId => IsOnline ? Multiplayer.GetUniqueId() : 1;

    public readonly Dictionary<long, RemotePlayerState> RemotePlayers = new();

    public event Action<string>? ConnectionStatusChanged;
    public event Action<long, RemotePlayerState>? RemotePlayerUpdated;
    public event Action<string, string, float, float, float, float>? RemoteStructurePlaced;
    public event Action<string, string, string>? RemoteChatReceived;

    public class RemotePlayerState
    {
        public long PeerId { get; set; }
        public string Name { get; set; } = "Выживший";
        public Vector3 Position { get; set; }
        public float Yaw { get; set; }
        public float Pitch { get; set; }
        public bool Crouching { get; set; }
        public string HeldItemId { get; set; } = "rock";
    }

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public void StartSingleplayer()
    {
        Disconnect();
        IsOnline = false;
        ConnectionStatusChanged?.Invoke("solo");
    }

    public Error HostServer(int port = DefaultPort, int maxClients = 32)
    {
        Disconnect();
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateServer(port, maxClients);
        if (err != Error.Ok)
        {
            ConnectionStatusChanged?.Invoke($"host_error:{err}");
            return err;
        }
        Multiplayer.MultiplayerPeer = peer;
        IsOnline = true;
        ConnectionStatusChanged?.Invoke("hosting");
        return Error.Ok;
    }

    public Error JoinServer(string host, int port = DefaultPort)
    {
        Disconnect();
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(host, port);
        if (err != Error.Ok)
        {
            ConnectionStatusChanged?.Invoke($"join_error:{err}");
            return err;
        }
        Multiplayer.MultiplayerPeer = peer;
        IsOnline = true;
        ConnectionStatusChanged?.Invoke("connecting");
        return Error.Ok;
    }

    public void Disconnect()
    {
        if (Multiplayer.MultiplayerPeer != null)
        {
            Multiplayer.MultiplayerPeer.Close();
            Multiplayer.MultiplayerPeer = null;
        }
        RemotePlayers.Clear();
        IsOnline = false;
    }

    private void OnPeerConnected(long id)
    {
        GD.Print($"[Net] Peer connected: {id}");
        RemotePlayers[id] = new RemotePlayerState { PeerId = id, Name = $"Survivor_{id}" };
    }

    private void OnPeerDisconnected(long id)
    {
        GD.Print($"[Net] Peer disconnected: {id}");
        RemotePlayers.Remove(id);
    }

    private void OnConnectedToServer()
    {
        GD.Print("[Net] Connected to host.");
        ConnectionStatusChanged?.Invoke("connected");
    }

    private void OnConnectionFailed()
    {
        GD.PushWarning("[Net] Connection failed.");
        ConnectionStatusChanged?.Invoke("failed");
        Disconnect();
    }

    private void OnServerDisconnected()
    {
        GD.PushWarning("[Net] Server disconnected.");
        ConnectionStatusChanged?.Invoke("disconnected");
        Disconnect();
    }

    public void BroadcastPlayerTransform(Vector3 pos, float yaw, float pitch, bool crouch, string heldItemId)
    {
        if (!IsOnline) return;
        Rpc(MethodName.RpcSyncPlayerTransform, GameConfig.Instance.Current.PlayerName, pos, yaw, pitch, crouch, heldItemId);
    }

    public void BroadcastChat(string channel, string text)
    {
        string sender = GameConfig.Instance.Current.PlayerName;
        if (!IsOnline)
        {
            EventBus.Instance.EmitChatMessage(sender, channel, text);
            return;
        }
        Rpc(MethodName.RpcChatMessage, sender, channel, text);
    }

    public void BroadcastStructurePlaced(string id, string type, float x, float y, float z, float rotY)
    {
        if (!IsOnline) return;
        Rpc(MethodName.RpcStructurePlaced, id, type, x, y, z, rotY);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcSyncPlayerTransform(string name, Vector3 pos, float yaw, float pitch, bool crouch, string heldItemId)
    {
        long sender = Multiplayer.GetRemoteSenderId();
        if (!RemotePlayers.TryGetValue(sender, out var state))
        {
            state = new RemotePlayerState { PeerId = sender };
            RemotePlayers[sender] = state;
        }
        state.Name = name;
        state.Position = pos;
        state.Yaw = yaw;
        state.Pitch = pitch;
        state.Crouching = crouch;
        state.HeldItemId = heldItemId;
        RemotePlayerUpdated?.Invoke(sender, state);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcChatMessage(string sender, string channel, string text)
    {
        RemoteChatReceived?.Invoke(sender, channel, text);
        EventBus.Instance.EmitChatMessage(sender, channel, text);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcStructurePlaced(string id, string type, float x, float y, float z, float rotY)
    {
        RemoteStructurePlaced?.Invoke(id, type, x, y, z, rotY);
    }
}
