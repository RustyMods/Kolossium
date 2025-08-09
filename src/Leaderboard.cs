using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using ServerSync;
using YamlDotNet.Serialization;

namespace Kolossium;

public static class Leaderboard
{
    private static readonly string RootFolder = Paths.ConfigPath + Path.DirectorySeparatorChar + "Kolossium";
    private static readonly string FileName = "Leaderboard.yml";
    private static readonly string FilePath = RootFolder + Path.DirectorySeparatorChar + FileName;
    private static readonly CustomSyncedValue<string> m_serverLeaderboard = new(KolossiumPlugin.ConfigSync, "KolossiumLeaderboard", "");
    private static Dictionary<string, LeaderboardData> m_data = new();

    public static void SetupLeaderboardSync()
    {
        m_serverLeaderboard.ValueChanged += () =>
        {
            if (!ZNet.instance || ZNet.instance.IsServer()) return;
            // Client only
            var deserializer = new DeserializerBuilder().Build();
            try
            {
                m_data = deserializer.Deserialize<Dictionary<string, LeaderboardData>>(m_serverLeaderboard.Value);
            }
            catch
            {
                KolossiumPlugin.KolossiumLogger.LogWarning("Failed to retrieve server leaderboard");
            }
        };
    }

    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Awake))]
    private static class ZNet_Awake_Patch
    {
        private static void Postfix() => Read();
    }

    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Save))]
    private static class ZNet_Save_Patch
    {
        private static void Prefix() => Save();
    }

    public static Dictionary<string, LeaderboardData> GetLeaderboardData() => m_data;

    // Server only
    private static void Read()
    {
        if (!ZNet.instance || !ZNet.instance.IsServer()) return;
        if (!Directory.Exists(RootFolder)) Directory.CreateDirectory(RootFolder);
        if (!File.Exists(FilePath)) return;
        var deserializer = new DeserializerBuilder().Build();
        var data = File.ReadAllText(FilePath);
        m_data = deserializer.Deserialize<Dictionary<string, LeaderboardData>>(data);
        m_serverLeaderboard.Value = data;
    }

    // Server only
    public static void Save()
    {
        if (!ZNet.instance || !ZNet.instance.IsServer()) return;
        if (!Directory.Exists(RootFolder)) Directory.CreateDirectory(RootFolder);
        var serializer = new SerializerBuilder().Build();
        var data = serializer.Serialize(m_data);
        File.WriteAllText(FilePath, data);
    }

    // Server only
    public static void Update(string playerName, bool won)
    {
        m_data.AddOrIncrement(playerName, won);
        UpdateServerLeaderboard();
    }

    // Server only
    private static void UpdateServerLeaderboard()
    {
        var serializer = new SerializerBuilder().Build();
        m_serverLeaderboard.Value = serializer.Serialize(m_data);
    }

    private static void AddOrIncrement(this Dictionary<string, LeaderboardData> dict, string playerName, bool won)
    {
        if (won)
        {
            if (dict.ContainsKey(playerName)) dict[playerName].Wins++;
            else dict[playerName] = new LeaderboardData() { Wins = 1 };
        }
        else
        {
            if (dict.ContainsKey(playerName)) dict[playerName].Losses++;
            else dict[playerName] = new LeaderboardData() { Losses = 1 };
        }
    }

    [Serializable]
    public class LeaderboardData
    {
        public int Wins;
        public int Losses;
    }
}