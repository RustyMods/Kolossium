using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Kolossium;

public static class KMan
{
    // Configuration
    private static ConfigEntry<Vector3> _kolossiumPosition = null!;
    private static ConfigEntry<string> _rewardItem = null!;
    private static ConfigEntry<int> _rewardAmount = null!;
    private static ConfigEntry<float> _duration = null!;
    
    // State
    private static bool m_registered;
    private static readonly Dictionary<long, string> m_registeredPlayers = new();
    private static readonly Dictionary<long, string> m_activePlayers = new();
    public static Vector3 m_savedPosition = Vector3.zero;
    
    // Constants
    private const int MIN_PLAYERS_TO_START = 2;
    private const int MAX_ACTIVE_PLAYERS = 2;
    private const float SPAWN_RADIUS = 5f;
    
    public enum MessageType { Registration, OnDeath, OnFail }
    public enum FightState { Idle, WaitingForPlayers, InProgress }
    
    public static FightState m_fightState = FightState.Idle;
    
    private static void UpdateFightState()
    {
        var newState = m_activePlayers.Count >= MAX_ACTIVE_PLAYERS ? FightState.InProgress :
                      m_registeredPlayers.Count > 0 ? FightState.WaitingForPlayers :
                      FightState.Idle;

        if (m_fightState == newState) return;
        m_fightState = newState;
        BroadcastFightState();
    }

    #region Configuration & Initialization
    
    public static void SetupConfigs()
    {
        _kolossiumPosition = KolossiumPlugin.__instance.config("2 - Settings", "Arena Position", Vector3.zero, "Set position of arena");
        _rewardItem = KolossiumPlugin.__instance.config("2 - Settings", "Reward Item", "KolossiumToken_RS", "Set reward item");
        _rewardAmount = KolossiumPlugin.__instance.config("2 - Settings", "Reward Amount", 1, "Set reward amount");
        _duration = KolossiumPlugin.__instance.config("2 - Settings", "Fight Duration", 1000f, "Set duration of fight, in seconds");
    }
    
    #endregion

    #region Public API
    
    public static List<string> GetRegisteredPlayerNames() => m_registeredPlayers.Values.ToList();
    public static Vector3 GetSavedPosition() => m_savedPosition;
    public static void SetSavedPosition(Vector3 pos) => m_savedPosition = pos;
    public static bool IsRegistered() => m_registered;
    public static bool CanStartFight() => m_registeredPlayers.Count >= MIN_PLAYERS_TO_START && m_activePlayers.Count == 0;

    public static ItemDrop.ItemData GetCurrencyData()
    {
        var item = ObjectDB.instance.GetItemPrefab(_rewardItem.Value) 
                  ?? ObjectDB.instance.GetItemPrefab("Coins");
        return item.GetComponent<ItemDrop>().m_itemData;
    }
    
    #endregion

    #region Registration System
    
    public static void OnRegister()
    {
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer) return;
        
