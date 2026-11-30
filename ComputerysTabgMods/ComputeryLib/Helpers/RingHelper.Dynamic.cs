using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.Helpers;

public static partial class RingHelper {
    private const float AttachSeconds = 4f;
    private const float TimeSyncIntervalSeconds = 0.25f;
    private const byte DynamicRingID = 1;
    private const byte SilentRingID = 0;
    private const float FirstSegmentEndY = 1f;
    private const float SecondSegmentEndY = 2f;
    private const float CatchUpY = 3f;

    private static bool _segmentPending;
    private static float _timeSyncTimer;

    private static Vector2 _segmentStartCenter;
    private static float _segmentStartDiameter;
    private static Vector2 _segmentEndCenter;
    private static float _segmentEndDiameter;
    private static float _segmentEndY;
    private static float _segmentProgress;

    private static readonly ConditionalWeakTable<TABGPlayerServer, PlayerRingState> PlayerRingStates = [];
    private sealed class PlayerRingState(float joinProgress, float catchUpTime) {
        public float JoinProgress = joinProgress;
        public readonly float CatchUpTime = catchUpTime;
        public bool Attached = false;
    }

    public static Vector2 CurrentCenter { get; private set; }
    public static float CurrentDiameter { get; private set; }
    public static Vector2 TargetCenter { get; private set; }
    public static float TargetDiameter { get; private set; }

    public static float DiameterChangeSpeed = 4.0f;
    public static float CenterMoveSpeed = 4.0f;

    public static void SetDynamicRing(Vector2 center, float diameter, bool snap = false) {
        if (diameter <= 0f) { throw new ArgumentOutOfRangeException(nameof(diameter), diameter, "Ring diameter must be greater than 0."); }

        ServerClient? world = WorldHelper.GetWorldOrNull();

        switch (CurrentRingMode) {
            case RingMode.Fixed: throw new InvalidOperationException("A dynamic ring cannot be set once a fixed ring has been set.");
            case RingMode.Vanilla: {
                if (world?.GameRoomReference?.CurrentGameState == GameState.Started) { throw new InvalidOperationException("A dynamic ring must be set before the match starts."); }

                DynamicRingHarmony.PatchAll(typeof(DynamicRingPatches));
                CurrentRingMode = RingMode.Dynamic;
                break;
            }
        }

        TargetCenter = center;
        TargetDiameter = diameter;

        if (world?.GameRoomReference?.CurrentGameState == GameState.Started) {
            if (snap) {
                BeginSegment(world, true);
                _timeSyncTimer = TimeSyncIntervalSeconds;
            }
            else { _segmentPending = true; }
        }
    }

    private static bool AdvanceSyncTimer() {
        _timeSyncTimer += Time.deltaTime;
        if (_timeSyncTimer < TimeSyncIntervalSeconds) { return false; }

        _timeSyncTimer = 0f;
        return true;
    }

    private static void BeginSegment(ServerClient world, bool snap) {
        TheRing ring = world.SpawnedRing;
        _segmentPending = false;
        Vector3 drawnPosition = ring.blue.position;
        _segmentStartCenter = new Vector2(drawnPosition.x, drawnPosition.z);
        _segmentStartDiameter = ring.blue.localScale.x;
        _segmentEndCenter = TargetCenter;
        _segmentEndDiameter = TargetDiameter;
        _segmentEndY = _segmentEndY == FirstSegmentEndY ? SecondSegmentEndY : FirstSegmentEndY;
        _segmentProgress = snap ? 1f : 0f;

        Vector3 endPosition = SegmentEndPosition();
        ring.SyncRing(DynamicRingID, endPosition, _segmentEndDiameter);
        ring.GiveBlueTarget(endPosition, _segmentEndDiameter * Vector3.one);

        foreach (TABGPlayerServer player in world.GameRoomReference.Players) {
            if (!PlayerRingStates.TryGetValue(player, out PlayerRingState playerRingState)) { continue; }

            if (playerRingState.Attached) { playerRingState.JoinProgress = 0f; }
            else {
                playerRingState.JoinProgress = _segmentProgress;
                SendSnapshot(world, player.PlayerIndex);
            }
        }
        SendSegment(world, GetSharedTimelineReceivers(world), endPosition, _segmentEndDiameter);
    }

    private static float AdvanceSegment(TheRing ring) {
        float duration = SegmentDuration();
        _segmentProgress = duration > 0f ? Mathf.Min(_segmentProgress + Time.deltaTime / duration, 1f) : 1f;
        return RingTimeAtProgress(ring, _segmentProgress);
    }

    private static Vector3 SegmentEndPosition() { return new Vector3(_segmentEndCenter.x, _segmentEndY, _segmentEndCenter.y); }

    private static float SegmentDuration() {
        float centerDuration = Vector2.Distance(_segmentStartCenter, _segmentEndCenter) / CenterMoveSpeed;
        float diameterDuration = Mathf.Abs(_segmentEndDiameter - _segmentStartDiameter) / DiameterChangeSpeed;
        return Mathf.Max(centerDuration, diameterDuration);
    }

    private static float RingTimeAtProgress(TheRing ring, float progress) { return InverseCurve(ring.ringCurve, progress) * ring.timeToTravel; }

    private static void CatchUpPlayer(ServerClient world, TABGPlayerServer player) {
        PlayerRingStates.Remove(player);
        PlayerRingStates.Add(player, new PlayerRingState(_segmentProgress, Time.time));
        SendSnapshot(world, player.PlayerIndex);
    }

