using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ComputeryLib.Helpers;
using Newtonsoft.Json;

namespace ComputeryLib.Visitors;

public class IpBanAction : ModerationAction {
    public string? EpicUserName { get; set; }
}

public static class IpBanLog {
    private static readonly string IpBansPath = Path.Combine(PersistentDataHelper.PersistentDataPath, "IpBans.json");

    private static Dictionary<string, List<IpBanAction>> LoadIpBans() {
        if (!File.Exists(IpBansPath)) { return []; }
        string json = File.ReadAllText(IpBansPath);
        try { return JsonConvert.DeserializeObject<Dictionary<string, List<IpBanAction>>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    private static void SaveIpBans(Dictionary<string, List<IpBanAction>> ipBans) { File.WriteAllText(IpBansPath, JsonConvert.SerializeObject(ipBans, Formatting.Indented)); }

    public static void SetBan(string ipAddress, string? epicUserName, string? reason, DateTime? expiresUtc, string issuedBy) {
        Dictionary<string, List<IpBanAction>> ipBans = LoadIpBans();
        if (!ipBans.TryGetValue(ipAddress, out List<IpBanAction>? history)) {
            history = [];
            ipBans[ipAddress] = history;
        }

        DateTime now = DateTime.UtcNow;
        foreach (IpBanAction previous in history) {
            if (previous.EndedAt == null) { previous.EndedAt = now; }
        }
        history.Add(new IpBanAction { Type = ModerationActionType.Ban, EpicUserName = epicUserName, Reason = reason, IssuedBy = issuedBy, IssuedAt = now, Expires = expiresUtc });
        SaveIpBans(ipBans);
    }

    public static bool RemoveBan(string ipAddress) {
        Dictionary<string, List<IpBanAction>> ipBans = LoadIpBans();
        if (!ipBans.TryGetValue(ipAddress, out List<IpBanAction>? history)) { return false; }

        DateTime now = DateTime.UtcNow;
        bool removed = false;
        foreach (IpBanAction action in history) {
            if (action.EndedAt != null) { continue; }
            action.EndedAt = action.Expires.HasValue && action.Expires.Value <= now ? action.Expires : now;
            removed = true;
        }
        if (removed) { SaveIpBans(ipBans); }
        return removed;
    }

    public static bool TryGetActiveBan(string ipAddress, out string? reason, out DateTime? expiresUtc) {
        reason = null;
        expiresUtc = null;
        Dictionary<string, List<IpBanAction>> ipBans = LoadIpBans();
        if (!ipBans.TryGetValue(ipAddress, out List<IpBanAction>? history)) { return false; }

        IpBanAction? active = history.LastOrDefault(action => action.EndedAt == null);
        if (active == null) { return false; }

        if (active.Expires.HasValue && active.Expires.Value <= DateTime.UtcNow) {
            active.EndedAt = active.Expires;
            SaveIpBans(ipBans);
            return false;
        }

        reason = active.Reason;
        expiresUtc = active.Expires;
        return true;
    }
}
