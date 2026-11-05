using HarmonyLib;

namespace ProbablyMouseTweaks.Features
{
    // 装备工具路线的两个挂载点。
    //
    //   · `OnEventUpdate` —— **每帧**（装备期间）：按住左键时逐个施加交互
    //   · `OnEventPress`  —— **按下时**：拦截原生的"使用一次工具"（改由上面那条处理）
    internal static class EquipBrushHooks
    {
        internal static void OnFrame(ItemSelectHandler handler, GameItem lastItem)
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            EquipBrush.OnFrame(handler, lastItem);
        }

        internal static bool OnPress(ItemSelectHandler handler) => EquipBrush.SuppressNativePress(handler);
    }

    [HarmonyPatch(typeof(ItemSelectHandler), "OnEventUpdate")]
    internal static class EquipBrushFrameHook
    {
        private static void Postfix(ItemSelectHandler __instance, GameItem ___lastItem)
            => EquipBrushHooks.OnFrame(__instance, ___lastItem);
    }

    [HarmonyPatch(typeof(ItemSelectHandler), "OnEventPress")]
    internal static class EquipBrushPressHook
    {
        private static bool Prefix(ItemSelectHandler __instance)
            => EquipBrushHooks.OnPress(__instance);
    }
}
