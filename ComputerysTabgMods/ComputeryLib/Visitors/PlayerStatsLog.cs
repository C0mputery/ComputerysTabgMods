using System;
using System.Collections.Generic;
using System.IO;
using ComputeryLib.Helpers;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.Visitors;

[HarmonyPatch]
public static class PlayerStatsLog {
    internal static readonly string KillLogPath = Path.Combine(PersistentDataHelper.PersistentDataPath, "Kills.jsonl");

    private const float PingSampleInterval = 5f;

    private static readonly Dictionary<TABGPlayerServer, OpenSession> OpenSessions = [];
    private static float _nextPingSampleTime;

    internal static void StartSession(TABGPlayerServer player) { OpenSessions[player] = new OpenSession { Joined = DateTime.UtcNow }; }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.Update))]
    private static void SamplePingsPostfix() {
        float now = Time.unscaledTime;
        if (now < _nextPingSampleTime) { return; }
        _nextPingSampleTime = now + PingSampleInterval;

        foreach ((TABGPlayerServer player, OpenSession session) in OpenSessions) {
            if (!SearchHelper.TryGetPlayerPing(player, out uint ping)) { continue; }
            session.PingSamples++;
            session.PingSum += ping;
            session.PingMin = Math.Min(session.PingMin, ping);
            session.PingMax = Math.Max(session.PingMax, ping);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerLeaveCommand), nameof(PlayerLeaveCommand.Run))]
    private static void PlayerLeavePrefix(TABGPlayerServer player) {
        if (!OpenSessions.TryGetValue(player, out OpenSession session)) { return; }
        OpenSessions.Remove(player);

        DateTime left = DateTime.UtcNow;
        bool hasPing = session.PingSamples > 0;
        SessionEntry entry = new SessionEntry {
            Joined = session.Joined,
            Left = left,
            PingMin = hasPing ? session.PingMin : null,
            PingAvg = hasPing ? (uint)(session.PingSum / session.PingSamples) : null,
            PingMax = hasPing ? session.PingMax : null
        };
        PersistentDataHelper.AppendJsonLine(PersistentDataHelper.CreatePlayerFilePath(player.EpicUserName, "Sessions.jsonl"), entry);
        VisitorLog.AddSession(player.EpicUserName, left - session.Joined);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerDeadDeadBehaviourCommand), nameof(PlayerDeadDeadBehaviourCommand.Run))]
    private static void PlayerDeadPrefix(TABGPlayerServer? victimPlayer, ServerClient world) {
        if (victimPlayer == null || victimPlayer.IsDead || string.IsNullOrEmpty(victimPlayer.EpicUserName)) { return; }

        TABGPlayerServer? killer = world.GameRoomReference.FindPlayer(victimPlayer.LastAttacker);
        if (killer != null && (killer.GroupIndex == victimPlayer.GroupIndex || string.IsNullOrEmpty(killer.EpicUserName))) { killer = null; }

        PersistentDataHelper.AppendJsonLine(KillLogPath, new KillEntry { At = DateTime.UtcNow, Killer = killer?.EpicUserName, Victim = victimPlayer.EpicUserName });
        VisitorLog.AddDeath(victimPlayer.EpicUserName);
        if (killer != null) { VisitorLog.AddKill(killer.EpicUserName); }
    }

    private class OpenSession {
        public DateTime Joined { get; set; }
        public uint PingSamples { get; set; }
        public ulong PingSum { get; set; }
        public uint PingMin { get; set; } = uint.MaxValue;
        public uint PingMax { get; set; }
    }
}
