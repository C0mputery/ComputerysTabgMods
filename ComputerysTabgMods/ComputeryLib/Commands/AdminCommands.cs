using System;
using System.Diagnostics.CodeAnalysis;
using ComputeryLib.Helpers;
using ComputeryLib.Visitors;
using Epic.OnlineServices.AntiCheatCommon;
using Landfall.Network;

namespace ComputeryLib.Commands;

public static class AdminCommands {
    [ChatCommand("setlevel", "Sets the permission level of a player. Usage: /setlevel <player_name|player_id> <level>", 10)]
    public static void SetLevelCommand(string[] arguments, TABGPlayerServer? sender) {
        if (arguments.Length < 2) {
            PlayerInteractionHelper.PrivateMessageOrServerLog("Usage: /setlevel <player_name|player_id> <level>", sender);
            return;
        }

        if (!uint.TryParse(arguments[1], out uint level)) {
            PlayerInteractionHelper.PrivateMessageOrServerLog("Invalid level specified. Must be a non-negative integer.", sender);
            return;
        }

        if (!SearchHelper.TryGetPlayerByNameOrID(arguments[0], sender, out TABGPlayerServer? foundPlayer)) { return; }

        if (sender != null) {
            uint senderLevel = ChatCommandManager.GetUserPermissionLevel(sender);
            if (level >= senderLevel) {
                PlayerInteractionHelper.PrivateMessageOrServerLog($"You can only set levels below your own ({senderLevel}).", sender);
                return;
            }
            if (foundPlayer.PlayerIndex != sender.PlayerIndex && VisitorLog.GetPermissionLevel(foundPlayer.EpicUserName) >= senderLevel) {
                PlayerInteractionHelper.PrivateMessageOrServerLog($"You cannot change the level of {foundPlayer.PlayerName}, their permission level is equal or higher than yours.", sender);
                return;
            }
        }

        VisitorLog.SetPermissionLevel(foundPlayer.EpicUserName, level);
        PlayerInteractionHelper.PrivateMessageOrServerLog($"Set permission level {level} for player {foundPlayer.PlayerName}", sender);
    }

    [ChatCommand("kick", "Kicks a player from the server. Usage: /kick <player_name|player_id> [reason]", 10)]
    public static void KickCommand(string[] arguments, TABGPlayerServer? sender) {
        if (arguments.Length < 1) {
            PlayerInteractionHelper.PrivateMessageOrServerLog("Usage: /kick <player_name|player_id> [reason]", sender);
            return;
        }

        if (!TryResolveModerationTarget(arguments[0], sender, out TABGPlayerServer? target)) { return; }
        string? reason = arguments.Length > 1 && arguments[1].Length > 0 ? arguments[1] : null;

        ServerClient world = WorldHelper.GetWorld();

        VisitorLog.RecordKick(target.EpicUserName, reason, sender?.PlayerName ?? "Server");
        PlayerKickCommand.Run(target, world, KickReason.BackendViolation);
        Plugin.Logger.LogInfo($"{FormatSender(sender)} kicked {target.PlayerName}. Reason: {reason ?? "none"}");
        PlayerInteractionHelper.PrivateMessageOrServerLog($"Kicked {target.PlayerName}.", sender);
    }

    [ChatCommand("ban", "Bans a players Epic Id from the server. Usage: /ban <player_name|player_id> [reason] [duration_in_minutes]", 10)]
    public static void BanCommand(string[] arguments, TABGPlayerServer? sender) {
        if (!TryParseBanArguments(arguments, "Usage: /ban <player_name|player_id> [reason] [duration_in_minutes]", sender, out string? reason, out DateTime? expires)) { return; }
        if (!TryResolveModerationTarget(arguments[0], sender, out TABGPlayerServer? target)) { return; }

        ServerClient world = WorldHelper.GetWorld();

        VisitorLog.SetBan(target.EpicUserName, reason, expires, sender?.PlayerName ?? "Server");
        PlayerKickCommand.Run(target, world, expires.HasValue ? KickReason.TemporaryBanned : KickReason.PermanentBanned);

        string duration = expires.HasValue ? $"until {expires.Value:u}" : "permanently";
        Plugin.Logger.LogInfo($"{FormatSender(sender)} banned {target.PlayerName} {duration}. Reason: {reason ?? "none"}");
        PlayerInteractionHelper.PrivateMessageOrServerLog($"Banned {target.PlayerName} {duration}.", sender);
    }

