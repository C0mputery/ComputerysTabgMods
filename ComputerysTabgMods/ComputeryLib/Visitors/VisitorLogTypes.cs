using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace ComputeryLib.Visitors;

public struct DatedString {
    public string Value { get; set; }
    public DateTime FirstSeen { get; set; }
    public DateTime LastSeen { get; set; }

    internal static void UpdateDatedStringSet(List<DatedString> set, string value, DateTime currentTime) {
        if (set.Count > 0) {
            int lastIndex = set.Count - 1;
            DatedString lastEntry = set[lastIndex];
            if (lastEntry.Value == value) {
                lastEntry.LastSeen = currentTime;
                set[lastIndex] = lastEntry;
                return;
            }
        }
        set.Add(
            new DatedString {
                Value = value,
                FirstSeen = currentTime,
                LastSeen = currentTime
            }
        );
    }
}

public enum ModerationActionType { Kick, Ban }

public class ModerationAction {
    [JsonConverter(typeof(StringEnumConverter))]
    public ModerationActionType Type { get; set; }

    public string? Reason { get; set; }
    public string IssuedBy { get; set; } = "Server";
    public DateTime IssuedAt { get; set; }
    public DateTime? Expires { get; set; }
    public DateTime? EndedAt { get; set; }
}

public enum AntiCheatIncidentType { Death, DupeAttempt }

public class AntiCheatIncident {
    [JsonConverter(typeof(StringEnumConverter))]
    public AntiCheatIncidentType Type { get; set; }

    public string Reason { get; set; } = string.Empty;
    public DateTime At { get; set; }
}

public class SessionEntry {
    public DateTime Joined { get; set; }
    public DateTime Left { get; set; }
    public uint? PingMin { get; set; }
    public uint? PingAvg { get; set; }
    public uint? PingMax { get; set; }
    public ulong? PacketsSent { get; set; }
    public ulong? PacketsLost { get; set; }
    public float? PacketLossAvg { get; set; }
    public float? PacketLossMax { get; set; }
}

public class MessageEntry {
    public DateTime At { get; set; }
    public string Message { get; set; } = string.Empty;
    public bool Thrown { get; set; }
}

public class KillEntry {
    public DateTime At { get; set; }
    public string? Killer { get; set; }
    public string Victim { get; set; } = string.Empty;
}

public class VisitorInfo {
    public List<DatedString> DisplayNames { get; set; } = [];
    public List<DatedString> SteamIDs { get; set; } = [];
    public List<DatedString> PlayFabIDs { get; set; } = [];
    public List<DatedString> UnityIDs { get; set; } = [];
    public List<DatedString> IpAddresses { get; set; } = [];
    public DateTime FirstSeen { get; set; }
    public DateTime LastSeen { get; set; }
    public uint PermissionLevel { get; set; }
    public List<ModerationAction> ModerationHistory { get; set; } = [];
    public uint Sessions { get; set; }
    public TimeSpan PlayTime { get; set; }
    public uint Kills { get; set; }
    public uint Deaths { get; set; }
    public List<AntiCheatIncident> AntiCheatHistory { get; set; } = [];
}
