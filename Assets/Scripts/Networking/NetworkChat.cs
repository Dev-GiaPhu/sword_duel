using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network transport for the all-chat. It lives on the player prefab so it is
/// available as soon as a client joins the match.
/// </summary>
public partial class NetworkPlayer
{
    public static NetworkPlayer ChatInstance { get; private set; }
    public static bool CurrentMatchReady { get; private set; }

    public static event Action<string, string> ChatMessageReceived;
    public static event Action<bool> MatchReadyChanged;

    private readonly NetworkVariable<bool> matchReady = new(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private void StartChatNetworking()
    {
        matchReady.OnValueChanged += OnMatchReadyChanged;
        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnectionChanged;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientConnectionChanged;
            RefreshMatchReady();
        }
    }

    private void OnClientConnectionChanged(ulong _) => RefreshMatchReady();

    private void RefreshMatchReady()
    {
        if (IsServer && NetworkManager.Singleton != null)
        {
            matchReady.Value = NetworkManager.Singleton.ConnectedClientsIds.Count >= 2;
        }
    }

    private void OnMatchReadyChanged(bool _, bool ready)
    {
        CurrentMatchReady = ready;
        MatchReadyChanged?.Invoke(ready);
    }

    public override void OnNetworkDespawn()
    {
        matchReady.OnValueChanged -= OnMatchReadyChanged;
        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnectionChanged;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientConnectionChanged;
        }

        if (ChatInstance == this)
        {
            ChatInstance = null;
            CurrentMatchReady = false;
        }

        base.OnNetworkDespawn();
    }

    private void RegisterChatInstance()
    {
        // Prefer the local player's object. A remote player can spawn first
        // while the local object is still being replicated.
        if (ChatInstance == null || IsOwner)
        {
            ChatInstance = this;
        }

        StartChatNetworking();
    }

    public void SendChatMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || !IsOwner || !IsSpawned)
        {
            return;
        }

        var cleanMessage = message.Trim();
        if (cleanMessage.Length > 480)
        {
            cleanMessage = cleanMessage.Substring(0, 480);
        }

        SubmitChatServerRpc(cleanMessage);
    }

    [ServerRpc]
    private void SubmitChatServerRpc(string message, ServerRpcParams rpcParams = default)
    {
        var sender = $"Player {rpcParams.Receive.SenderClientId + 1}";
        BroadcastChatClientRpc(sender, message);
    }

    [ClientRpc]
    private void BroadcastChatClientRpc(string sender, string message)
    {
        ChatMessageReceived?.Invoke(sender, message);
    }
}
