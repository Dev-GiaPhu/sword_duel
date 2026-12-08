using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class RpcInputs: NetworkBehaviour
{
    public PlayerControllerInput inputs = PlayerControllerInput.zero;
    private bool inputBlockedOnServer;
    
    public void OnMove(InputAction.CallbackContext context)
    {
        if (ChatPanel.IsChatOpen)
        {
            return;
        }
        OnMoveServerRpc(context.ReadValue<Vector2>());
    }
    
    public void OnLightAttack(InputAction.CallbackContext context)
    {
        var isPressed = context.ReadValueAsButton();
        if (ChatPanel.IsChatOpen || (isPressed && IsPointerOverUi()))
        {
            // Never swallow the release event. Doing so leaves the server with
            // isAttack=true until another gameplay input arrives.
            if (!isPressed)
            {
                OnLightAttackServerRpc(false);
            }
            return;
        }
        OnLightAttackServerRpc(isPressed);
    }
    
    public void OnBlock(InputAction.CallbackContext context)
    {
        if (ChatPanel.IsChatOpen || IsPointerOverUi())
        {
            return;
        }
        OnBlockServerRpc(context.ReadValueAsButton());
    }

    private static bool IsPointerOverUi()
    {
        return ChatPanel.IsPointerOverChatUi() ||
               (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject());
    }

    [ServerRpc(Delivery = RpcDelivery.Reliable)]
    private void OnMoveServerRpc(Vector2 input)
    {
        inputs.moveInput = input;
    }

    [ServerRpc(Delivery = RpcDelivery.Reliable)]
    private void OnLightAttackServerRpc(bool isDown)
    {
        inputs.isAttack = isDown;
    }

    [ServerRpc(Delivery = RpcDelivery.Reliable)]
    private void OnBlockServerRpc(bool isDown)
    {
        inputs.isBlock = isDown;
    }

    public PlayerControllerInput ReadInputs()
    {
        if (IsServer && inputBlockedOnServer)
        {
            return PlayerControllerInput.zero;
        }

        var ret = inputs;
        return ret;
    }

    public void SetInputBlocked(bool blocked)
    {
        if (!IsOwner || !IsSpawned)
        {
            return;
        }

        SetInputBlockedServerRpc(blocked);
    }

    [ServerRpc]
    private void SetInputBlockedServerRpc(bool blocked)
    {
        inputBlockedOnServer = blocked;
        if (blocked)
        {
            inputs = PlayerControllerInput.zero;
        }
    }

    public void ClearInputs()
    {
        inputs = PlayerControllerInput.zero;
        if (IsOwner && IsSpawned)
        {
            ClearInputsServerRpc();
        }
    }

    [ServerRpc]
    private void ClearInputsServerRpc()
    {
        inputs = PlayerControllerInput.zero;
    }
}
