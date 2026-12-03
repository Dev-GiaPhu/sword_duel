using System;
using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    public PlayerController playerController;
    public Image bar;

    private void Update()
    {
        // Old prefab instances can briefly exist without their serialized
        // references after a Unity-version/prefab upgrade.
        if (playerController == null || bar == null)
        {
            return;
        }

        bar.fillAmount = playerController.maxHealth > 0
            ? Mathf.Clamp01((float)playerController.health.Value / playerController.maxHealth)
            : 0f;
    }
}
