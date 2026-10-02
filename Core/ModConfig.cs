using MelonLoader;
using UnityEngine;

namespace ProbablyMouseTweaks.Core
{
    // Mod 配置：由 MelonLoader 偏好系统托管，写入 UserData/MelonPreferences.cfg。
    // 游戏内按 ModConfig.SettingsKey 可打开设置界面直接改键（见 UI/KeyBindPanel）。
    internal static class ModConfig
    {
        private const string CategoryIdentifier = "ProbablyMouseTweaks";
        private const string CategoryDisplayName = "ProbablyMouseTweaks 设置";
        private const string TriggerKeyIdentifier = "TriggerKey";

        // 呼出「键位设置界面」的快捷键（固定，不对外配置）。
        internal const KeyCode SettingsKey = KeyCode.Home;

        private static MelonPreferences_Entry<KeyCode> _triggerKeyEntry;

        // 功能触发键（左键拖拽中按下它触发快捷应用）。默认右键。
        //
        // 惰性读取：每次使用现取，配置改动无需重启即可生效。
        // 用 KeyCode 而非 string 类型 —— MelonLoader 会按枚举名写入 cfg（如 Mouse1），
        // 且支持 MelonPreferences 的 Mod 管理器能识别该类型并提供"按键绑定"。
        internal static KeyCode TriggerKey
        {
            get { return _triggerKeyEntry == null ? KeyCode.Mouse1 : _triggerKeyEntry.Value; }
            set { if (_triggerKeyEntry != null) _triggerKeyEntry.Value = value; }
        }

        internal static void Initialize()
        {
            MelonPreferences_Category category =
                MelonPreferences.CreateCategory(CategoryIdentifier, CategoryDisplayName);

            _triggerKeyEntry = category.CreateEntry(
                TriggerKeyIdentifier,
                KeyCode.Mouse1,
                display_name: "触发键",
                description: "右键快捷应用的触发键，默认 Mouse1（鼠标右键）。"
                    + "游戏内按 " + SettingsKey + " 打开设置界面可直接改键。");
        }
    }
}
