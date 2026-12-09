using System.IO;
using BepInEx;
using Newtonsoft.Json;

namespace ComputeryLib.Helpers;

internal static class PersistentDataHelper {
    internal static readonly string PersistentDataPath = Path.Combine(Paths.GameRootPath, "ComputeryLibPersistentData");

    static PersistentDataHelper() {
        if (!Directory.Exists(PersistentDataPath)) { Directory.CreateDirectory(PersistentDataPath); }
    }

    internal static string GetPlayerFilePath(string epicUserName, string fileName) { return Path.Combine(PersistentDataPath, epicUserName, fileName); }

    internal static string CreatePlayerFilePath(string epicUserName, string fileName) {
        string playerDirectory = Path.Combine(PersistentDataPath, epicUserName);
        Directory.CreateDirectory(playerDirectory);
        return Path.Combine(playerDirectory, fileName);
    }

    internal static void AppendJsonLine(string path, object entry) { File.AppendAllText(path, JsonConvert.SerializeObject(entry) + "\n"); }
}
