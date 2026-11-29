using ComputeryLib.Helpers;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.Utilities;

[HarmonyPatch]
public static class AggressiveRingUtility {
    public static readonly bool AggressiveRingChecks = Plugin.Config.Bind("Gameplay", "AggressiveRingChecks", false, "Instantly kills any player who is outside the last closed ring.").Value;

    [HarmonyPrepare] private static bool OnlyWhenEnabled() { return AggressiveRingChecks; }

    private static bool _ringHasClosedEver;
    private static Vector3 _closedRingCenter;
    private static float _closedRingRadiusSquared;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TheRing), nameof(TheRing.Awake))]
    private static void AwakePostfix() { _ringHasClosedEver = false; }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TheRing), nameof(TheRing.StopRing))]
    private static void StopRingPostfix(TheRing __instance) {
        float radius = __instance.currentWhiteSize * 0.5f;
        _closedRingCenter = __instance.currentWhiteRingPosition;
        _closedRingRadiusSquared = radius * radius;
        _ringHasClosedEver = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(TheRing), nameof(TheRing.Update))]
    private static void UpdatePostfix() {
        if (!_ringHasClosedEver) { return; }
        RingHelper.KillPlayersOutside(_closedRingCenter, _closedRingRadiusSquared);
    }
}
