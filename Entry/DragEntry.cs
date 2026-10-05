using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Machine;
using ProbablyMouseTweaks.Features;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Entry
{
    // 拖拽入口。
    //
    // 职责：**判断当前处于拖拽状态，并分发到对应路线** ——
    //   松手   → DropReversal（对比指纹，必要时反转）
    //   触发键 → TriggerKeyApply（拖拽中按键，立即完成交互）
    // 另在拖拽开始时清空「刚反应过」标记（标记只在同一次拖拽内有效）。
    internal static class DragEntry
    {
        public static void Reset()
        {
            TriggerKeyApply.Reset();
            DropReversal.Reset();
            ToolBrush.Reset();
        }
    }

    // 触发键钩子：把游戏原生「按键按下」事件接到触发键交互上。
    //
    // ⚠️ 这条路径只对**游戏自己监听的按键**有效：InputActionManager 只会为
    //    ItemMouseDragHandler.keyListeners 里列出的按键调用 OnEventPress。
    //    鼠标键在列表里（拖拽需要），任意键盘键不在 —— 因此键盘触发键走 Core.OnLateUpdate 的轮询。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventPress))]
    internal static class TriggerKeyPressHook
    {
        private static void Postfix() => TriggerKeyApply.Poll();
    }

    // 拖拽开始的钩子：清空「刚反应过」的标记。
    //
    // 标记只在**同一次拖拽内**有意义 —— 新拖拽开始时旧标记必须作废，
    // 否则会挡住本应发生的反转（例如上一轮右键过的对象，这一轮拖东西上去就该能反转）。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.StartDrag))]
    internal static class SingleDragStartHook
    {
        private static void Prefix() => ReactionTracker.Clear();
    }

    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.StartGroupDrag))]
    internal static class GroupDragStartHook
    {
        private static void Prefix() => ReactionTracker.Clear();
    }

    // 单个物品拖拽的「松手」钩子。EndDrag 是单个拖拽实际执行"放下"的地方。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.EndDrag))]
    internal static class SingleDragDropHook
    {
        // Prefix：游戏自身交互还没执行 → 捕获物品并记录状态指纹
        private static void Prefix() => DropReversal.CaptureSingleDrag();

        // Postfix：游戏自身交互已执行完 → 对比指纹决定是否反转
        private static void Postfix() => DropReversal.ReverseIfNothingHappened();
    }

    // 框选群组拖拽的「松手」钩子。EndGroupDrag 是群组拖拽实际执行"放下"的地方。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.EndGroupDrag))]
    internal static class GroupDragDropHook
    {
        private static void Prefix() => DropReversal.CaptureMultiSelect();

        private static void Postfix() => DropReversal.ReverseIfNothingHappened();
    }
}
