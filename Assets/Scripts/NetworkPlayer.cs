using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

public partial class NetworkPlayer : NetworkBehaviour
{
    public UnityEvent onOwner;

    public GameObject hitPrefab;
    
    public PlayerController controller;

    public KnightInfo knightInfo;
    public PlayerInput localInput;
    public RemoteInputHandler remoteInput;

    [Header("Runtime Var")]
    public bool IsAi;
    
    public override void OnNetworkSpawn()
    {
        RegisterChatInstance();
        ChatPanel.EnsureOverlay();
        // Runs on server + clients when THIS object becomes spawned for that instance
        Debug.Log($"Spawned: {name} | IsServer={IsServer} IsOwner={IsOwner} OwnerClientId={OwnerClientId}");
        
        if (IsOwner)
        {
            if (IsAi)
            {
                knightInfo.SetupAi();
            }
            else
            {
                onOwner.Invoke();
                localInput.gameObject.SetActive(true);
                knightInfo.inputHandler = remoteInput;
            }
        } 
        else if (IsServer)
        {
            knightInfo.inputHandler = remoteInput;
        }
        
        var gc = FindFirstObjectByType<GameController>();
        if (gc) gc.RebuildPlayerList();
    }

    public void Respawn()
    {
        this.controller.Respawn();
    }

    public void SetChatInputBlocked(bool blocked)
    {
        if (!IsOwner)
        {
            return;
        }

        if (localInput != null)
        {
            localInput.enabled = !blocked;
        }

        var rpcInputs = GetComponentInChildren<RpcInputs>(true);
        if (rpcInputs != null)
        {
            rpcInputs.SetInputBlocked(blocked);
            if (blocked)
            {
                rpcInputs.ClearInputs();
            }
        }
    }

    [ClientRpc]
    public void SpawnHitClientRpc(Vector3 pos)
    {
        if (IsServer && IsHost) return;  // don't play hit prefab if on server
        
        Instantiate(hitPrefab, pos, Quaternion.identity);
    }

}
