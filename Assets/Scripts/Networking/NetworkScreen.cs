using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Multiplayer;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class NetworkScreen : MonoBehaviour
{
    public TMP_InputField ipField;

    public string playerName;

    public TMP_Text statusText;

    public Transform listParent;
    public UnityEvent onSignIn;
    public NetworkListRow rowPrefab;

    public GameObject lobbiesPanel;

    private Lobby _hostLoby;

    private void Awake()
    {
        // Recover UI references when a prefab override was not preserved by
        // the Unity-version upgrade. The scene objects keep stable names.
        if (statusText == null)
        {
            statusText = GetComponentsInChildren<TMP_Text>(true)
                .FirstOrDefault(textComponent => textComponent.gameObject.name == "StatusText");
        }

        if (listParent == null)
        {
            listParent = GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(child => child.name == "List");
        }

        if (lobbiesPanel == null)
        {
            var panel = GetComponentsInChildren<Transform>(true)
                .FirstOrDefault(child => child.name == "ClientPanel");
            lobbiesPanel = panel != null ? panel.gameObject : null;
        }
    }

    void SetStatus(string s)
    {
        Debug.Log(s);
        if (statusText != null)
        {
            statusText.text = s;
        }
        else
        {
            Debug.LogWarning("NetworkScreen.statusText is not assigned; status message was only written to the Console.");
        }
    }

    void HandleException(Exception e)
    {
        Debug.LogException(e);
        SetStatus(e.Message);
    }

    async void Start()
    {
        try
        {
            SetupNetworkLogging();

            SetStatus("Init UGS");
            await UnityServices.InitializeAsync();

            SetStatus("Signing in...");
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            playerName = await AuthenticationService.Instance.GetPlayerNameAsync();

            SetStatus($"Signed in as {playerName}");
            if (onSignIn != null)
            {
                onSignIn.Invoke();
            }
        }
        catch (Exception ex)
        {
            HandleException(ex);
        }
    }

    private void OnDisable()
    {
        if (_hostLoby != null) LobbyService.Instance.DeleteLobbyAsync(_hostLoby.Id);
    }

    private static void SetupNetworkLogging()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null)
        {
            Debug.LogError("NetworkScreen could not find NetworkManager.Singleton.");
            return;
        }

        nm.NetworkConfig.EnableNetworkLogs = true;
        nm.OnClientConnectedCallback += clientId =>
        {
            Debug.Log($"Client connected: {clientId}");
        };

        nm.OnClientDisconnectCallback += clientId =>
        {
            Debug.LogError($"Client disconnected: {clientId}");
        };

        nm.OnTransportFailure += () =>
        {
            Debug.LogError("Transport failure (Relay / UTP failed)");
        };
    }

    public async void StartHost()
    {
        try
        {
            SetStatus("Fetching regions...");
            var regions = await RelayService.Instance.ListRegionsAsync();
            var region = regions.First(rr => rr.Id == "asia-southeast1");
            
            SetStatus("Creating relay for asia-southeast1...");
            var alloc = await RelayService.Instance.CreateAllocationAsync(2, region.Id);
            
            SetStatus("Getting relay join code...");
            var joinCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(alloc.ToRelayServerData(RelayProtocol.WSS));
            transport.UseWebSockets = true;
            var connect = NetworkManager.Singleton.StartHost();
            if (!connect) throw new Exception("Failed to start host");

            CreateLobbyOptions options = new CreateLobbyOptions
            {
                IsPrivate = false,
                Data = new()
                {
                    { "relay", new DataObject(DataObject.VisibilityOptions.Public, joinCode) }
                }
            };
            SetStatus("Creating lobby...");
            var lobbyName = $"{playerName}'s Lobby";
            _hostLoby = await LobbyService.Instance.CreateLobbyAsync(lobbyName, 2, options);
            SetStatus($"{lobbyName} created");
            StartCoroutine(HeartbeatHostLobby());
        }
        catch (Exception ex)
        {
            HandleException(ex);
        }
    }

    private IEnumerator HeartbeatHostLobby()
    {
        var delay = new WaitForSecondsRealtime(5.0f);
        while (_hostLoby != null)
        {
            LobbyService.Instance.SendHeartbeatPingAsync(_hostLoby.Id);
            yield return delay;
        }
    }

    public async void QueryLobbies()
    {
        try {
            SetStatus("Finding lobbies...");
            try
            {
                var lobbies = await NetworkScreen.QueryLobbiesAsync();
                RebuildList(lobbies.Results);
            }
            catch (LobbyServiceException e)
            {
                Debug.LogException(e);
                SetStatus(e.Message);
            }
        }
        catch (Exception ex)
        {
            HandleException(ex);
        }
    }

    private static async Task<QueryResponse> QueryLobbiesAsync()
    {
        QueryLobbiesOptions options = new QueryLobbiesOptions()
        {
            Count = 5,
            Filters = new List<QueryFilter>()
            {
                new(
                    field: QueryFilter.FieldOptions.AvailableSlots,
                    op: QueryFilter.OpOptions.GT,
                    value: "0")
            },
            Order = new List<QueryOrder>()
            {
                new QueryOrder(
                    asc: false,
                    field: QueryOrder.FieldOptions.Created)
            }
        };
        QueryResponse lobbies = await LobbyService.Instance.QueryLobbiesAsync(options);
        return lobbies;
    }
    
    void RebuildList(List<Lobby> lobbies)
    {
        if (listParent == null)
        {
            Debug.LogError("NetworkScreen.listParent is not assigned.");
            SetStatus($"Found {lobbies.Count} lobbies");
            return;
        }

        for (var i = listParent.childCount - 1; i >= 0; i--)
        {
            Destroy(listParent.GetChild(i).gameObject);
        }
        SetStatus($"Found {lobbies.Count} lobbies");

        foreach (var lobby in lobbies)
        {
            if (rowPrefab == null)
            {
                Debug.LogError("NetworkScreen.rowPrefab is not assigned.");
                return;
            }

            var row = Instantiate(rowPrefab, listParent);
            row.label.text = lobby.Name;
            row.button.onClick.AddListener(() =>
            {
                ConnectToLobby(lobby);
            });
        }
    }

    private async void ConnectToLobby(Lobby lobby)
    {
        if (lobbiesPanel != null)
        {
            lobbiesPanel.SetActive(false);
        }

        try
        {
            SetStatus("Joining lobby...");
            var join = await LobbyService.Instance.JoinLobbyByIdAsync(lobby.Id);
            var fresh = await LobbyService.Instance.GetLobbyAsync(lobby.Id);
            var relayCode = fresh.Data["relay"].Value;
            SetStatus("Getting relay join code...");
            var alloc = await RelayService.Instance.JoinAllocationAsync(relayCode);
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(alloc.ToRelayServerData(RelayProtocol.WSS));
            transport.UseWebSockets = true;
            var connect = NetworkManager.Singleton.StartClient();
            if (!connect) throw new Exception("StartClient() failed");
            SetStatus("Starting client...");
        }
        catch (Exception ex)
        {
            if (lobbiesPanel != null)
            {
                lobbiesPanel.SetActive(true);
            }
            HandleException(ex);
        }
    }

    public void ConnectByIp()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || ipField == null)
        {
            HandleException(new InvalidOperationException("Local IP connection is not configured in this scene."));
            return;
        }

        var utp = nm.GetComponent<UnityTransport>();
        if (utp == null)
        {
            HandleException(new InvalidOperationException("UnityTransport is missing from NetworkManager."));
            return;
        }

        utp.ConnectionData.Address = ipField.text;

        nm.StartClient();  
    }

    public async void StartAI()
    {
        // need to start relay to enable single player hosting in WebGL
        
        try
        {
            NetworkManager.Singleton.OnServerStarted += () => 
            {
                var ai = Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab);
                var np = ai.GetComponent<NetworkPlayer>();
                np.IsAi = true;
                ai.GetComponent<NetworkObject>().Spawn();
            };
            
            SetStatus("Fetching regions...");
            var regions = await RelayService.Instance.ListRegionsAsync();
            var region = regions.First(rr => rr.Id == "asia-southeast1");
            
            SetStatus("Creating relay for asia-southeast1...");
            var alloc = await RelayService.Instance.CreateAllocationAsync(2, region.Id);
            
            SetStatus("Getting relay join code...");
            var joinCode = await RelayService.Instance.GetJoinCodeAsync(alloc.AllocationId);

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(alloc.ToRelayServerData(RelayProtocol.WSS));
            transport.UseWebSockets = true;
            var connect = NetworkManager.Singleton.StartHost();
            if (!connect) throw new Exception("Failed to start host");
        }
        catch (Exception ex)
        {
            HandleException(ex);
        }
    }
}
