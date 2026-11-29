using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.ServerFailFixes;

[HarmonyPatch]
internal static class RedundantDamageEchoFix {
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(PlayerDamageCommand), nameof(PlayerDamageCommand.Run))]
    private static IEnumerable<CodeInstruction> RedirectDamagedSend(IEnumerable<CodeInstruction> instructions) {
        CodeMatcher matcher = new CodeMatcher(instructions);

        // world.SendMessageToClients(EventCode.PlayerDamaged, array, array2, reliable: true, alsoSendToTeamates: true);
        matcher.MatchForward(
            false,
            new CodeMatch(OpCodes.Callvirt, AccessTools.Method(typeof(ServerClient), nameof(ServerClient.SendMessageToClients), [typeof(EventCode), typeof(byte[]), typeof(byte[]), typeof(bool), typeof(bool)]))
        );
        matcher.InsertAndAdvance(
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldarg_2)
        );
        matcher.Set(OpCodes.Call, AccessTools.Method(typeof(RedundantDamageEchoFix), nameof(SendDamaged)));

        return matcher.InstructionEnumeration();
    }

    private static void SendDamaged(ServerClient world, EventCode opCode, byte[] buffer, byte[] recipients, bool reliable, bool alsoSendToTeamates, byte[] msgData, byte senderIndex) {
        const int attackerIndexOffset = 0;
        const int victimIndexOffset = 1;
        const int claimedHealthOffset = 2;
        const int resultHealthOffset = 2;

        byte attackerIndex = msgData[attackerIndexOffset];
        float claimedHealth = BitConverter.ToSingle(msgData, claimedHealthOffset);
        float resultHealth = BitConverter.ToSingle(buffer, resultHealthOffset);

        if (senderIndex == attackerIndex && Mathf.Approximately(resultHealth, claimedHealth) && !IsFriendly(world, attackerIndex, msgData[victimIndexOffset])) {
            List<byte> observers = new List<byte>(recipients);
            observers.Remove(attackerIndex);
            if (observers.Count > 0) { world.SendMessageToClients(opCode, buffer, observers.ToArray(), reliable, alsoSendToTeamates); }
        }
        else {
            world.SendMessageToClients(opCode, buffer, recipients, reliable, alsoSendToTeamates);
        }
    }

    // The health bars for teammates in the top left corner need this stuff
    private static bool IsFriendly(ServerClient world, byte attackerIndex, byte victimIndex) {
        TABGPlayerServer? victim = world.GameRoomReference.FindPlayer(victimIndex);
        TABGPlayerServer? attacker = world.GameRoomReference.FindPlayer(attackerIndex);
        return victim == null || attacker == null || victim.GroupIndex == attacker.GroupIndex;
    }
}
