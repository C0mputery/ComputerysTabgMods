using System;
using System.Collections.Generic;
using HarmonyLib;
using Landfall.Network;
using UnityEngine;

namespace ComputeryLib.Helpers;

public enum RingMode { Vanilla, Fixed, Dynamic }

public static partial class RingHelper {
    private static readonly Harmony FixedRingHarmony = new Harmony($"{PluginInfo.PLUGIN_GUID}.FixedRing");
    private static readonly Harmony DynamicRingHarmony = new Harmony($"{PluginInfo.PLUGIN_GUID}.DynamicRing");

    public static RingMode CurrentRingMode { get; private set; }
    private static Vector2 _fixedRingCenter;
    private static float _fixedRingDiameter;

    /// <summary>
    /// Makes a fixed ring pinned at a given location.
    /// </summary>
    /// <param name="center"> Center of the ring on the X/Z plane. </param>
    /// <param name="diameter"> Diameter in Unity meters(?). </param>
    public static void SetFixedRing(Vector2 center, float diameter) {
        ServerStartHelper.ThrowIfServerRunning("Ring settings cannot be set while the server is running.");
        if (CurrentRingMode == RingMode.Dynamic) { throw new InvalidOperationException("A fixed ring cannot be set once a dynamic ring has been used."); }
        if (diameter <= 0f) { throw new ArgumentOutOfRangeException(nameof(diameter), diameter, "Ring diameter must be greater than 0."); }

        _fixedRingCenter = center;
        _fixedRingDiameter = diameter;

        if (CurrentRingMode == RingMode.Vanilla) {
            FixedRingHarmony.PatchAll(typeof(RingHelper));
            CurrentRingMode = RingMode.Fixed;
        }
    }

    private static void ResetRing() {
        switch (CurrentRingMode) {
            case RingMode.Fixed: {
                FixedRingHarmony.UnpatchSelf();
                break;
            }
            case RingMode.Dynamic: {
                DynamicRingHarmony.UnpatchSelf();
                break;
            }
        }
        CurrentRingMode = RingMode.Vanilla;
    }

    [HarmonyPatch]
    private static class MatchResetPatch {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.OnDestroy))]
        private static void OnDestroyPostfix() { ResetRing(); }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.SpawnTheRing))]
    private static void SpawnTheRingPostfix(ServerClient __instance) {
        TheRing ring = __instance.SpawnedRing;
        // Y has to be 1 to avoid possible bug over conflicts with the default starting position
        ring.SyncRing(1, new Vector3(_fixedRingCenter.x, 1f, _fixedRingCenter.y), _fixedRingDiameter);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(TheRing), nameof(TheRing.NextRing))]
    private static bool NextRingPrefix(TheRing __instance) { return !__instance.hasStarted; }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ServerClient), nameof(ServerClient.StartRing))]
    private static void StartRingPostfix(ServerClient __instance) {
        TheRing ring = __instance.SpawnedRing;
        ring.timeTravelled = ring.timeToTravel;
        RingUpdateCommand.Run([0], __instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(CurrentGameWorldCommand), nameof(CurrentGameWorldCommand.Run))]
    private static void CurrentGameWorldPostfix(ServerClient world, byte playerID) {
        const float joinCatchupDelaySeconds = 1f;

        if (world.GameRoomReference.CurrentGameState == GameState.Started) { world.WaitThenDoAction(joinCatchupDelaySeconds, () => SendRingToPlayer(playerID)); }
    }

    private static void SendRingToPlayer(byte playerIndex) {
        ServerClient world = WorldHelper.GetWorld();
        TheRing ring = world.SpawnedRing;
        if (!ring.hasStarted) { return; }

        world.SendMessageToClients(EventCode.RingUpdate, PacketHelper.BuildRingCircle(ring), playerIndex, true); // circle and ring id
        world.SendMessageToClients(EventCode.RingUpdate, [2], playerIndex, true); // start moving toward it.
        world.SendMessageToClients(EventCode.RingUpdate, PacketHelper.BuildRingTime(ring), playerIndex, true); // travel time, past the end so it closes now
    }

    internal static void KillPlayersOutside(Vector3 center, float radiusSquared) {
        ServerClient world = WorldHelper.GetWorld();

        List<TABGPlayerServer> players = world.GameRoomReference.Players;
        for (int i = players.Count - 1; i >= 0; i--) {
            TABGPlayerServer player = players[i];
            if (player.IsDead || !player.HasDropped) { continue; }

            Vector3 position = player.PlayerPosition;
            float offsetX = position.x - center.x;
            float offsetZ = position.z - center.z;
            float distanceFromCenterSquared = offsetX * offsetX + offsetZ * offsetZ;
            if (distanceFromCenterSquared <= radiusSquared) { continue; }

            Plugin.Logger.LogInfo($"Player {player.PlayerName} ({player.PlayerIndex}) is outside of the ring, killing.");
            FakePlayerHelper.KillWithFakePlayer(player, "THE RING", PlayerColour.Red);
        }
    }
}