        if (ZNet.m_isServer)
        {
            HandleRegistration(localPlayer.GetPlayerName(), localPlayer.GetPlayerID());
        }
        else
        {
            var pkg = CreateServerPackage(MessageType.Registration, localPlayer.GetPlayerID(), localPlayer.GetPlayerName());
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), nameof(RPC_ToServer), pkg);
        }
    }

    private static void HandleRegistration(string playerName, long playerID)
    {
        Register(playerName, playerID);
        UpdateFightState(); // Update state after registration change
        TryStartFight();
        BroadcastRegisteredPlayers();
        OnNewRegisteredPlayersList();
    }

    private static void Register(string playerName, long playerID)
    {
        if (m_registeredPlayers.ContainsKey(playerID))
        {
            m_registeredPlayers.Remove(playerID);
            m_registered = false;
            BroadcastChatMessage($"{playerName} $msg_has_unregistered");
        }
        else
        {
            m_registeredPlayers[playerID] = playerName;
            m_registered = true;
            BroadcastChatMessage($"{playerName} $msg_has_registered");
        }
    }
    
    #endregion

    #region Fight Management
    
    private static void TryStartFight()
    {
        if (!CanStartFight()) return;
        var players = m_registeredPlayers.Take(MAX_ACTIVE_PLAYERS).ToList();
        var (player1ID, player1Name) = (players[0].Key, players[0].Value);
        var (player2ID, player2Name) = (players[1].Key, players[1].Value);
                    
        // Move players from registered to active
        foreach (var player in players)
        {
            m_registeredPlayers.Remove(player.Key);
            m_activePlayers[player.Key] = player.Value;
        }

        StartFight(player1ID, player1Name, player2ID, player2Name);
        UpdateFightState(); // Update state when fight starts
        BroadcastChatMessage($"{player1Name} $msg_vs {player2Name} $msg_is_starting");
    }

    private static void StartFight(long player1ID, string player1Name, long player2ID, string player2Name)
    {
        var fightPackage = CreateFightStartPackage(_kolossiumPosition.Value);
        var localPlayerID = Player.m_localPlayer ? Player.m_localPlayer.GetPlayerID() : 0L ;

        // Send to participants
        if (localPlayerID == player1ID || localPlayerID == player2ID)
        {
            // Local player is participating, send to the other player
            var otherPlayerID = localPlayerID == player1ID ? player2ID : player1ID;
            var otherPlayerName = localPlayerID == player1ID ? player2Name : player1Name;
            SendPackageToPlayer(otherPlayerID, otherPlayerName, fightPackage);
            OnStartFight(_kolossiumPosition.Value);
        }
        else
        {
            // Neither participant is local, send to both
            bool sentToPlayer1 = SendPackageToPlayer(player1ID, player1Name, fightPackage);
            bool sentToPlayer2 = SendPackageToPlayer(player2ID, player2Name, fightPackage);
            if (!sentToPlayer1 || !sentToPlayer2)
            {
                KolossiumPlugin.KolossiumLogger.LogDebug("Failed to start fight, canceling");
                m_activePlayers.Clear();
                UpdateFightState();
            }
        }
    }

    private static ZPackage CreateFightStartPackage(Vector3 position)
    {
        var pkg = new ZPackage();
        pkg.Write("StartFight");
        pkg.Write(position);
        return pkg;
    }

    public static void OnDeath(string playerName, long playerID)
    {
        BroadcastChatMessage($"{playerName} $msg_has_died");
        m_activePlayers.Remove(playerID);
        
        if (m_activePlayers.Count > 0)
        {
            var winner = m_activePlayers.First();
            HandleWinner(winner.Value, winner.Key);
            m_activePlayers.Clear();
            
            // Update leaderboard
            Leaderboard.Update(playerName, false); // loser
            Leaderboard.Update(winner.Value, true); // winner
        }
        
        UpdateFightState(); // Update state after fight ends
        TryStartFight(); // Start next fight if possible
    }

    private static void HandleWinner(string winnerName, long winnerID)
    {
        if (ZNet.m_isServer && Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == winnerID)
        {
            OnWin();
        }
        else
        {
            var winnerPackage = new ZPackage();
            winnerPackage.Write("Winner");
            bool sent = SendPackageToPlayer(winnerID, winnerName, winnerPackage);
            if (!sent)
            {
                KolossiumPlugin.KolossiumLogger.LogDebug("Failed to send winner package: " + winnerName);
            }
        }
    }

    public static void OnFailed()
    {
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer || !ZNet.instance) return;
        
        if (ZNet.m_isServer)
        {
            m_activePlayers.Remove(localPlayer.GetPlayerID());
            UpdateFightState(); // Update state when player fails/leaves
            TryStartFight();
        }
        else
        {
            var pkg = CreateServerPackage(MessageType.OnFail, localPlayer.GetPlayerID(), localPlayer.GetPlayerName());
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), nameof(RPC_ToServer), pkg);
        }
    }
    
    #endregion

    #region Network Communication
    
    private static void BroadcastFightState()
    {
        if (!ZNet.m_isServer) return; // Only server broadcasts state
        
        var package = new ZPackage();
        package.Write("FightState");
        package.Write((int)m_fightState);
        package.Write(m_registeredPlayers.Count);
        package.Write(m_activePlayers.Count);
        
        BroadcastPackageToAllPeers(package);
        
        // Update local UI if server is also a client
        OnFightStateChanged(m_fightState, m_registeredPlayers.Count, m_activePlayers.Count);
    }

    private static void BroadcastRegisteredPlayers()
    {
        var package = new ZPackage();
        package.Write("RegisteredPlayers");
        package.Write(m_registeredPlayers.Count);
                
        foreach (var kvp in m_registeredPlayers)
        {
            package.Write(kvp.Key);
            package.Write(kvp.Value);
        }
        
        BroadcastPackageToAllPeers(package);
    }

    public static ZPackage CreateServerPackage(MessageType messageType, long playerID, string playerName)
    {
        var pkg = new ZPackage();
        pkg.Write(messageType.ToString());
        pkg.Write(playerID);
        pkg.Write(playerName);
        return pkg;
    }

    private static void BroadcastChatMessage(string message)
    {
        // Send to all connected peers
        foreach (var peer in ZNet.instance.GetPeers())
        {
            peer.m_rpc.Invoke(nameof(RPC_SendChatMessage), message);
        }

        // Show locally if we're the server
        DisplayChatMessage(message);
    }

    private static void DisplayChatMessage(string message)
    {
        if (!Player.m_localPlayer) return;
        
        var coloredMessage = Localization.instance.Localize(
            $"<color=orange>[$label_kolossium]</color><color=#{ColorUtility.ToHtmlStringRGBA(Color.yellow)}>: {message}</color>");
        Chat.instance.AddString(coloredMessage);
    }

    private static bool SendPackageToPlayer(long playerID, string playerName, ZPackage package)
    {
        var peer = GetPeer(playerID) ?? GetPeer(playerName);
        if (peer == null)
        {
            KolossiumPlugin.KolossiumLogger.LogDebug("Failed to find peer: " + playerName);
            return false;
        }
        peer.m_rpc.Invoke(nameof(RPC_ToClient), package);
        return true;
    }

    private static void BroadcastPackageToAllPeers(ZPackage package)
    {
        foreach (var peer in ZNet.instance.GetPeers())
        {
            peer.m_rpc.Invoke(nameof(RPC_ToClient), package);
        }
    }
    
    #endregion

    #region RPC Handlers
    
    public static void RPC_ToServer(long sender, ZPackage pkg)
    {
        var messageType = pkg.ReadString();
        var playerID = pkg.ReadLong();
        var playerName = pkg.ReadString();
        
        switch (messageType)
        {
            case nameof(MessageType.Registration):
                HandleRegistration(playerName, playerID);
                break;
            case nameof(MessageType.OnDeath):
                OnDeath(playerName, playerID);
                break;
            case nameof(MessageType.OnFail):
                m_activePlayers.Remove(playerID);
                UpdateFightState(); // Update state when player fails
                TryStartFight();
                break;
        }
    }

    public static void RPC_SendChatMessage(ZRpc? rpc, string message)
    {
        DisplayChatMessage(message);
    }

    public static void RPC_ToClient(ZRpc? rpc, ZPackage pkg)
    {
        var messageType = pkg.ReadString();
        switch (messageType)
        {
            case "RegisteredPlayers":
                ParseRegisteredPlayersPackage(pkg);
                OnNewRegisteredPlayersList();
                break;
            case "FightState":
                ParseFightStatePackage(pkg);
                break;
            case "Winner":
                OnWin();
                break;
            case "StartFight":
                var location = pkg.ReadVector3();
                OnStartFight(location);
                break;
        }
    }
    
    #endregion

    #region Client-Side Handlers
    
    private static void ParseRegisteredPlayersPackage(ZPackage pkg)
    {
        m_registeredPlayers.Clear();
        var count = pkg.ReadInt();
        
        for (var i = 0; i < count; i++)
        {
            var playerID = pkg.ReadLong();
            var playerName = pkg.ReadString();
            m_registeredPlayers[playerID] = playerName;
        }
    }

    private static void ParseFightStatePackage(ZPackage pkg)
    {
        var fightState = (FightState)pkg.ReadInt();
        var registeredCount = pkg.ReadInt();
        var activeCount = pkg.ReadInt();
        
        m_fightState = fightState;
        OnFightStateChanged(fightState, registeredCount, activeCount);
    }

    private static void OnFightStateChanged(FightState state, int registeredCount, int activeCount)
    {
        // Update UI with current fight state
        if (UI.KolossiumUI.instance != null)
        {
            UI.KolossiumUI.instance.OnFightStateUpdate(state);
        }
        
        // Show status messages to players
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer) return;
        
        switch (state)
        {
            case FightState.Idle:
                if (registeredCount == 0)
                {
                    // DisplayChatMessage("$msg_kolossium_idle");
                }
                break;
            case FightState.WaitingForPlayers:
                // DisplayChatMessage("$msg_waiting_for_players");
                break;
            case FightState.InProgress:
                if (!m_activePlayers.ContainsKey(localPlayer.GetPlayerID()))
                {
                    DisplayChatMessage("$msg_in_progress");
                }
                break;
        }
    }

    private static void OnNewRegisteredPlayersList()
    {
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer) return;
        
        m_registered = m_registeredPlayers.ContainsKey(localPlayer.GetPlayerID());

        // Update UI
        if (UI.KolossiumUI.instance != null)
        {
            UI.KolossiumUI.instance.ShowRegistration();
            UI.KolossiumUI.instance.SetClickText();
        }
    }

    private static void OnStartFight(Vector3 location)
    {
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer) return;
        
        // Add fight status effect
        var status = SE_Kolossium.AddStatus(localPlayer);
        status.m_ttl = _duration.Value;
        
        // Save current position
        m_savedPosition = localPlayer.transform.position;
        
        // Teleport to arena with random offset
        var randomOffset = Random.insideUnitSphere * SPAWN_RADIUS;
        randomOffset.y = 0f; // Keep on ground level
        localPlayer.TeleportTo(location + randomOffset, Quaternion.identity, true);
    }

    private static void OnWin()
    {
        var localPlayer = Player.m_localPlayer;
        if (!localPlayer) return;
        
        localPlayer.Message(MessageHud.MessageType.Center, "$msg_you_won");
        
        // Give reward
        GiveReward(localPlayer);
        
        // Clean up and return player
        SE_Kolossium.RemoveStatus(localPlayer);
        localPlayer.TeleportTo(m_savedPosition, Quaternion.identity, true);
    }

    private static void GiveReward(Player player)
    {
        var itemPrefab = ObjectDB.instance.GetItemPrefab(_rewardItem.Value);
        if (itemPrefab == null) return;
        
        if (player.GetInventory().AddItem(itemPrefab, _rewardAmount.Value))
        {
            var itemName = itemPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_name;
            player.Message(MessageHud.MessageType.Center, $"$msg_added {itemName} x{_rewardAmount.Value}");
        }
        else
        {
            player.Message(MessageHud.MessageType.Center, "$inventory_full");
        }
    }
    
    #endregion

    #region Utility Methods
    
    private static ZNetPeer? GetPeer(string name)
    {
        return ZNet.instance.GetPeers().FirstOrDefault(peer => peer.m_playerName == name);
    }

    private static ZNetPeer? GetPeer(long uid) => ZNet.instance.GetPeer(uid);
    
    #endregion

    #region Harmony Patches
    
    [HarmonyPatch(typeof(Player), nameof(Player.Save))]
    private static class Player_Save_Patch
    {
        private static void Prefix(Player __instance)
        {
            if (__instance != Player.m_localPlayer || m_savedPosition != Vector3.zero) return;
            SetSavedPosition(__instance.transform.position);
        }
    }

    [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Awake))]
    private static class ZNetScene_Awake_Patch
    {
        private static void Postfix()
        {
            ZRoutedRpc.instance.Register<ZPackage>(nameof(RPC_ToServer), RPC_ToServer);
            
            if (_kolossiumPosition.Value == Vector3.zero && 
                ZoneSystem.instance.GetLocationIcon(Game.instance.m_StartLocation, out Vector3 startTemplePos))
            {
                _kolossiumPosition.Value = startTemplePos + Vector3.up * 2f;
            }
        }
    }
    
    [HarmonyPatch(typeof(ZNet), nameof(ZNet.OnNewConnection))]
    private static class ZNet_OnNewConnection_Patch
    {
        private static void Postfix(ZNetPeer peer)
        {
            peer.m_rpc.Register<ZPackage>(nameof(RPC_ToClient), RPC_ToClient);
            peer.m_rpc.Register<string>(nameof(RPC_SendChatMessage), RPC_SendChatMessage);
        }
    }
    
    #endregion
}