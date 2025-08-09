using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Kolossium.Managers;
using Managers;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Valheim.UI;
using Object = UnityEngine.Object;

namespace Kolossium;

public static class UI
{
    private static GameObject m_root = null!;
    private static GameObject m_item = null!;
    private static GameObject m_storeItem = null!;
    private static Sprite m_otherPlatformPlayerPic = null!;
    private static ConfigEntry<float> m_scale = null!;
    private static ConfigEntry<KolossiumPlugin.Toggle> m_useLeaderboard = null!;
    private static ConfigEntry<KolossiumPlugin.Toggle> m_useStore = null!;
    private static ConfigEntry<PanelType> m_panelBackground = null!;
    public enum PanelType {Opaque, Transparent}

    [HarmonyPatch(typeof(SessionPlayerListEntry), nameof(SessionPlayerListEntry.UpdateProfilePicture))]
    private static class SessionPlayerListEntry_UpdateProfilePicture_Patch
    {
        private static void Postfix(SessionPlayerListEntry __instance)
        {
            var playerName = __instance._characterName;
            var sprite = __instance._gamerpic.sprite;
            KolossiumUI.m_playerAvatars[playerName] = sprite;
        }
    }

    public class KolossiumUI : MonoBehaviour
    {
        public static KolossiumUI? instance;

        public GameObject m_registrationContent = null!;
        public GameObject m_leaderboardContent = null!;
        public GameObject m_storeContent = null!;
        
        public GameObject m_registrationSelected = null!;
        public GameObject m_leaderboardSelected = null!;
        public GameObject m_storeSelected = null!;
        
        public RectTransform m_registrationListRoot = null!;
        public RectTransform m_leaderboardListRoot = null!;
        public RectTransform m_storeListRoot = null!;
        
        public Text m_actionButtonText = null!;
        public Text m_storeTooltip = null!;
        public RectTransform m_storeTooltipRect = null!;
        public VerticalLayoutGroup m_storeTooltipContent = null!;
        public GameObject m_currency = null!;
        public Image m_currencyIcon = null!;
        public Text m_currencyText = null!;
        
        public Text m_title = null!;
        public GameObject m_leaderboard = null!;
        public GameObject m_store = null!;
        public Image m_panel = null!;
        public Button m_actionButton = null!;
        
        public ItemDrop.ItemData? m_selectedStoreItem;
        public int m_selectedStoreItemCost;
        public static readonly Dictionary<string, Sprite> m_playerAvatars = new();

        public enum Tab
        {
            Registry,
            Leaderboard,
            Store
        };

        public Tab m_currentTab = Tab.Registry;

        public void Awake()
        {
            instance = this;
            m_panel = transform.Find("Panel").GetComponent<Image>();
            m_title = transform.Find("Panel/Title").GetComponent<Text>();
            transform.Find("Panel/Back").GetComponent<Button>().onClick.AddListener(OnBack);
            transform.Find("Panel/Register").GetComponent<Button>().onClick.AddListener(OnClick);
            m_actionButtonText = transform.Find("Panel/Register/Label").GetComponent<Text>();
            m_actionButton = transform.Find("Panel/Register").GetComponent<Button>();
            m_registrationSelected = transform.Find("Panel/TabButtons/Registration/Selected").gameObject;
            m_leaderboardSelected = transform.Find("Panel/TabButtons/Leaderboard/Selected").gameObject;
            m_storeSelected = transform.Find("Panel/TabButtons/Store/Selected").gameObject;
            transform.Find("Panel/TabButtons/Registration").GetComponent<Button>().onClick.AddListener(ShowRegistration);
            transform.Find("Panel/TabButtons/Leaderboard").GetComponent<Button>().onClick.AddListener(ShowLeaderboard);
            transform.Find("Panel/TabButtons/Store").GetComponent<Button>().onClick.AddListener(ShowStore);
            m_leaderboard = transform.Find("Panel/TabButtons/Leaderboard").gameObject;
            m_store = transform.Find("Panel/TabButtons/Store").gameObject;
            m_registrationListRoot = transform.Find("Panel/TabContent/Registration/playerList/Viewport/Content").GetComponent<RectTransform>();
            m_leaderboardListRoot = transform.Find("Panel/TabContent/Leaderboard/playerList/Viewport/Content").GetComponent<RectTransform>();
            m_storeListRoot = transform.Find("Panel/TabContent/Store/itemList/Viewport/Content").GetComponent<RectTransform>();

            m_registrationContent = transform.Find("Panel/TabContent/Registration").gameObject;
            m_leaderboardContent = transform.Find("Panel/TabContent/Leaderboard").gameObject;
            m_storeContent = transform.Find("Panel/TabContent/Store").gameObject;
            m_storeTooltip = transform.Find("Panel/TabContent/Store/tooltip/Viewport/Content/tooltip").GetComponent<Text>();
            m_storeTooltipRect = transform.Find("Panel/TabContent/Store/tooltip/Viewport/Content/tooltip").GetComponent<RectTransform>();
            m_storeTooltipContent = transform.Find("Panel/TabContent/Store/tooltip/Viewport/Content").GetComponent<VerticalLayoutGroup>();

            m_currency = transform.Find("Panel/Currency").gameObject;
            m_currencyIcon = transform.Find("Panel/Currency").GetComponent<Image>();
            m_currencyText = transform.Find("Panel/Currency/Label").GetComponent<Text>();
            
            ShowRegistration();
            SetClickText();
            OnFightStateUpdate(KMan.m_fightState);
            
            m_leaderboard.SetActive(m_useLeaderboard.Value is KolossiumPlugin.Toggle.On);
            m_store.SetActive(m_useStore.Value is KolossiumPlugin.Toggle.On);
            m_panel.color = m_panelBackground.Value is PanelType.Opaque ? Color.white : Color.clear;
        }