    [ChatCommand("ipban", "Bans a players IP address from the server. Usage: /ipban <player_name|player_id> [reason] [duration_in_minutes]", 10)]
    public static void IpBanCommand(string[] arguments, TABGPlayerServer? sender) {
        if (!TryParseBanArguments(arguments, "Usage: /ipban <player_name|player_id> [reason] [duration_in_minutes]", sender, out string? reason, out DateTime? expires)) { return; }
        if (!TryResolveModerationTarget(arguments[0], sender, out TABGPlayerServer? target)) { return; }

        if (!SearchHelper.TryGetPlayerIP(target, out string? ipAddress)) {
            PlayerInteractionHelper.PrivateMessageOrServerLog($"Could not find the IP address of {target.PlayerName}.", sender);
            return;
        }

        ServerClient world = WorldHelper.GetWorld();

        IpBanLog.SetBan(ipAddress, target.EpicUserName, reason, expires, sender?.PlayerName ?? "Server");
        PlayerKickCommand.Run(target, world, expires.HasValue ? KickReason.TemporaryBanned : KickReason.PermanentBanned);

        string duration = expires.HasValue ? $"until {expires.Value:u}" : "permanently";
        Plugin.Logger.LogInfo($"{FormatSender(sender)} IP banned {target.PlayerName} ({ipAddress}) {duration}. Reason: {reason ?? "none"}");
        PlayerInteractionHelper.PrivateMessageOrServerLog($"IP banned {target.PlayerName} {duration}.", sender);
    }

    [ChatCommand("broadcast", "Sends a message to everybody. Usage: /broadcast <message>", 10)]
    public static void BroadcastCommand(string[] arguments, TABGPlayerServer? sender) {
        if (arguments.Length < 1) {
            PlayerInteractionHelper.PrivateMessageOrServerLog("Usage: /broadcast <message>", sender);
            return;
        }

        string message = TextHelper.Reformat(string.Join(" ", arguments));
        foreach (TABGPlayerServer player in WorldHelper.GetWorld().GameRoomReference.PlayersAndSpectators()) { PlayerInteractionHelper.TraditionalPrivateMessage(player, message); }
        Plugin.Logger.LogInfo($"{FormatSender(sender)} broadcast: {message}");
    }

    private static bool TryParseBanArguments(string[] arguments, string usage, TABGPlayerServer? sender, out string? reason, out DateTime? expires) {
        reason = null;
        expires = null;
        if (arguments.Length < 1 || arguments.Length > 3) {
            PlayerInteractionHelper.PrivateMessageOrServerLog(usage, sender);
            return false;
        }

        for (int i = 1; i < arguments.Length; i++) {
            string argument = arguments[i];
            if (argument.Length == 0) { continue; }

            if (expires == null && uint.TryParse(argument, out uint minutes)) {
                if (minutes == 0) {
                    PlayerInteractionHelper.PrivateMessageOrServerLog("Invalid duration specified. Must be a positive number of minutes.", sender);
                    return false;
                }
                expires = DateTime.UtcNow.AddMinutes(minutes);
            }
            else if (reason == null) {
                reason = argument;
            }
            else {
                PlayerInteractionHelper.PrivateMessageOrServerLog(usage, sender);
                return false;
            }
        }

        return true;
    }

    private static bool TryResolveModerationTarget(string argument, TABGPlayerServer? sender, [NotNullWhen(true)] out TABGPlayerServer? target) {
        if (!SearchHelper.TryGetPlayerByNameOrID(argument, sender, out target)) { return false; }

        if (sender != null) {
            if (target.PlayerIndex == sender.PlayerIndex) {
                PlayerInteractionHelper.PrivateMessageOrServerLog("You cannot target yourself.", sender);
                return false;
            }
            if (VisitorLog.GetPermissionLevel(target.EpicUserName) >= ChatCommandManager.GetUserPermissionLevel(sender)) {
                PlayerInteractionHelper.PrivateMessageOrServerLog($"You cannot target {target.PlayerName}, their permission level is equal or higher than yours.", sender);
                return false;
            }
        }

        return true;
    }

    private static string FormatSender(TABGPlayerServer? sender) { return sender != null ? $"{sender.PlayerName} ({sender.PlayerIndex})" : "Server"; }
}
