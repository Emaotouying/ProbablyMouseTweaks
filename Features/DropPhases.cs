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
            internal long Placement, Transfer, FindWindows, Focus, Hover, Highlights, Ghosts, Selection;
            internal long Search, Expel, Accept, Weight, Validate, Stack, Layer;
            internal int Windows, SavedMoves, OtherRoot;
            private long Cleanup => Hover + Highlights + Ghosts + Selection;
            internal long Work => Search + Expel + Accept + Weight + Validate + Stack + Layer;
            internal string Since(Times start, double ms) =>
                $"落点检查={(Placement-start.Placement)*ms:F1}ms 转移={(Transfer-start.Transfer)*ms:F1}ms " +
                $"窗口查找={(FindWindows-start.FindWindows)*ms:F1}ms 置顶={(Focus-start.Focus)*ms:F1}ms 层级内部={(Layer-start.Layer)*ms:F1}ms 匹配窗口={Windows-start.Windows} 省略置顶={SavedMoves-start.SavedMoves} 跨层或无层级={OtherRoot-start.OtherRoot} 清理={(Cleanup-start.Cleanup)*ms:F1}ms " +
                $"悬停={(Hover-start.Hover)*ms:F1} 高亮={(Highlights-start.Highlights)*ms:F1} 拖影={(Ghosts-start.Ghosts)*ms:F1} 选择={(Selection-start.Selection)*ms:F1} " +
                $"子调用独占ms[寻位={(Search-start.Search)*ms:F1} 移出={(Expel-start.Expel)*ms:F1} 接收={(Accept-start.Accept)*ms:F1} " +
                $"重量={(Weight-start.Weight)*ms:F1} 刷新={(Validate-start.Validate)*ms:F1} 合堆={(Stack-start.Stack)*ms:F1}]";
        }
        [ThreadStatic] internal static Times Total;

        [ThreadStatic] internal static bool Active;
        private static void Prefix(out bool __state) { __state = Active; Active = true; }
        private static void Finalizer(bool __state)
        {
            Active = __state;
            if (!Active) GridParentLookup.EndDrop();
        }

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
            Total.Windows += windows.Count;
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
        private static void Hover(long start) => Total.Hover += Stopwatch.GetTimestamp() - start;
        private static void Highlights(long start) => Total.Highlights += Stopwatch.GetTimestamp() - start;
        private static void Ghosts(long start) => Total.Ghosts += Stopwatch.GetTimestamp() - start;
        private static void Selection(long start) => Total.Selection += Stopwatch.GetTimestamp() - start;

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
            if (type == typeof(MachineryTabs) && m.Name == "ClearDragHover") return nameof(Hover);
            if (type == typeof(HighlightManager) && m.Name == "Clear" ||
                type == typeof(ItemMouseDragHandler) && m.Name == "ClearMayHighlights") return nameof(Highlights);
            if (type == typeof(ItemMultiSelectHandler) && m.Name == "RestoreGhosts") return nameof(Ghosts);
            if (type == typeof(ItemMultiSelectHandler) && (m.Name == "ClearSelection" || m.Name == "ClearDropTarget"))
                return nameof(Selection);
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

    [HarmonyPatch]
    internal static class DropWork
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "TryFindOneValidInventorySlot", new[] { typeof(GameItem), typeof(bool) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "UncheckedAccept", new[] { typeof(GameItem) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "Expel", new[] { typeof(GameItem) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "Validate", Type.EmptyTypes);
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "TryFindOneValidInventorySlot", new[] { typeof(GameItem), typeof(bool) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "UncheckedAccept", new[] { typeof(GameItem) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "Expel", new[] { typeof(GameItem) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "Validate", Type.EmptyTypes);
            yield return AccessTools.DeclaredMethod(typeof(UIFamilyLayer), "BringWindowsToFront");
            yield return AccessTools.DeclaredMethod(typeof(PlayerStore), "OnWeightedAreaChanged", Type.EmptyTypes);
            yield return AccessTools.DeclaredMethod(typeof(SlotMarker), "StackItemUnchecked", new[] { typeof(GameItem), typeof(GameItem), typeof(int) });
        }

        private static long Start() => DropPhases.Active ? Stopwatch.GetTimestamp() - DropPhases.Total.Work : 0;

        // Each returning call claims only the time its nested calls have not claimed.
        private static long Elapsed(long start) => Stopwatch.GetTimestamp() - DropPhases.Total.Work - start;
        private static void TryFindOneValidInventorySlot(long start) { if (start != 0) DropPhases.Total.Search += Elapsed(start); }
        private static void Expel(long start) { if (start != 0) DropPhases.Total.Expel += Elapsed(start); }
        private static void UncheckedAccept(long start) { if (start != 0) DropPhases.Total.Accept += Elapsed(start); }
        private static void Validate(long start) { if (start != 0) DropPhases.Total.Validate += Elapsed(start); }
        private static void StackItemUnchecked(long start) { if (start != 0) DropPhases.Total.Stack += Elapsed(start); }
        private static void OnWeightedAreaChanged(long start) { if (start != 0) DropPhases.Total.Weight += Elapsed(start); }
        private static void BringWindowsToFront(long start) { if (start != 0) DropPhases.Total.Layer += Elapsed(start); }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase __originalMethod)
        {
            int timer = generator.DeclareLocal(typeof(long)).LocalIndex;
            yield return CodeInstruction.Call(typeof(DropWork), nameof(Start));
            yield return CodeInstruction.StoreLocal(timer);
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ret)
                {
                    yield return CodeInstruction.LoadLocal(timer).MoveLabelsFrom(instruction);
                    yield return CodeInstruction.Call(typeof(DropWork), __originalMethod.Name);
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(MachineryTabs), "RefreshTabs")]
    internal static class DropTabPages
    {
        private static void SetPageActive(UnityEngine.GameObject page, bool selected)
        {
            if (!DropPhases.Active || page.activeSelf != selected) page.SetActive(selected);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.Method(typeof(UnityEngine.GameObject), "SetActive"),
                AccessTools.Method(typeof(DropTabPages), nameof(SetPageActive)));
    }
}