        public void Update()
        {
            if (!ZInput.GetKeyDown(KeyCode.Escape)) return;
            OnBack();
        }

        public void OnFightStateUpdate(KMan.FightState state)
        {
            m_title.text = Localization.instance.Localize($"$label_kolossium ($label_{state.ToString().ToLower()})");
        }

        public void SetClickText()
        {
            switch (m_currentTab)
            {
                case Tab.Registry:
                    m_actionButtonText.text = Localization.instance.Localize(KMan.IsRegistered() ? "$label_unregister" : "$label_register");
                    break;
                case Tab.Leaderboard:
                    m_actionButtonText.text = Localization.instance.Localize("$label_refresh");
                    break;
                case Tab.Store:
                    m_actionButtonText.text = Localization.instance.Localize("$label_buy");
                    break;
            }
        }

        public void ClearRegisteredPlayerList()
        {
            foreach (Transform child in m_registrationListRoot)
            {
                Destroy(child.gameObject);
            }
        }

        public void ClearLeaderboardItems()
        {
            foreach (Transform child in m_leaderboardListRoot)
            {
                Destroy(child.gameObject);
            }
        }

        public void ClearStoreItems()
        {
            foreach (Transform child in m_storeListRoot)
            {
                Destroy(child.gameObject);
            }
        }

        public void ShowStore()
        {
            m_registrationContent.SetActive(false);
            m_registrationSelected.SetActive(false);
            m_leaderboardContent.SetActive(false);
            m_leaderboardSelected.SetActive(false);
            m_storeContent.SetActive(true);
            m_storeSelected.SetActive(true);
            m_currency.SetActive(true);
            m_actionButton.interactable = false;

            ClearStoreItems();
            
            foreach (var storeItem in StoreMan.GetStoreItems())
            {
                if (ObjectDB.instance.GetItemPrefab(storeItem.ItemName) is not { } itemPrefab) continue;
                var data = itemPrefab.GetComponent<ItemDrop>().m_itemData.Clone();
                data.m_dropPrefab = itemPrefab;
                data.m_stack = storeItem.Amount;
                data.m_quality = storeItem.Quality;
                AddStoreItem(data, storeItem.Cost);
            }

            SetStoreTooltip(null);
            m_currentTab = Tab.Store;
            SetClickText();
            SetCurrency();
        }

        public void ShowRegistration()
        {
            m_registrationContent.SetActive(true);
            m_registrationSelected.SetActive(true);
            m_leaderboardContent.SetActive(false);
            m_leaderboardSelected.SetActive(false);
            m_storeContent.SetActive(false);
            m_storeSelected.SetActive(false);
            m_currency.SetActive(false);
            m_actionButton.interactable = true;

            ClearRegisteredPlayerList();
            ClearLeaderboardItems();
            
            foreach (var player in KMan.GetRegisteredPlayerNames())
            {
                AddRegisteredPlayer(player, player);
            }
            m_currentTab = Tab.Registry;
            SetClickText();
        }

