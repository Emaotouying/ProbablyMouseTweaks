using UnityEngine;

namespace ProbablyMouseTweaks.Core
{
    // Mod 配置：由官方 ModHelper 配置系统托管（ModConfigs/<modId>.json，模组菜单里有配置面板）。
    internal static class ModSettings
    {
        private const string SettingsKeyId = "settings_key";
        private const string TriggerKeyId = "trigger_key";
        private static string _modId;
        internal static string Text(string key) => ModHelper.GetLocalized(_modId, key);
        private static ConfigEntry<KeyCode> _settingsKey;
        private static ConfigEntry<KeyCode> _triggerKey;

        internal static KeyCode SettingsKey
        {
            get => _settingsKey.Value;
            set => _settingsKey.Set(value);
        }

        // 功能触发键（左键拖拽中按下它触发快捷应用）。默认右键。
        internal static KeyCode TriggerKey
        {
            get { return _triggerKey == null ? KeyCode.Mouse1 : _triggerKey.Value; }
            set { if (_triggerKey != null) _triggerKey.Set(value); }
        }

        internal static void Initialize(string modId)
        {
            _modId = modId;
            ModConfig config = ModHelper.GetConfig(modId);
            _settingsKey = config.DefineEnum(SettingsKeyId, KeyCode.Home, "General",
                () => Text("panel_binding"), tooltip: () => Text("panel_tooltip"));
            _triggerKey = config.DefineEnum(TriggerKeyId, KeyCode.Mouse1, "General",
                () => Text("trigger_binding"), tooltip: () => Text("trigger_tooltip"));
        }
    }
}
