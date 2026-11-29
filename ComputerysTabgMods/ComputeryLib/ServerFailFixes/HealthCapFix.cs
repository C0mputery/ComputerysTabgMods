using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.ServerFailFixes;

[HarmonyPatch]
public static class HealthCapFix {
    private const float MaxHealth = 100f;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(RequestHealingStateCommand), nameof(RequestHealingStateCommand.Run))]
    private static void CapRequestedHealth(byte[] msgData) {
        const int healthOffset = 1;
        if (BitConverter.ToSingle(msgData, healthOffset) > MaxHealth) { Buffer.BlockCopy(BitConverter.GetBytes(MaxHealth), 0, msgData, healthOffset, sizeof(float)); }
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(RequestHealingCommand), nameof(RequestHealingCommand.Run))]
    private static IEnumerable<CodeInstruction> RedirectItemHeal(IEnumerable<CodeInstruction> instructions) {
        CodeMatcher matcher = new CodeMatcher(instructions);

        // HealPlayer(tABGPlayerServer, healingAmount);
        matcher.MatchForward(
            false,
            new CodeMatch(OpCodes.Call, AccessTools.Method(typeof(RequestHealingCommand), nameof(RequestHealingCommand.HealPlayer)))
        );
        matcher.Set(OpCodes.Call, AccessTools.Method(typeof(HealthCapFix), nameof(HealPlayerCapped)));

        return matcher.InstructionEnumeration();
    }

    private static void HealPlayerCapped(TABGPlayerServer player, float amount) { player.UpdateHealth(Mathf.Min(player.Health + amount, MaxHealth)); }
}
