using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using ComputeryLib.Commands;
using ComputeryLib.Helpers;
using ComputeryLib.MessageLogging;
using ComputeryLib.Utilities;
using ComputeryLib.Visitors;
using HarmonyLib;
using UnityEngine;

namespace ComputeryLib;

[DefaultExecutionOrder(-int.MaxValue / 10)]
[BepInIncompatibility("citrusbird.tabg.citruslib")]
[BepInIncompatibility("com.starterpack.tabg.contagious")]
[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin {
    internal new static ManualLogSource Logger = null!;
    internal new static ConfigFile Config = null!;
    internal static readonly Harmony Harmony = new Harmony(PluginInfo.PLUGIN_GUID);

    private void Awake() {
        Logger = base.Logger;
        Config = base.Config;
        ConfigArrayHelper.RegisterConverters();

        Logger.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} is loaded!");

        if (GameSettingsUtility.GameMode != GameMode.BattleRoyale) { Logger.LogWarning("Battle Royale is the only officially supported (landfall) game mode game!!! You've configured it to something else, expect issues."); }
        ApplyPatches();

        MessageLogger.InitializeLogger();
        VisitorLogMigration.MigrateLegacyVisitorLog();

        Logger.LogInfo("Applied patches.");
    }

    private static void ApplyPatches() {
        Harmony.PatchAll(Assembly.GetExecutingAssembly());
        LoggerImprover.ApplyHeartbeatPatch();
    }

    private void Start() { ChatCommandManager.RegisterCommands(); }
}
