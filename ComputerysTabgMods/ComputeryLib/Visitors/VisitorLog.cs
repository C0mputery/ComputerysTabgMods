using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using ComputeryLib.Helpers;
using Landfall.Network;
using Newtonsoft.Json;
using PlayFab;
using PlayFab.ClientModels;

namespace ComputeryLib.Visitors;

public static class VisitorLog {
    internal const string VisitorFileName = "Visitor.json";

    internal static string GetVisitorPath(string epicUserName) { return PersistentDataHelper.GetPlayerFilePath(epicUserName, VisitorFileName); }

    private static VisitorInfo? LoadVisitor(string visitorPath) {
        if (!File.Exists(visitorPath)) { return null; }
        string json = File.ReadAllText(visitorPath);
        try { return JsonConvert.DeserializeObject<VisitorInfo>(json); }
        catch (JsonException) { return null; }
    }

    internal static void SaveVisitor(string epicUserName, VisitorInfo visitorInfo) { File.WriteAllText(PersistentDataHelper.CreatePlayerFilePath(epicUserName, VisitorFileName), JsonConvert.SerializeObject(visitorInfo, Formatting.Indented)); }

    private static VisitorInfo GetOrCreateVisitor(string epicUserName) {
        if (TryGetVisitor(epicUserName, out VisitorInfo? visitorInfo)) { return visitorInfo; }
        DateTime now = DateTime.UtcNow;
        return new VisitorInfo { FirstSeen = now, LastSeen = now };
    }

    public static bool TryGetVisitor(string epicUserName, [NotNullWhen(true)] out VisitorInfo? visitorInfo) {
        visitorInfo = LoadVisitor(GetVisitorPath(epicUserName));
        return visitorInfo != null;
    }

    public static IReadOnlyDictionary<string, VisitorInfo> GetAllVisitors() {
        Dictionary<string, VisitorInfo> visitors = [];
        foreach (string playerDirectory in Directory.GetDirectories(PersistentDataHelper.PersistentDataPath)) {
            VisitorInfo? visitorInfo = LoadVisitor(Path.Combine(playerDirectory, VisitorFileName));
            if (visitorInfo != null) { visitors[Path.GetFileName(playerDirectory)] = visitorInfo; }
        }
        return visitors;
    }

    public static uint GetPermissionLevel(string epicUserName) { return TryGetVisitor(epicUserName, out VisitorInfo? visitorInfo) ? visitorInfo.PermissionLevel : 0; }

