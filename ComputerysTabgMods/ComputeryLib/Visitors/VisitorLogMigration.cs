using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ComputeryLib.Helpers;
using Newtonsoft.Json;

namespace ComputeryLib.Visitors;

internal static class VisitorLogMigration {
    private static readonly string OldVisitorDirectory = Path.Combine(PersistentDataHelper.PersistentDataPath, "Visitors");
    private static readonly string OldMessageLogDirectory = Path.Combine(PersistentDataHelper.PersistentDataPath, "MessageLogs");
    private static readonly Regex OldMessageLogLine = new Regex(@"^\[(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\] (\[THROWN\] )?(.*)$");

    internal static void MigrateToPlayerFolders() {
        int moved = MoveIntoPlayerFolders(OldVisitorDirectory, "*.json", VisitorLog.VisitorFileName, File.Move);
        moved += MoveIntoPlayerFolders(OldMessageLogDirectory, "*.log", "Messages.jsonl", ConvertMessageLog);
        if (moved > 0) { Plugin.Logger.LogInfo($"Moved {moved} files into player folders in {PersistentDataHelper.PersistentDataPath}."); }
    }

    private static int MoveIntoPlayerFolders(string oldDirectory, string searchPattern, string fileName, Action<string, string> move) {
        if (!Directory.Exists(oldDirectory)) { return 0; }

        int moved = 0;
        foreach (string oldPath in Directory.GetFiles(oldDirectory, searchPattern)) {
            string newPath = PersistentDataHelper.CreatePlayerFilePath(Path.GetFileNameWithoutExtension(oldPath), fileName);
            if (File.Exists(newPath)) {
                Plugin.Logger.LogWarning($"Not moving {oldPath}, {newPath} already exists.");
                continue;
            }
            move(oldPath, newPath);
            moved++;
        }
        if (Directory.GetFileSystemEntries(oldDirectory).Length == 0) { Directory.Delete(oldDirectory); }
        return moved;
    }

    private static void ConvertMessageLog(string oldPath, string newPath) {
        List<MessageEntry> entries = [];
        foreach (string line in File.ReadAllLines(oldPath)) {
            Match match = OldMessageLogLine.Match(line);
            if (!match.Success) {
                if (entries.Count > 0) { entries[entries.Count - 1].Message += "\n" + line; }
                continue;
            }
            DateTime at = DateTime.ParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            entries.Add(new MessageEntry { At = at, Message = match.Groups[3].Value, Thrown = match.Groups[2].Success });
        }
        File.WriteAllText(newPath, string.Concat(entries.Select(entry => JsonConvert.SerializeObject(entry) + "\n")));
        File.Delete(oldPath);
    }
}
