using HarmonyLib;
using Il2Cpp;

namespace ProbablyMouseTweaks.Features
{
    // 装备工具路线的两个挂载点。
    //
    //   · `OnEventUpdate` —— **每帧**（装备期间）：按住左键时逐个施加交互
    //   · `OnEventPress`  —— **按下时**：拦截原生的"使用一次工具"（改由上面那条处理）
    internal static class EquipBrushHooks
    {
        internal static void OnFrame()
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            EquipBrush.OnFrame();
        }

        internal static bool OnPress() => EquipBrush.SuppressNativePress();
    }

    [HarmonyPatch(typeof(ItemSelectHandler), nameof(ItemSelectHandler.OnEventUpdate))]
    [HarmonyWrapSafe]
    internal static class EquipBrushFrameHook
    {
        private static void Postfix() => EquipBrushHooks.OnFrame();
    }

    [HarmonyPatch(typeof(ItemSelectHandler), nameof(ItemSelectHandler.OnEventPress))]
    [HarmonyWrapSafe]
    internal static class EquipBrushPressHook
    {
        private static bool Prefix() => EquipBrushHooks.OnPress();
    }
}
