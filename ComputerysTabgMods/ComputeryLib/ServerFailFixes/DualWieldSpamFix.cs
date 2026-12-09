using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Landfall.Network;

namespace ComputeryLib.ServerFailFixes;

[HarmonyPatch]
public static class DualWieldSpamFix {
    public static readonly HashSet<int> OffHandGunIDs = Plugin.Config.Bind<int[]>(
        "Gameplay",
        "DualWieldOffHandGunIDs",
        [
            ItemDatabaseEntries.Grapplehook,
            ItemDatabaseEntries.SawedOffShotgun,
            ItemDatabaseEntries.BlindingLight,
            ItemDatabaseEntries.GravityField,
            ItemDatabaseEntries.Gust,
            ItemDatabaseEntries.HealingAura,
            ItemDatabaseEntries.SpeedAura,
            ItemDatabaseEntries.SummonRock,
            ItemDatabaseEntries.Teleport,
            ItemDatabaseEntries.Track,
            ItemDatabaseEntries.Fireball,
            ItemDatabaseEntries.IceBolt,
            ItemDatabaseEntries.MagicMissile,
            ItemDatabaseEntries.Mirage,
            ItemDatabaseEntries.OrbOfSight,
            ItemDatabaseEntries.Reveal,
            ItemDatabaseEntries.Shockwave,
            ItemDatabaseEntries.SummonTree,
            ItemDatabaseEntries.TrackBlobord
        ],
        "ItemIDs moved to the off hand. When a player dual wields one of these in the main hand with a different gun, other players see the two swapped. Mitigates the weird bullshit where somebody can spam a gun that they aren't actually shooting."
    ).Value.ToHashSet();
    [HarmonyPrepare] private static bool OnlyWhenEnabled() { return OffHandGunIDs.Count > 0; }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(WeaponChangedCommand), nameof(WeaponChangedCommand.Run))]
    private static void WeaponChangedPrefix(byte[] msgData) {
        SwapHands(msgData, 2, 4); // WeaponSlot01 main and off hand
        SwapHands(msgData, 6, 8); // WeaponSlot02 main and off hand
    }

    private static void SwapHands(byte[] buffer, int mainHandOffset, int offHandOffset) {
        if (offHandOffset + sizeof(short) > buffer.Length) { return; }

        short mainHand = BitConverter.ToInt16(buffer, mainHandOffset);
        short offHand = BitConverter.ToInt16(buffer, offHandOffset);
        if (offHand == -1 || !OffHandGunIDs.Contains(mainHand) || OffHandGunIDs.Contains(offHand)) { return; }

        Buffer.BlockCopy(BitConverter.GetBytes(offHand), 0, buffer, mainHandOffset, sizeof(short));
        Buffer.BlockCopy(BitConverter.GetBytes(mainHand), 0, buffer, offHandOffset, sizeof(short));
    }
}