        public void ShowLeaderboard()
        {
            m_registrationContent.SetActive(false);
            m_registrationSelected.SetActive(false);
            m_leaderboardContent.SetActive(true);
            m_leaderboardSelected.SetActive(true);
            m_storeContent.SetActive(false);
            m_storeSelected.SetActive(false);
            m_currency.SetActive(false);
            m_actionButton.interactable = true;

            ClearRegisteredPlayerList();
            ClearLeaderboardItems();

            var data = Leaderboard.GetLeaderboardData();
            if (data.Count <= 0) return;

            int CalculatePoints(int wins, int losses)
            {
                return (wins * 3) - losses; // 3 points per win, -1 per loss
                // Or use: return wins * 2 + Math.Max(0, wins - losses);
            }
            
            var sortedPlayers = data
                .OrderByDescending(x => CalculatePoints(x.Value.Wins, x.Value.Losses))
                .ToList();
            
            for (int i = 0; i < sortedPlayers.Count; i++)
            {
                var kvp = sortedPlayers[i];
                var playerName = kvp.Key;
                int rank = i + 1;
                int points = CalculatePoints(kvp.Value.Wins, kvp.Value.Losses);

                AddLeaderboardItem(playerName, $"{playerName}, Rank {rank} ({points} pts)");
            }

            m_currentTab = Tab.Leaderboard;
            SetClickText();
        }

        public void SetCurrency()
        {
            var item = KMan.GetCurrencyData();
            var amount = Player.m_localPlayer.GetInventory().CountItems(item.m_shared.m_name);
            m_currencyText.text = Localization.instance.Localize($"x{amount}");
            m_currencyIcon.sprite = item.GetIcon();
        }

        public void AddRegisteredPlayer(string playerName, string text)
        {
            var item = Instantiate(m_item, m_registrationListRoot);
            var image = item.transform.Find("PlayerIcon").GetComponent<Image>();
            image.sprite = m_playerAvatars.TryGetValue(playerName, out Sprite avatar) ? avatar : m_otherPlatformPlayerPic;
            item.GetComponentInChildren<Text>().text = Localization.instance.Localize(text);
        }

        public void AddLeaderboardItem(string playerName, string text)
        {
            var item = Instantiate(m_item, m_leaderboardListRoot);
            var image = item.transform.Find("PlayerIcon").GetComponent<Image>();
            image.sprite = m_playerAvatars.TryGetValue(playerName, out Sprite avatar) ? avatar : m_otherPlatformPlayerPic;
            item.GetComponentInChildren<Text>().text = Localization.instance.Localize(text);
        }

        public void AddStoreItem(ItemDrop.ItemData item, int cost)
        {
            var element = Instantiate(m_storeItem, m_storeListRoot);
            var button = element.GetComponent<Button>();
            var image = element.transform.Find("icon").GetComponent<Image>();
            var text = element.transform.Find("text").GetComponent<Text>();
            var currencyIcon = element.transform.Find("currencyIcon").GetComponent<Image>();
            var currencyText = element.transform.Find("currencyText").GetComponent<Text>();
            image.sprite = item.GetIcon();
            text.text = Localization.instance.Localize(item.m_shared.m_name);
            if (item.m_stack > 1)
            {
                text.text += " x" + item.m_stack;
            }
            currencyIcon.sprite = KMan.GetCurrencyData().GetIcon();
            currencyText.text = "x" + cost;
            button.onClick.AddListener(() =>
            {
                SetStoreTooltip(item, cost);
                m_selectedStoreItem = item;
                m_selectedStoreItemCost = cost;
                var currency = KMan.GetCurrencyData();
                var amount = Player.m_localPlayer.GetInventory().CountItems(currency.m_shared.m_name);
                m_actionButton.interactable = cost <= amount;
            });
        }

        public void SetStoreTooltip(ItemDrop.ItemData? item, int cost = 1)
        {
            if (item == null)
            {
                m_storeTooltip.text = "";
            }
            else
            {
                StringBuilder builder = new StringBuilder();
                builder.Append($"<color=yellow>{item.m_shared.m_name}</color> " + "\n\n");
                builder.Append(item.GetTooltip() + "\n\n");
                builder.Append($"$label_cost: {cost} {KMan.GetCurrencyData().m_shared.m_name}");
                m_storeTooltip.text = Localization.instance.Localize(builder.ToString());
            }
            
            Canvas.ForceUpdateCanvases();
            float height = GetTextPreferredHeight(m_storeTooltip, m_storeTooltipRect);
            height += m_storeTooltipContent.padding.top + m_storeTooltipContent.padding.bottom;
            float minHeight = 480f;
            float finalHeight = Mathf.Max(height, minHeight);
            float width = m_storeTooltipRect.sizeDelta.x;
            m_storeTooltipRect.sizeDelta.Set(width, finalHeight);
        }
        public void OnBack()
        {
            Destroy(gameObject);
            if (Settings.instance) Settings.instance.OnBack();
        }

