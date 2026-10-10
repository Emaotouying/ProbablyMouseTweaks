using HarmonyLib;
using Il2Cpp;

namespace ProbablyMouseTweaks.Entry
{
    // 触发键的三个挂载点。
    //
    //   · `OnEventPress`   —— **按下时**：在游戏做完翻转之后、同一调用链里立刻抵消
    //   · `OnEventUpdate`  —— **每帧**（只在拖拽期间）：按住期间的全部逻辑
    //   · `OnEventRelease` —— **松开时**：作为 reset 触发器
    internal static class TriggerKeyHooks
    {
        internal static void OnPress() => Features.TriggerKeyApply.OnPress();

        internal static void OnFrame()
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            Features.TriggerKeyApply.OnFrame();
        }

        internal static void OnRelease() => Features.TriggerKeyApply.Reset();
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventPress))]
    [HarmonyWrapSafe]
    internal static class TriggerKeyPressHook
    {
        private static void Postfix() => TriggerKeyHooks.OnPress();
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventUpdate))]
    [HarmonyWrapSafe]
    internal static class TriggerKeyFrameHook
    {
        private static void Postfix() => TriggerKeyHooks.OnFrame();
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventRelease))]
    [HarmonyWrapSafe]
    internal static class TriggerKeyReleaseHook
    {
        private static void Postfix() => TriggerKeyHooks.OnRelease();
    }
}
