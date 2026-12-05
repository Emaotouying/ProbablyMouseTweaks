using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ProbablyMouseTweaks.Targeting;

namespace ProbablyMouseTweaks.Features
{
    [HarmonyPatch]
    internal static class DropPhases
    {
        internal struct Times
        {
            internal long Placement, Transfer, FindWindows, Focus, Cleanup;
            internal string Since(Times start, double ms) =>
                $"落点检查={(Placement-start.Placement)*ms:F1}ms 转移={(Transfer-start.Transfer)*ms:F1}ms " +
                $"窗口查找={(FindWindows-start.FindWindows)*ms:F1}ms 置顶={(Focus-start.Focus)*ms:F1}ms 清理={(Cleanup-start.Cleanup)*ms:F1}ms";
        }
        internal static Times Total;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(ItemMouseDragHandler), "EndDrag");
            yield return AccessTools.DeclaredMethod(typeof(ItemMultiSelectHandler), "EndGroupDrag");
        }

        private static void FocusWindows(List<PixelWindow> windows, Action<PixelWindow> action)
        {
            bool previous = DropWindowOrder.DuringDropFocus;
            DropWindowOrder.DuringDropFocus = true;
            long start = Stopwatch.GetTimestamp();
            try { windows.ForEach(action); }
            finally
            {
                Total.Focus += Stopwatch.GetTimestamp() - start;
                DropWindowOrder.DuringDropFocus = previous;
            }
        }

        private static void Placement(long start) => Total.Placement += Stopwatch.GetTimestamp() - start;
        private static void Transfer(long start) => Total.Transfer += Stopwatch.GetTimestamp() - start;
        private static void FindWindows(long start) => Total.FindWindows += Stopwatch.GetTimestamp() - start;
        private static void Cleanup(long start) => Total.Cleanup += Stopwatch.GetTimestamp() - start;

        private static string Phase(MethodInfo m)
        {
            var type = m.DeclaringType;
            if (type == typeof(List<PixelWindow>) && m.Name == "FindAll") return nameof(Times.FindWindows);
            if (type == typeof(GameInventory) && m.Name == "TryInventorySlot" ||
                type == typeof(ItemMultiSelectHandler) && (m.Name == "IsFormationValid" || m.Name == "TryGetPreciseDelta"))
                return nameof(Times.Placement);
            if (type == typeof(GraphUtils) && m.Name == "TryAcceptAll" ||
                type == typeof(SlotMarker) && (m.Name == "TryAcceptOnce" || m.Name == "AcceptUnchecked") ||
                type == typeof(ItemMultiSelectHandler) && m.Name == "CommitPrecisePlacement") return nameof(Times.Transfer);
            if (type == typeof(HighlightManager) && m.Name == "Clear" || type == typeof(MachineryTabs) && m.Name == "ClearDragHover" || type == typeof(ItemMouseDragHandler) && m.Name == "ClearMayHighlights" ||
                type == typeof(ItemMultiSelectHandler) && (m.Name == "RestoreGhosts" || m.Name == "ClearDropTarget" || m.Name == "ClearSelection"))
                return nameof(Times.Cleanup);
            return null;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            int timer = generator.DeclareLocal(typeof(long)).LocalIndex;
            foreach (var instruction in instructions)
            {
                if (!(instruction.operand is MethodInfo m) || !instruction.Calls(m)) { yield return instruction; continue; }
                if (m.DeclaringType == typeof(List<PixelWindow>) && m.Name == "ForEach")
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(DropPhases), nameof(FocusWindows));
                }
                string phase = Phase(m);
                if (phase != null)
                {
                    yield return CodeInstruction.Call(typeof(Stopwatch), nameof(Stopwatch.GetTimestamp)).MoveLabelsFrom(instruction);
                    yield return CodeInstruction.StoreLocal(timer);
                }
                yield return instruction;
                if (phase == null) continue;
                yield return CodeInstruction.LoadLocal(timer);
                yield return CodeInstruction.Call(typeof(DropPhases), phase);
            }
        }
    }
}