        public void OnClick()
        {
            switch (m_currentTab)
            {
                case Tab.Registry:
                    KMan.OnRegister();
                    SetClickText();
                    ShowRegistration();
                    break;
                case Tab.Leaderboard:

                    break;
                case Tab.Store:
                    if (m_selectedStoreItem == null) return;
                    // not interactable if player does not have required currency amount
                    var currency = KMan.GetCurrencyData();
                    Player.m_localPlayer.GetInventory().RemoveItem(currency.m_shared.m_name, m_selectedStoreItemCost);
                    Player.m_localPlayer.GetInventory().AddItem(m_selectedStoreItem);
                    SetCurrency();
                    SetStoreTooltip(null);
                    m_selectedStoreItem = null;
                    m_actionButton.interactable = false;
                    break;
            }
        }
    }

    public class StoreItemHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image m_background = null!;

        public void Awake()
        {
            m_background = GetComponent<Image>();
            m_background.color = new Color(0f, 0f, 0f, 0.5f);
        }
        public void OnPointerEnter(PointerEventData eventData)
        {
            m_background.color = new Color(1f, 1f, 0f, 0.5f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            m_background.color = new Color(0f, 0f, 0f, 0.5f);
        }
    }
    
    private static float GetTextPreferredHeight(Text text, RectTransform rect)
    {
        if (string.IsNullOrEmpty(text.text)) return 0f;
        
        TextGenerator textGen = text.cachedTextGenerator;
        
        var settings = text.GetGenerationSettings(rect.rect.size);
        float preferredHeight = textGen.GetPreferredHeight(text.text, settings);

        return preferredHeight;
    }

    public static void Setup()
    {
        m_root = AssetManager.GetAssetBundle("kolossiumbundle").LoadAsset<GameObject>("Kolossium_UI");
        m_item = AssetManager.GetAssetBundle("kolossiumbundle").LoadAsset<GameObject>("Kolossium_item");
        m_storeItem = AssetManager.GetAssetBundle("kolossiumbundle").LoadAsset<GameObject>("Kolossium_store_item");
        m_storeItem.AddComponent<StoreItemHover>();
        m_scale = KolossiumPlugin.__instance.config("2 - Settings", "Panel Scale", 1f, "Set scale of panel");
        m_useLeaderboard = KolossiumPlugin.__instance.config("2 - Settings", "Use Leaderboard", KolossiumPlugin.Toggle.On, "If on, leaderboard tab is available");
        m_useLeaderboard.SettingChanged += (sender, args) =>
        {
            if (KolossiumUI.instance == null) return;
            KolossiumUI.instance.m_leaderboard.SetActive(m_useLeaderboard.Value is KolossiumPlugin.Toggle.On);
            KolossiumUI.instance.ShowRegistration();
        };
        m_useStore = KolossiumPlugin.__instance.config("2 - Settings", "Use Store", KolossiumPlugin.Toggle.On, "If on, store tab is available");
        m_useStore.SettingChanged += (sender, args) =>
        {
            if (KolossiumUI.instance == null) return;
            KolossiumUI.instance.m_store.SetActive(m_useStore.Value is KolossiumPlugin.Toggle.On);
            KolossiumUI.instance.ShowRegistration();
        };
        m_panelBackground =
            KolossiumPlugin.__instance.config("2 - Settings", "Background", PanelType.Opaque, "Set background panel");
        m_panelBackground.SettingChanged += (sender, args) =>
        {
            if (KolossiumUI.instance == null) return;
            KolossiumUI.instance.m_panel.color = m_panelBackground.Value is PanelType.Opaque ? Color.white : Color.clear;
        };
        
        var rect = m_root.GetComponent<RectTransform>();
        rect.localScale = Vector3.one * m_scale.Value;
        m_scale.SettingChanged += (_,_) =>
        {
            rect.localScale = Vector3.one * m_scale.Value;
            if (KolossiumUI.instance != null) KolossiumUI.instance.GetComponent<RectTransform>().localScale = Vector3.one * m_scale.Value;
        };
    }

    private static void OnKolossium()
    {
        Menu.instance.OnCurrentPlayers();
        if (Menu.instance.m_currentPlayersInstance && Menu.instance.m_currentPlayersInstance.TryGetComponent(out SessionPlayerList component)) component.OnBack();
        if (Settings.instance) Settings.instance.OnBack();
        Object.Instantiate(m_root, Menu.instance.transform);
        Menu.instance.m_closeMenuState = Menu.CloseMenuState.SettingsOpen;
    }
    
