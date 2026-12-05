using System.Diagnostics;
using HarmonyLib;
using ProbablyMouseTweaks.Targeting;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Features
{
    // 松手路线的挂载点：
    //   · `EndDrag`         —— 圈定松手流程（Prefix 记录 / Postfix 判断，不拦断）
    //   · `GameItem.Target` —— 观测原版有没有执行有效 target；触发键已交互过的松手则拦截（防重复）
    internal static class DropApplyHooks
    {
        internal static void Enter(bool runOriginal, GameItemElement current, GameItem last)
        {
            SkipDraggedValidateHook.InEndDrag = true;
            DropApply.EnterDrop(runOriginal, current, last);
        }

        internal static void Exit(bool runOriginal)
        {
            SkipDraggedValidateHook.InEndDrag = false;
            DropApply.ExitDrop(runOriginal);
            TriggerKeyHooks.ClearDragTargets();
        }

    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    internal static class EndDragHook
    {
        private struct Timing
        {
            internal DropPhases.Times Phases;
            internal long Start;
            internal long AfterEnter;
            internal long CollectionTicks;
            internal long Collections;
            internal long SlotChecks;
            internal GameItemElement PreviousTimedItem;
            internal long PreviousValidateStart;
            internal string SourceId;
            internal string TargetId;
            internal bool OverInventory;
        }

        private static void Prefix(bool __runOriginal, GameItemElement ___currentItem, GameItem ___lastItem,
            GameInventory ___lastInventory, out Timing __state)
        {
            __state.PreviousTimedItem = SkipDraggedValidateHook.TimedItem;
            __state.PreviousValidateStart = SkipDraggedValidateHook.LastValidateStart;
            __state.SourceId = ___currentItem?.identifier;
            __state.TargetId = ___lastItem?.identifier;
            __state.OverInventory = ___lastInventory != null;
            __state.CollectionTicks = MachineItemProvider.CollectionTicks;
            __state.Collections = MachineItemProvider.Collections;
            __state.SlotChecks = MachineItemProvider.SlotChecks;
            __state.Phases = DropPhases.Total;
            __state.Start = Stopwatch.GetTimestamp();
            DropApplyHooks.Enter(__runOriginal, ___currentItem, ___lastItem);
            __state.AfterEnter = Stopwatch.GetTimestamp();
            SkipDraggedValidateHook.TimedItem = ___currentItem;
            SkipDraggedValidateHook.LastValidateStart = 0;
        }

        private static void Postfix(bool __runOriginal, Timing __state)
        {
            long beforeExit = Stopwatch.GetTimestamp();
            long validate = SkipDraggedValidateHook.LastValidateStart;
            SkipDraggedValidateHook.TimedItem = __state.PreviousTimedItem;
            SkipDraggedValidateHook.LastValidateStart = __state.PreviousValidateStart;
            DropApplyHooks.Exit(__runOriginal);
            long end = Stopwatch.GetTimestamp();
            if (__state.Start == 0 || end - __state.Start < Stopwatch.Frequency / 20)
                return;

            double ms = 1000d / Stopwatch.Frequency;
            string phase = validate >= __state.AfterEnter && validate <= beforeExit
                ? $"末次拖拽物Validate入口前={(validate - __state.AfterEnter) * ms:F1}ms 入口后={(beforeExit - validate) * ms:F1}ms"
                : "未观察到拖拽物Validate入口";
            UnityEngine.Debug.Log($"[ProbablyMouseTweaks][SlowDrop] {__state.SourceId} -> {__state.TargetId} 库存落点={__state.OverInventory} " +
                $"准备={(__state.AfterEnter - __state.Start) * ms:F1}ms " +
                $"两次补丁之间={(beforeExit - __state.AfterEnter) * ms:F1}ms " +
                $"{phase} " +
                $"松手收尾={(end - beforeExit) * ms:F1}ms " +
                $"其中机器收集={(MachineItemProvider.CollectionTicks - __state.CollectionTicks) * ms:F1}ms " +
                $"收集次数={MachineItemProvider.Collections - __state.Collections} 槽位校验={MachineItemProvider.SlotChecks - __state.SlotChecks} " + DropPhases.Total.Since(__state.Phases, ms));
        }
    }

    [HarmonyPatch(typeof(ItemBehaviourManager), "Target")]
    internal static class RegisteredTargetHook
    {
        private static bool Prefix(GameItem source, GameItem target)
            => !DropApply.SuppressTarget(source, target);
    }

    // 观测原版对 (source, target) 的调用；触发键已交互过的松手则拦截（防重复）。
    // 设最后执行 —— 若有其他 mod 也补丁此函数，让他们先跑，把拦截的影响面压到最小。
    [HarmonyPatch(typeof(GameItem), "Target")]
    [HarmonyPriority(Priority.Last)]
    internal static class GameItemTargetHook
    {
        private static bool Prefix(GameItem __instance, GameItem targetItem)
        {
            if (DropApply.SuppressTarget(__instance, targetItem))
                return false;

            DropApply.ObserveNativeTarget(__instance, targetItem);
            GroupDrop.ObserveNativeTarget(__instance, targetItem);
            return true;
        }
    }
}
