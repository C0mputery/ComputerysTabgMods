using System;
using System.Collections.Generic;
using System.IO;
using ComputeryLib.Helpers;
using HarmonyLib;
using Landfall.Network;

namespace ComputeryLib.Visitors;

[HarmonyPatch]
public static class PlayerStatsLog {
    internal static readonly string KillLogPath = Path.Combine(PersistentDataHelper.PersistentDataPath, "Kills.jsonl");

    private static readonly Dictionary<TABGPlayerServer, DateTime> OpenSessions = [];

    internal static void StartSession(TABGPlayerServer player) { OpenSessions[player] = DateTime.UtcNow; }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerLeaveCommand), nameof(PlayerLeaveCommand.Run))]
    private static void PlayerLeavePrefix(TABGPlayerServer player) {
        if (!OpenSessions.TryGetValue(player, out DateTime joined)) { return; }
        OpenSessions.Remove(player);

        DateTime left = DateTime.UtcNow;
        PersistentDataHelper.AppendJsonLine(PersistentDataHelper.CreatePlayerFilePath(player.EpicUserName, "Sessions.jsonl"), new SessionEntry { Joined = joined, Left = left });
        VisitorLog.AddSession(player.EpicUserName, left - joined);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerDeadDeadBehaviourCommand), nameof(PlayerDeadDeadBehaviourCommand.Run))]
    private static void PlayerDeadPrefix(TABGPlayerServer? victimPlayer, ServerClient world) {
        if (victimPlayer == null || victimPlayer.IsDead) { return; }

        TABGPlayerServer? killer = world.GameRoomReference.FindPlayer(victimPlayer.LastAttacker);
        if (killer != null && killer.GroupIndex == victimPlayer.GroupIndex) { killer = null; }

        PersistentDataHelper.AppendJsonLine(KillLogPath, new KillEntry { At = DateTime.UtcNow, Killer = killer?.EpicUserName, Victim = victimPlayer.EpicUserName });
        VisitorLog.AddDeath(victimPlayer.EpicUserName);
        if (killer != null) { VisitorLog.AddKill(killer.EpicUserName); }
    }
}