    [HarmonyPatch(typeof(Menu), nameof(Menu.Start))]
    private static class Menu_Start_Patch
    {
        private static void Postfix(Menu __instance)
        {
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabContent");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Registration", "Panel/TabButtons/Gameplay");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Registration/Selected", "Panel/TabButtons/Gameplay/Selected");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Leaderboard", "Panel/TabButtons/Gameplay");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Leaderboard/Selected", "Panel/TabButtons/Gameplay/Selected");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Store", "Panel/TabButtons/Gameplay");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/TabButtons/Store/Selected", "Panel/TabButtons/Gameplay/Selected");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/HeaderLine");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/Back");
            m_root.CopySpriteAndMaterial(__instance.m_settingsPrefab, "Panel/Register", "Panel/Ok");
            
            m_root.CopyButtonState(__instance.m_settingsPrefab, "Panel/Back");
            m_root.CopyButtonState(__instance.m_settingsPrefab, "Panel/Register", "Panel/Ok");

            var tabSpriteState = __instance.m_settingsPrefab.transform.Find("Panel/TabButtons/Gameplay").GetComponent<Button>().spriteState;
            foreach (var button in m_root.transform.Find("Panel/TabButtons").GetComponentsInChildren<Button>(true))
            {
                button.spriteState = tabSpriteState;
            }

            var sfx = __instance.m_settingsPrefab.GetComponentInChildren<ButtonSfx>().m_sfxPrefab;
            foreach (var buttonSfx in m_root.GetComponentsInChildren<ButtonSfx>(true))
            {
                buttonSfx.m_sfxPrefab = sfx;
            }
            
            FontManager.SetFont(m_root.GetComponentsInChildren<Text>(true));
            FontManager.SetFont(m_item.GetComponentsInChildren<Text>(true));
            FontManager.SetFont(m_storeItem.GetComponentsInChildren<Text>(true));

            var OnOpenRegistration = Object.Instantiate(__instance.menuEntriesParent.Find("Settings").gameObject, __instance.menuEntriesParent);
            OnOpenRegistration.name = "Kolossium";
            OnOpenRegistration.GetComponentInChildren<TMP_Text>().text = Localization.instance.Localize("$label_kolossium");
            OnOpenRegistration.GetComponent<Button>().onClick.RemoveAllListeners();
            OnOpenRegistration.GetComponent<Button>().onClick.AddListener(OnKolossium);

            m_root.AddComponent<KolossiumUI>();

            m_otherPlatformPlayerPic = __instance.CurrentPlayersPrefab.GetComponent<SessionPlayerList>()._ownPlayer.otherPlatformPlayerPic;
            m_item.transform.Find("PlayerIcon").GetComponent<Image>().material =  __instance.CurrentPlayersPrefab.GetComponent<SessionPlayerList>()._ownPlayer._gamerpic.material;

            SetLocalizedTest();
            Localization.OnLanguageChange += SetLocalizedTest;
        }
    }
    
    private static void SetLocalizedTest()
    {
        m_root.SetText("Panel/Title", "$label_kolossium");
        m_root.SetText("Panel/TabButtons/Registration/Label", "$label_registry");
        m_root.SetText("Panel/TabButtons/Registration/Selected/LabelSelected", "$label_registry");
        m_root.SetText("Panel/TabButtons/Leaderboard/Label", "$label_leaderboard");
        m_root.SetText("Panel/TabButtons/Leaderboard/Selected/LabelSelected", "$label_leaderboard");
        m_root.SetText("Panel/Back/Label", "$label_back");
        m_root.SetText("Panel/TabButtons/Store/Label", "$label_store");
        m_root.SetText("Panel/TabButtons/Store/Selected/LabelSelected", "$label_store");
    }

    private static void SetText(this GameObject prefab, string childName, string text)
    {
        prefab.transform.Find(childName).GetComponent<Text>().text = Localization.instance.Localize(text);
    }

    private static void CopySpriteAndMaterial(this GameObject prefab, GameObject source, string childName, string sourceChildName = "")
    {
        var toImage = prefab.transform.Find(childName).GetComponent<Image>();
        var fromImage = source.transform.Find(sourceChildName.IsNullOrWhiteSpace() ? childName : sourceChildName)
            .GetComponent<Image>();
        toImage.sprite = fromImage.sprite;
        toImage.material = fromImage.material;
    }
    
    private static void CopyButtonState(this GameObject prefab, GameObject source, string childName,
        string sourceChildName = "")
    {
        prefab.transform.Find(childName).GetComponent<Button>().spriteState =
            source.transform.Find(sourceChildName.IsNullOrWhiteSpace() ? childName : sourceChildName).GetComponent<Button>().spriteState;
    }
}