using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    [HarmonyPatch(typeof(UIFamilyLayer), nameof(UIFamilyLayer.BringWindowsToFront))]
    internal static class DropWindowOrder
    {
        private static readonly List<PixelWindow> Empty = new List<PixelWindow>();
        internal static bool DuringDropFocus;
        internal static bool StockAdopt;

        // In the final order all other movable windows immediately precede the focused window.
        // Remove the focused sibling from the comparison: the game still moves it last itself.
        private static List<PixelWindow> WindowsToMove(List<PixelWindow> windows, PixelWindow focused, RectTransform root)
        {
            if (!DuringDropFocus || !StockAdopt || focused == null || !focused.canMove ||
                focused.rectTransform == null || focused.rectTransform.parent != root) return windows;

            int focusedIndex = focused.rectTransform.GetSiblingIndex();
            int expected = root.childCount - 1;
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                var window = windows[i];
                if (!window.canMove || window == focused) continue;
                var rect = window.rectTransform;
                if (expected == focusedIndex) expected--;
                if (rect == null || rect.parent != root || rect.GetSiblingIndex() != expected) return windows;
                expected--;
            }
            return Empty;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var visible = AccessTools.PropertyGetter(typeof(WindowsHandler), nameof(WindowsHandler.visibleWindows));
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (!instruction.Calls(visible)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return CodeInstruction.LoadField(typeof(UIFamilyLayer), "floatingRoot");
                yield return CodeInstruction.Call(typeof(DropWindowOrder), nameof(WindowsToMove));
            }
        }
    }
}
