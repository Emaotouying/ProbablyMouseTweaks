using UnityEngine;

namespace ProbablyMouseTweaks.Core
{
    // Mod 配置：由官方 ModHelper 配置系统托管（ModConfigs/<modId>.json，模组菜单里有配置面板）。
    internal static class ModSettings
    {
        // 呼出「键位设置界面」的快捷键（固定，不对外配置）。
        internal const KeyCode SettingsKey = KeyCode.Home;

        private static ConfigEntry<KeyCode> _triggerKey;

        // 功能触发键（左键拖拽中按下它触发快捷应用）。默认右键。
        internal static KeyCode TriggerKey
        {
            get { return _triggerKey == null ? KeyCode.Mouse1 : _triggerKey.Value; }
            set { if (_triggerKey != null) _triggerKey.Set(value); }
        }

        internal static void Initialize(string modId)
        {
            ModConfig config = ModHelper.GetConfig(modId);
            _triggerKey = config.DefineEnum("trigger_key", KeyCode.Mouse1, "General",
                () => "触发键", tooltip: () => "右键快捷应用的触发键，默认 Mouse1（鼠标右键）。");
        }
    }
}
