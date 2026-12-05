using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using ProbablyMouseTweaks.Features;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    [HarmonyPatch(typeof(UIFamilyLayer), nameof(UIFamilyLayer.BringWindowsToFront))]
    internal static class DropWindowOrder
    {
        private static readonly HashSet<int> Siblings = new HashSet<int>();
        internal static bool DuringDropFocus;
        internal static bool StockAdopt;

        // Only the suffix after the longest already ordered prefix needs moving.
        // Foreign siblings must end up before even the first retained window.
        private static int FirstMove(List<PixelWindow> windows, PixelWindow focused, RectTransform root)
        {
            if (!DuringDropFocus || !StockAdopt || focused == null || !focused.canMove) return 0;
            if (focused.rectTransform == null || focused.rectTransform.parent != root)
            {
                DropPhases.Total.OtherRoot++;
                return 0;
            }

            Siblings.Clear();
            Siblings.Add(focused.rectTransform.GetSiblingIndex());
            int first = -1, previous = -1, move = windows.Count;
            for (int i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if (!window.canMove || window == focused) continue;
                var rect = window.rectTransform;
                if (rect == null || rect.parent != root)
                {
                    DropPhases.Total.OtherRoot++;
                    return 0;
                }
                int sibling = rect.GetSiblingIndex();
                if (!Siblings.Add(sibling)) return 0;
                if (first < 0) first = sibling;
                if (sibling < previous && move == windows.Count) move = i;
                previous = sibling;
            }
            int childCount = root.childCount;
            if (first >= 0 && childCount - first > Siblings.Count) return 0;
            for (int i = childCount - 1; i > first && first >= 0; i--)
                if (!Siblings.Contains(i)) return 0;
            return move;
        }

        private static List<PixelWindow>.Enumerator Remaining(List<PixelWindow> windows, PixelWindow focused, RectTransform root)
        {
            int skip = FirstMove(windows, focused, root);
            var enumerator = windows.GetEnumerator();
            for (int i = 0; i < skip; i++)
            {
                enumerator.MoveNext();
                if (enumerator.Current.canMove && enumerator.Current != focused) DropPhases.Total.SavedMoves++;
            }
            return enumerator;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var enumerate = AccessTools.DeclaredMethod(typeof(List<PixelWindow>), "GetEnumerator");
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(enumerate))
                {
                    yield return instruction;
                    continue;
                }
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                yield return CodeInstruction.LoadField(typeof(UIFamilyLayer), "floatingRoot");
                yield return CodeInstruction.Call(typeof(DropWindowOrder), nameof(Remaining));
            }
        }
    }
}