    public static void SetPermissionLevel(string epicUserName, uint level) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.PermissionLevel = level;
        SaveVisitor(epicUserName, visitorInfo);
    }

    public static void RecordKick(string epicUserName, string? reason, string issuedBy) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.ModerationHistory.Add(new ModerationAction { Type = ModerationActionType.Kick, Reason = reason, IssuedBy = issuedBy, IssuedAt = DateTime.UtcNow });
        SaveVisitor(epicUserName, visitorInfo);
    }

    public static void SetBan(string epicUserName, string? reason, DateTime? expiresUtc, string issuedBy) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        DateTime now = DateTime.UtcNow;
        foreach (ModerationAction previous in visitorInfo.ModerationHistory) {
            if (previous.Type == ModerationActionType.Ban && previous.EndedAt == null) { previous.EndedAt = now; }
        }
        visitorInfo.ModerationHistory.Add(new ModerationAction { Type = ModerationActionType.Ban, Reason = reason, IssuedBy = issuedBy, IssuedAt = now, Expires = expiresUtc });
        SaveVisitor(epicUserName, visitorInfo);
    }

    public static bool RemoveBan(string epicUserName) {
        if (!TryGetVisitor(epicUserName, out VisitorInfo? visitorInfo)) { return false; }

        DateTime now = DateTime.UtcNow;
        bool removed = false;
        foreach (ModerationAction action in visitorInfo.ModerationHistory) {
            if (action.Type != ModerationActionType.Ban || action.EndedAt != null) { continue; }
            action.EndedAt = action.Expires.HasValue && action.Expires.Value <= now ? action.Expires : now;
            removed = true;
        }
        if (removed) { SaveVisitor(epicUserName, visitorInfo); }
        return removed;
    }

    public static bool TryGetActiveBan(string epicUserName, out string? reason, out DateTime? expiresUtc) {
        reason = null;
        expiresUtc = null;
        if (!TryGetVisitor(epicUserName, out VisitorInfo? visitorInfo)) { return false; }

        ModerationAction? active = visitorInfo.ModerationHistory.LastOrDefault(action => action.Type == ModerationActionType.Ban && action.EndedAt == null);
        if (active == null) { return false; }

        if (active.Expires.HasValue && active.Expires.Value <= DateTime.UtcNow) {
            active.EndedAt = active.Expires;
            SaveVisitor(epicUserName, visitorInfo);
            return false;
        }

        reason = active.Reason;
        expiresUtc = active.Expires;
        return true;
    }

    public static void RecordAntiCheatIncident(string epicUserName, AntiCheatIncidentType type, string reason) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.AntiCheatHistory.Add(new AntiCheatIncident { Type = type, Reason = reason, At = DateTime.UtcNow });
        SaveVisitor(epicUserName, visitorInfo);
    }

    internal static void AddSession(string epicUserName, TimeSpan duration) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.Sessions++;
        visitorInfo.PlayTime += duration;
        SaveVisitor(epicUserName, visitorInfo);
    }

    internal static void AddKill(string epicUserName) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.Kills++;
        SaveVisitor(epicUserName, visitorInfo);
    }

    internal static void AddDeath(string epicUserName) {
        VisitorInfo visitorInfo = GetOrCreateVisitor(epicUserName);
        visitorInfo.Deaths++;
        SaveVisitor(epicUserName, visitorInfo);
    }

    private static void Authenticate(Action onSuccess, Action onFailure) {
        PlayFabClientAPI.ForgetAllCredentials();
        LoginWithCustomIDRequest loginRequest = new LoginWithCustomIDRequest { CustomId = Guid.NewGuid().ToString(), CreateAccount = true };
        PlayFabClientAPI.LoginWithCustomID(loginRequest, _ => { onSuccess(); }, _ => { onFailure(); });
    }

    internal static void LogVisitor(TABGPlayerServer player) {
        DateTime currentTime = DateTime.UtcNow;

        if (!PlayFabClientAPI.IsClientLoggedIn()) {
            Authenticate(
                () => { TryToGetSteamFromPlayFab(player, currentTime); },
                () => { LogVisitor(player, "Unknown...", currentTime); }
            );
            return;
        }

        TryToGetSteamFromPlayFab(player, currentTime);
    }

    private static void TryToGetSteamFromPlayFab(TABGPlayerServer player, DateTime currentTime) {
        GetLeaderboardAroundPlayerRequest getLeaderboardAroundPlayerRequest = new GetLeaderboardAroundPlayerRequest {
            StatisticName = "PlayerMatchLosses", // We are working under the assumption that this is the most common thing in the leaderboard to be populated.
            MaxResultsCount = 1,
            PlayFabId = player.PlayFabID,
            ProfileConstraints = new PlayerProfileViewConstraints { ShowLinkedAccounts = true }
        };

        PlayFabClientAPI.GetLeaderboardAroundPlayer(
            getLeaderboardAroundPlayerRequest, result => {
                if (result.Leaderboard.Count > 0) {
                    PlayerLeaderboardEntry entry = result.Leaderboard[0];
                    foreach (LinkedPlatformAccountModel account in entry.Profile.LinkedAccounts) {
                        if (account.Platform != LoginIdentityProvider.Steam) { continue; }
                        string steamID = account.PlatformUserId;
                        LogVisitor(player, steamID, currentTime);
                        return;
                    }
                }

                LogVisitor(player, "Unknown...", currentTime);
            }, error => {
                if (error.Error != PlayFabErrorCode.EntityTokenExpired && error.Error != PlayFabErrorCode.NotAuthenticated) {
                    LogVisitor(player, "Unknown...", currentTime);
                    return;
                }

                Authenticate(() => { TryToGetSteamFromPlayFab(player, currentTime); }, () => { LogVisitor(player, "Unknown...", currentTime); });
            }
        );
    }

    private static void LogVisitor(TABGPlayerServer player, string steamID, DateTime currentTime) {
        if (!TryGetVisitor(player.EpicUserName, out VisitorInfo? visitorInfo)) {
            visitorInfo = new VisitorInfo {
                FirstSeen = currentTime,
                LastSeen = currentTime
            };
        }

        DatedString.UpdateDatedStringSet(visitorInfo.DisplayNames, player.PlayerName, currentTime);
        DatedString.UpdateDatedStringSet(visitorInfo.SteamIDs, steamID, currentTime);
        DatedString.UpdateDatedStringSet(visitorInfo.PlayFabIDs, player.PlayFabID, currentTime);
        DatedString.UpdateDatedStringSet(visitorInfo.UnityIDs, player.UnityID, currentTime);
        if (SearchHelper.TryGetPlayerIP(player, out string? ipAddress)) {
            DatedString.UpdateDatedStringSet(visitorInfo.IpAddresses, ipAddress, currentTime);
        }
        visitorInfo.LastSeen = currentTime;

        SaveVisitor(player.EpicUserName, visitorInfo);
    }
}
