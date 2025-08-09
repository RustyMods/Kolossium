using BepInEx.Configuration;
using HarmonyLib;
using Managers;
using UnityEngine;

namespace Kolossium;

public class SE_Kolossium : StatusEffect
{
    private static ConfigEntry<KolossiumPlugin.Toggle> _loseSkills = null!;
    private static ConfigEntry<KolossiumPlugin.Toggle> _loseFood = null!;
    private static ConfigEntry<KolossiumPlugin.Toggle> _loseStatus = null!;

    public static void SetupConfigs()
    {
        _loseSkills = KolossiumPlugin.__instance.config("2 - Settings", "Lose Skills", KolossiumPlugin.Toggle.Off,
            "If on, player loses skills on arena death");
        _loseFood = KolossiumPlugin.__instance.config("2 - Settings", "Lose Food", KolossiumPlugin.Toggle.Off,
            "If on, player loses food on arena death");
        _loseStatus = KolossiumPlugin.__instance.config("2 - Settings", "Lose Effects", KolossiumPlugin.Toggle.Off,
            "If on, player loses status effects on arena death");
    }

    public static StatusEffect AddStatus(Player player) => player.GetSEMan().AddStatusEffect(nameof(SE_Kolossium).GetStableHashCode());

    public static bool RemoveStatus(Player player) => player.GetSEMan().RemoveStatusEffect(nameof(SE_Kolossium).GetStableHashCode());

    public static bool HasStatus(Player player) => player.GetSEMan().HaveStatusEffect(nameof(SE_Kolossium).GetStableHashCode());

    public override void Setup(Character character)
    {
        base.Setup(character);
        if (m_character is not Player player) return;
        KMan.m_savedPosition = m_character.transform.position;
        player.SetPVP(true);
    }

    public override void Stop()
    {
        base.Stop();
        if (!m_character.IsDead())
        {
            KMan.OnFailed();
            m_character.TeleportTo(KMan.GetSavedPosition(), Quaternion.identity, true);
        }
    }

    [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.Awake))]
    private static class ObjectDB_Awake_Patch
    {
        private static void Postfix(ObjectDB __instance)
        {
            if (!ZNetScene.instance) return;
            var status = ScriptableObject.CreateInstance<SE_Kolossium>();
            status.name = nameof(SE_Kolossium);
            status.m_name = "$label_kolossium";
            status.m_icon = SpriteManager.RegisterSprite("icon.png");
            status.m_tooltip = "$tooltip_no_penalty";
            status.m_stopMessage = "$msg_failed_kolossium";
            status.m_ttl = 100f;
            __instance.m_StatusEffects.Add(status);
        }
    }
    
    [HarmonyPatch(typeof(Player), nameof(Player.OnDeath))]
    private static class Player_OnDeath_Patch
    {
        private static bool Prefix(Player __instance)
        {
            if (!__instance.m_nview.IsOwner()) return true;
            if (!HasStatus(__instance)) return true;
            RemoveStatus(__instance);

            // heal player to avoid looping on death
            __instance.SetHealth(25f);
            __instance.CreateDeathEffects();

            if (_loseSkills.Value is KolossiumPlugin.Toggle.On)
            {
                __instance.m_skills.OnDeath();
            }

            if (_loseFood.Value is KolossiumPlugin.Toggle.On)
            {
                __instance.m_foods.Clear();
            }

            if (_loseStatus.Value is KolossiumPlugin.Toggle.On)
            {
                __instance.GetSEMan().RemoveAllStatusEffects();
            }

            if (ZNet.m_isServer)
            {
                KMan.OnDeath(__instance.GetPlayerName(), __instance.GetPlayerID());
            }
            else
            {
                // tell server player died to send winner message
                var pkg = KMan.CreateServerPackage(KMan.MessageType.OnDeath, __instance.GetPlayerID(), __instance.GetPlayerName());
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), nameof(KMan.RPC_ToServer), pkg);
            }
            
            // teleport player back
            __instance.TeleportTo(KMan.GetSavedPosition(), Quaternion.identity, true);
            __instance.Message(MessageHud.MessageType.Center, "$msg_kolossium_death");
            
            return false;
        }
    }
}