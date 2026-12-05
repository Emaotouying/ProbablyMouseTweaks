using HarmonyLib;
using System.Diagnostics;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线的挂载点：圈定框选松手流程
    //（Prefix 记录 / Postfix 收尾判断，均不拦断）。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventRelease")]
    internal static class GroupDropHook
    {
        private struct Timing
        {
            internal DropPhases.Times Phases;
            internal int Count;
            internal long Start, Prepared;
        }

        private static void Prefix(
            bool __runOriginal,
            ItemMultiSelectHandler __instance,
            System.Collections.Generic.List<GameItemElement> ___selectedItems,
            GameItem ___hoverItem, out Timing __state)
        {
            __state = default;
            if (__instance.IsGroupDragging)
            {
                __state.Phases = DropPhases.Total;
                __state.Count = ___selectedItems.Count;
                __state.Start = Stopwatch.GetTimestamp();
            }
            GroupDrop.EnterDrop(__runOriginal, __instance.HasSelection, ___selectedItems, ___hoverItem);
            if (__state.Count > 0) __state.Prepared = Stopwatch.GetTimestamp();
        }

        private static void Postfix(bool __runOriginal, Timing __state)
        {
            long released = __state.Count > 0 ? Stopwatch.GetTimestamp() : 0;
            GroupDrop.ExitDrop(__runOriginal);
            if (__state.Count == 0) return;
            long end = Stopwatch.GetTimestamp();
            if (end - __state.Start < Stopwatch.Frequency / 20) return;
            double ms = 1000d / Stopwatch.Frequency;
            UnityEngine.Debug.Log($"[ProbablyMouseTweaks][SlowGroup] 数量={__state.Count} 准备={(__state.Prepared - __state.Start) * ms:F1}ms " +
                $"两次补丁之间={(released - __state.Prepared) * ms:F1}ms 批量交互收尾={(end - released) * ms:F1}ms " + DropPhases.Total.Since(__state.Phases, ms));
        }
    }
}
