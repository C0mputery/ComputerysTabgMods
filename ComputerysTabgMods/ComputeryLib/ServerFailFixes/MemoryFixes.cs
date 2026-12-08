using HarmonyLib;
using Landfall.Network;
using UnityEngine;
using UnityEngine.Profiling;

namespace ComputeryLib.ServerFailFixes;

[HarmonyPatch]
public static class MemoryFixes {
    [HarmonyPostfix]
    [HarmonyPatch(typeof(GameRoom), nameof(GameRoom.RemoveWeapon))]
    private static void RemoveWeaponPostfix(NetworkGun? weapon) {
        if (weapon?.VisualObject == null) { return; }
        Object.Destroy(weapon.VisualObject.gameObject);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.OnHosted))]
    private static void OnHostedPostfix() {
        foreach (Texture2D texture in Resources.FindObjectsOfTypeAll<Texture2D>()) {
            if (texture.GetInstanceID() < 0) { continue; }
            Resources.UnloadAsset(texture);
        }
    }
}
