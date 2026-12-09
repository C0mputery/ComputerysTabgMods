using System;
using BepInEx.Logging;
using ComputeryLib.Helpers;
using ComputeryLib.Visitors;

namespace ComputeryLib.MessageLogging;

internal static class MessageLogger {
    private static readonly ManualLogSource Logger = new ManualLogSource("Player Messages");

    private static void LogMessage(string displayName, string epicID, string message, bool wasThrown) {
        DateTime now = DateTime.UtcNow;
        PersistentDataHelper.AppendJsonLine(PersistentDataHelper.CreatePlayerFilePath(epicID, "Messages.jsonl"), new MessageEntry { At = now, Message = message, Thrown = wasThrown });
        string logEntry = $"[{now:yyyy-MM-dd HH:mm:ss}] {(wasThrown ? "[THROWN] " : "")}{message}";
        Logger.LogInfo($"[{displayName}] {logEntry}");
    }

    internal static void InitializeLogger() {
        MessageHelper.OnChatMessage += (player, message, wasThrown) => { LogMessage($"{player.PlayerName} ({player.PlayerIndex})", player.EpicUserName, message, wasThrown); };
    }
}