    private static void SendSnapshot(ServerClient world, byte playerIndex) {
        float progress = _segmentProgress;
        Vector2 center = Vector2.Lerp(_segmentStartCenter, _segmentEndCenter, progress);
        float diameter = Mathf.Lerp(_segmentStartDiameter, _segmentEndDiameter, progress);

        byte[] receivers = [playerIndex];
        SendSegment(world, receivers, new Vector3(center.x, CatchUpY, center.y), diameter);
        SendTime(world, receivers, world.SpawnedRing.timeToTravel);
    }

    private static void AttachCaughtUpPlayers(ServerClient world) {
        foreach (TABGPlayerServer player in world.GameRoomReference.Players) {
            if (!PlayerRingStates.TryGetValue(player, out PlayerRingState playerRingState)) { continue; }
            if (playerRingState.Attached || Time.time - playerRingState.CatchUpTime < AttachSeconds) { continue; }

            playerRingState.Attached = true;
            SendSegment(world, [player.PlayerIndex], SegmentEndPosition(), _segmentEndDiameter);
        }
    }

    private static void SendRescaledTimes(ServerClient world) {
        foreach (TABGPlayerServer player in world.GameRoomReference.Players) {
            if (!PlayerRingStates.TryGetValue(player, out PlayerRingState playerRingState)) { continue; }
            if (!playerRingState.Attached || playerRingState.JoinProgress == 0f) { continue; }

            float joinProgress = playerRingState.JoinProgress;
            float progress = joinProgress >= 1f ? 1f : Mathf.Clamp01((_segmentProgress - joinProgress) / (1f - joinProgress));
            SendTime(world, [player.PlayerIndex], RingTimeAtProgress(world.SpawnedRing, progress));
        }
    }

    private static void SendDynamicRingToPlayer(byte playerIndex) {
        ServerClient world = WorldHelper.GetWorld();
        if (!world.SpawnedRing.hasStarted) { return; }
        TABGPlayerServer? player = world.GameRoomReference.FindPlayer(playerIndex);
        if (player == null) { return; }

        CatchUpPlayer(world, player);
    }

    private static void SendSegment(ServerClient world, byte[] receivers, Vector3 position, float size) {
        world.SendMessageToClients(EventCode.RingUpdate, PacketHelper.BuildRingCircle(DynamicRingID, position, size), receivers, true);
        world.SendMessageToClients(EventCode.RingUpdate, [2], receivers, true); // Start moving

        // Ring ID 0 forces the client's isMoving to false, so the pillars never get placed and the ambient sound stops
        world.SendMessageToClients(EventCode.RingUpdate, PacketHelper.BuildRingCircle(SilentRingID, position, size), receivers, true);
    }

    private static void SendTime(ServerClient world, byte[] receivers, float timeTravelled) {
        world.SendMessageToClients(EventCode.RingUpdate, PacketHelper.BuildRingTime(timeTravelled), receivers, true);
    }

    private static byte[] GetSharedTimelineReceivers(ServerClient world) {
        List<byte> receivers = [];
        foreach (TABGPlayerServer player in world.GameRoomReference.Players) {
            if (!PlayerRingStates.TryGetValue(player, out PlayerRingState playerRingState)) { continue; }
            if (playerRingState.Attached && playerRingState.JoinProgress == 0f) { receivers.Add(player.PlayerIndex); }
        }
        return receivers.ToArray();
    }

    private static class DynamicRingPatches {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(TheRing), nameof(TheRing.NextRing))]
        private static bool NextRingPrefix(TheRing __instance) { return !__instance.hasStarted; }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TheRing), nameof(TheRing.StopRing))]
        private static bool StopRingPrefix() { return false; }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.StartRing))]
        private static bool StartRingPrefix(ServerClient __instance) {
            _timeSyncTimer = 0f;

            BeginSegment(__instance, true);
            foreach (TABGPlayerServer player in __instance.GameRoomReference.Players) { CatchUpPlayer(__instance, player); }

            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TheRing), nameof(TheRing.Update))]
        private static void UpdatePrefix(TheRing __instance) {
            if (!__instance.hasStarted) { return; }
            ServerClient world = __instance.m_Server;

            bool syncTick = AdvanceSyncTimer();
            if (syncTick && _segmentPending) { BeginSegment(world, false); }

            float serverTime = AdvanceSegment(__instance);
            __instance.timeTravelled = serverTime - Time.deltaTime;
            if (!syncTick) { return; }

            AttachCaughtUpPlayers(world);
            SendTime(world, GetSharedTimelineReceivers(world), serverTime);
            SendRescaledTimes(world);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(TheRing), nameof(TheRing.Update))]
        private static void UpdatePostfix(TheRing __instance) {
            if (!__instance.hasStarted) { return; }

            Vector3 drawnPosition = __instance.currentBluePosition;
            CurrentCenter = new Vector2(drawnPosition.x, drawnPosition.z);
            CurrentDiameter = __instance.currentBlueSize;
            float radius = CurrentDiameter * 0.5f;
            KillPlayersOutside(new Vector3(drawnPosition.x, 0f, drawnPosition.z), radius * radius);
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.OnSyncRing))]
        private static bool OnSyncRingPrefix(ServerClient __instance) { return !__instance.SpawnedRing.hasStarted; }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CurrentGameWorldCommand), nameof(CurrentGameWorldCommand.Run))]
        private static void CurrentGameWorldPostfix(ServerClient world, byte playerID) {
            const float joinCatchupDelaySeconds = 1f;

            if (world.GameRoomReference.CurrentGameState != GameState.Started) { return; }
            world.WaitThenDoAction(joinCatchupDelaySeconds, () => SendDynamicRingToPlayer(playerID));
        }
    }
}
