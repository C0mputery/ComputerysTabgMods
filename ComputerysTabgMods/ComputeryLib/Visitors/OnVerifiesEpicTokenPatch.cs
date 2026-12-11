using System;
using ComputeryLib.Helpers;
using Epic.OnlineServices;
using Epic.OnlineServices.AntiCheatCommon;
using Epic.OnlineServices.Auth;
using HarmonyLib;
using Landfall.Network;

namespace ComputeryLib.Visitors;

[HarmonyPatch(typeof(RoomInitRequestCommand))]
internal static class OnVerifiesEpicTokenPatch {
    [HarmonyPostfix]
    [HarmonyPatch(nameof(RoomInitRequestCommand.OnVerifiesEpicToken))]
    private static void OnVerifiesEpicTokenPostfix(ref VerifyIdTokenCallbackInfo data) {
        if (data.ResultCode != Result.Success || data.ClientData is not TABGPlayerServer tabgPlayerServer) { return; }
        if (VisitorLog.TryGetActiveBan(tabgPlayerServer.EpicUserName, out string? reason, out DateTime? expires) && KickBannedPlayer(tabgPlayerServer, "Banned", reason, expires)) { return; }
        if (SearchHelper.TryGetPlayerIP(tabgPlayerServer, out string? ipAddress) && IpBanLog.TryGetActiveBan(ipAddress, out reason, out expires) && KickBannedPlayer(tabgPlayerServer, $"IP banned ({ipAddress})", reason, expires)) { return; }
        VisitorLog.LogVisitor(tabgPlayerServer);
        PlayerStatsLog.StartSession(tabgPlayerServer);
    }

    private static bool KickBannedPlayer(TABGPlayerServer player, string banType, string? reason, DateTime? expires) {
#pragma warning disable Harmony003
        Plugin.Logger.LogInfo($"{banType} player {player.PlayerName} tried to join. Reason: {reason ?? "none"}, expires: {(expires.HasValue ? expires.Value.ToString("u") : "never")}");
        ServerClient world = RoomInitRequestCommand.m_TempWorld;
        PlayerKickCommand.Run(player, world, expires.HasValue ? KickReason.TemporaryBanned : KickReason.PermanentBanned);
        return world.GameRoomReference.CurrentGameSettings.UseKicks;
#pragma warning restore Harmony003
    }
}
