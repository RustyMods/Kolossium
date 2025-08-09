using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using ServerSync;
using YamlDotNet.Serialization;

namespace Kolossium;

public static class StoreMan
{
    private static readonly string RootFolder = Paths.ConfigPath + Path.DirectorySeparatorChar + "Kolossium";
    private static readonly string FileName = "Store.yml";
    private static readonly string FilePath = RootFolder + Path.DirectorySeparatorChar + FileName;

    private static readonly CustomSyncedValue<string> m_serverStore = new(KolossiumPlugin.ConfigSync, "KolossiumStore", "");
    private static List<StoreItem> m_data = new();
    
    public static List<StoreItem> GetStoreItems() => m_data;
    
    public static void SetupStoreSync()
    {
        m_serverStore.ValueChanged += () =>
        {
            if (!ZNet.instance || ZNet.instance.IsServer()) return;
            // Client only
            var deserializer = new DeserializerBuilder().Build();
            try
            {
                m_data = deserializer.Deserialize<List<StoreItem>>(m_serverStore.Value);
            }
            catch
            {
                KolossiumPlugin.KolossiumLogger.LogWarning("Failed to retrieve server leaderboard");
            }
        };
    }

    private static void SetupFileWatch()
    {
        var watcher = new FileSystemWatcher(RootFolder, FileName);
        watcher.SynchronizingObject = ThreadingHelper.SynchronizingObject;
        watcher.EnableRaisingEvents = true;
        watcher.NotifyFilter = NotifyFilters.LastWrite;

        void OnChanged(object sender, FileSystemEventArgs args)
        {
            try
            {
                var deserializer = new DeserializerBuilder().Build();
                var data = deserializer.Deserialize<List<StoreItem>>(File.ReadAllText(FilePath));
                m_data = data;
                UpdateServerStore();
            }
            catch
            {
                KolossiumPlugin.KolossiumLogger.LogWarning("Failed to parse: " + Path.GetFileName(FilePath));
            }
        }

        watcher.Changed += OnChanged;
        watcher.Created += OnChanged;
        watcher.Deleted += OnChanged;
    }

    private static void UpdateServerStore()
    {
        var serializer = new SerializerBuilder().Build();
        var data = serializer.Serialize(m_data);
        m_serverStore.Value = data;
    }
    
    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Awake))]
    private static class ZNet_Awake_Patch
    {
        private static void Postfix() => Read();
    }

    private static void Read()
    {
        if (!ZNet.instance || !ZNet.instance.IsServer()) return;
        if (!Directory.Exists(RootFolder)) Directory.CreateDirectory(RootFolder);
        if (!File.Exists(FilePath))
        {
            var example = new List<StoreItem>();
            example.Add(new StoreItem()
            {
                ItemName = "ItemName",
                Amount = 1,
                Cost = 1,
                Quality = 1
            });
            var serializer = new SerializerBuilder().Build();
            File.WriteAllText(FilePath, serializer.Serialize(example));
        }
        else
        {
            var deserializer = new DeserializerBuilder().Build();
            var data = File.ReadAllText(FilePath);
            m_data = deserializer.Deserialize<List<StoreItem>>(data);
            m_serverStore.Value = data;
        }
        SetupFileWatch();
    }
    
    [Serializable]
    public class StoreItem
    {
        public string ItemName = "";
        public int Amount;
        public int Cost;
        public int Quality;
    }
}