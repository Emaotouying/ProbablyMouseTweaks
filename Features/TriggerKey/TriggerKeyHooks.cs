using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 触发键的三个挂载点（同时承载"左键拖拽会话"的监控）。
    //
    //   · `OnEventPress`   —— **按下时**：左键按下 = 新拖拽开始（清上轮记录）；右键 = 抵消原版翻转
    //   · `OnEventUpdate`  —— **每帧**（只在拖拽期间）：按住期间的全部逻辑
    //   · `OnEventRelease` —— **松开时**：左键松开 = 拖拽会话结束（清拖拽级记录）；并作为 reset 触发器
    internal static class TriggerKeyHooks
    {
        // 本轮拖拽中有效交互过（拖拽级：松手拦截用，跨多次按住累计）。
        private static bool _dragChanged;

        // 供松手路线读取。
        internal static bool DragChanged => _dragChanged;

        // 标记：本轮拖拽中有效交互过（由 TriggerKeyApply 在产生变化时调用）。
        internal static void MarkDragChanged() => _dragChanged = true;

        // 清掉拖拽级交互记录。
        internal static void ClearDragChanged() => _dragChanged = false;

        internal static void OnPress()
        {
            // 左键按下 = 新一轮拖拽开始 → 清掉上一轮可能残留的记录。
            if (Input.GetMouseButtonDown(0))
                ClearDragChanged();

            TriggerKeyApply.OnPress();
        }

        internal static void OnFrame()
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            TriggerKeyApply.OnFrame();
        }

        internal static void OnRelease()
        {
            // 左键松开 = 拖拽会话结束 → 清掉拖拽级记录
            //（读取（拦截判断 / 不补判断）都发生在 EndDrag 里，早于这里的 Postfix）。
            if (Input.GetMouseButtonUp(0))
                ClearDragChanged();

            TriggerKeyApply.Reset();
        }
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
