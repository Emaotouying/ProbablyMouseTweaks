using HarmonyLib;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 触发键的三个挂载点（同时承载"左键拖拽会话"的监控）。
    //
    //   · `OnEventPress`   —— **按下时**：左键按下 = 新拖拽开始（清上轮记录）；右键 = 抵消原版翻转
    //   · `OnEventUpdate`  —— **每帧**：按住期间的全部逻辑，以及触发键松开后的收尾
    //   · `OnEventRelease` —— **松开时**：结束本轮触发键手势
    internal static class TriggerKeyHooks
    {
        // 跨多次触发键按住累计，到整次拖拽结束才清空。
        private static readonly System.Collections.Generic.HashSet<GameItem> _dragTargets =
            new System.Collections.Generic.HashSet<GameItem>();

        internal static bool WasDragTarget(GameItem target) => _dragTargets.Contains(target);
        internal static void RecordDragTarget(GameItem target) => _dragTargets.Add(target);
        internal static void ClearDragTargets() => _dragTargets.Clear();

        internal static void OnPress(GameItemElement currentItem)
        {
            // 左键按下 = 新一轮拖拽开始 → 清掉上一轮可能残留的记录。
            if (Input.GetMouseButtonDown(0))
                ClearDragTargets();

            TriggerKeyApply.OnPress(currentItem);
        }

        internal static void OnFrame(GameItemElement currentItem, GameItem lastItem, int currentRemove)
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            TriggerKeyApply.OnFrame(currentItem, lastItem, currentRemove);
        }

        internal static void OnRelease(ItemMouseDragHandler drag)
        {
            TriggerKeyApply.Reset(drag);
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventPress")]
    internal static class TriggerKeyPressHook
    {
        private static void Postfix(GameItemElement ___currentItem)
            => TriggerKeyHooks.OnPress(___currentItem);
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventUpdate")]
    internal static class TriggerKeyFrameHook
    {
        private static void Postfix(GameItemElement ___currentItem, GameItem ___lastItem, int ___currentRemove)
            => TriggerKeyHooks.OnFrame(___currentItem, ___lastItem, ___currentRemove);
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventRelease")]
    internal static class TriggerKeyReleaseHook
    {
        private static void Postfix(ItemMouseDragHandler __instance)
            => TriggerKeyHooks.OnRelease(__instance);
    }
}
