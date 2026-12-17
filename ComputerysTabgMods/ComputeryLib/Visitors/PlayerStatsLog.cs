using System;
using System.Collections.Generic;
using System.IO;
using ComputeryLib.Helpers;
using ENet;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.Visitors;

[HarmonyPatch]
public static class PlayerStatsLog {
    internal static readonly string KillLogPath = Path.Combine(PersistentDataHelper.PersistentDataPath, "Kills.jsonl");

    private const float PingSampleInterval = 5f;
    private const int StaleReceiveMilliseconds = 2000;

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
            if (!SearchHelper.TryGetPlayerPeer(player, out Peer peer)) { continue; }

            if ((int)(Library.Time - peer.LastReceiveTime) > StaleReceiveMilliseconds) {
                session.HasPacketBaseline = false;
                continue;
            }

            uint ping = peer.RoundTripTime;
            session.PingSamples++;
            session.PingSum += ping;
            session.PingMin = Math.Min(session.PingMin, ping);
            session.PingMax = Math.Max(session.PingMax, ping);

            SamplePacketLoss(session, peer.PacketsSent, peer.PacketsLost);
        }
    }

    private static void SamplePacketLoss(OpenSession session, ulong packetsSent, ulong packetsLost) {
        bool hasBaseline = session.HasPacketBaseline && packetsSent >= session.LastPacketsSent && packetsLost >= session.LastPacketsLost;
        if (hasBaseline) {
            ulong windowSent = packetsSent - session.LastPacketsSent;
            ulong windowLost = packetsLost - session.LastPacketsLost;
            session.PacketsSent += windowSent;
            session.PacketsLost += windowLost;
            if (windowSent > 0) { session.PacketLossMax = Math.Max(session.PacketLossMax, GetLossPercent(windowSent, windowLost)); }
        }

        session.HasPacketBaseline = true;
        session.LastPacketsSent = packetsSent;
        session.LastPacketsLost = packetsLost;
    }

    private static float GetLossPercent(ulong sent, ulong lost) { return (float)Math.Round(lost * 100d / sent, 2); }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(PlayerLeaveCommand), nameof(PlayerLeaveCommand.Run))]
    private static void PlayerLeavePrefix(TABGPlayerServer player) {
        if (!OpenSessions.TryGetValue(player, out OpenSession session)) { return; }
        OpenSessions.Remove(player);

        DateTime left = DateTime.UtcNow;
        bool hasPing = session.PingSamples > 0;
        bool hasPacketLoss = session.PacketsSent > 0;
        SessionEntry entry = new SessionEntry {
            Joined = session.Joined,
            Left = left,
            PingMin = hasPing ? session.PingMin : null,
            PingAvg = hasPing ? (uint)(session.PingSum / session.PingSamples) : null,
            PingMax = hasPing ? session.PingMax : null,
            PacketsSent = hasPacketLoss ? session.PacketsSent : null,
            PacketsLost = hasPacketLoss ? session.PacketsLost : null,
            PacketLossAvg = hasPacketLoss ? GetLossPercent(session.PacketsSent, session.PacketsLost) : null,
            PacketLossMax = hasPacketLoss ? session.PacketLossMax : null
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
        public bool HasPacketBaseline { get; set; }
        public ulong LastPacketsSent { get; set; }
        public ulong LastPacketsLost { get; set; }
        public ulong PacketsSent { get; set; }
        public ulong PacketsLost { get; set; }
        public float PacketLossMax { get; set; }
    }
}
