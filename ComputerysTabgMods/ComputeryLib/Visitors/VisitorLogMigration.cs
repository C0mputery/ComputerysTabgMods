using System.Collections.Generic;
using System.IO;
using ComputeryLib.Helpers;
using Newtonsoft.Json;

namespace ComputeryLib.Visitors;

internal static class VisitorLogMigration {
    private static readonly string LegacyVisitorLogPath = Path.Combine(PersistentDataHelper.PersistentDataPath, "VisitorLog.json");

    internal static void MigrateLegacyVisitorLog() {
        if (!File.Exists(LegacyVisitorLogPath)) { return; }

        Dictionary<string, VisitorInfo> legacyVisitors;
        try { legacyVisitors = JsonConvert.DeserializeObject<Dictionary<string, VisitorInfo>>(File.ReadAllText(LegacyVisitorLogPath)) ?? []; }
        catch (JsonException exception) {
            Plugin.Logger.LogError($"Could not read {LegacyVisitorLogPath}, so it was not migrated: {exception.Message}");
            return;
        }

        int migrated = 0;
        foreach ((string epicUserName, VisitorInfo visitorInfo) in legacyVisitors) {
            if (File.Exists(VisitorLog.GetVisitorPath(epicUserName))) { continue; }
            VisitorLog.SaveVisitor(epicUserName, visitorInfo);
            migrated++;
        }
        File.Move(LegacyVisitorLogPath, LegacyVisitorLogPath + ".old");
        Plugin.Logger.LogInfo($"Migrated {migrated} visitors from {LegacyVisitorLogPath} to {VisitorLog.VisitorDirectory}.");
    }
}
