using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    [HarmonyPatch]
    internal static class DropWindowLookup
    {
        internal static bool StockLookup;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            // The three FindAll predicates in the supported game assembly (0.46D).
            yield return AccessTools.DeclaredMethod(typeof(ItemMouseDragHandler), "<EndDrag>b__54_2");
            yield return AccessTools.Method("ItemMouseDragHandler+<>c__DisplayClass54_0:<EndDrag>b__0");
            yield return AccessTools.Method("ItemMultiSelectHandler+<>c__DisplayClass63_0:<EndGroupDrag>b__0");
        }

        private static bool ContainsInventory(GraphNodeStorage window, GraphNodeStorage target)
        {
            if (!StockLookup) return GraphUtils.FindChildEqualsIgnoreType<GameItem>(window, target);
            if (window == null || target == null) return false;
            // Preserve breadth-first order, including getters on custom container nodes.
            // Standard grids expose only GameItems, which this window search ignores.
            var roots = window.children;
            if (roots.Count == 0) return false;
            if (roots.Count == 1 && roots[0] != window && GridInventoryIndex.IsStandardGrid(roots[0]?.GetType()))
                return roots[0] == target;
            var pending = new Queue<GraphNodeStorage>(roots);
            while (pending.Count != 0)
            {
                var node = pending.Dequeue();
                if (node != window)
                {
                    if (node is GameItem) continue;
                    if (node == target) return true;
                    if (GridInventoryIndex.IsStandardGrid(node.GetType())) continue;
                }
                foreach (var child in node.children) pending.Enqueue(child);
            }
            return false;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GraphUtils), "FindChildEqualsIgnoreType")
                .MakeGenericMethod(typeof(GameItem)), AccessTools.DeclaredMethod(typeof(DropWindowLookup), nameof(ContainsInventory)));
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.ComputeModifiedShapeState))]
    internal static class ContainerModifiers
    {
        internal static bool StockModifiers;
        private static readonly List<GameItem> Empty = new List<GameItem>();

        // 标准网格返回独立副本。第一个回调可能改变后续物品，只省略它之前的无效果条目。
        private static List<GameItem> ChildrenWithPossibleModifiers(GameInventory inventory)
        {
            var children = inventory.childItems;
            if (!StockModifiers || !GridInventoryIndex.IsStandardGrid(inventory.GetType()) ||
                inventory.parentItemShapeModifierForItemFunc != null || inventory.parentItemStateModifierForItemFunc != null)
                return children;

            for (int i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (child?.GetType() != typeof(GameItemElement) || child.parentItemShapeModifierForItemFunc != null ||
                    child.parentItemStateModifierForItemFunc != null)
                {
                    if (i > 0) children.RemoveRange(0, i);
                    return children;
                }
            }

            return Empty;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.PropertyGetter(typeof(GameInventory), nameof(GameInventory.childItems)),
                AccessTools.DeclaredMethod(typeof(ContainerModifiers), nameof(ChildrenWithPossibleModifiers)));
    }

    [HarmonyPatch(typeof(GameItemElement), "ValidateSelectLocked")]
    internal static class ContainerSprites
    {
        internal static bool Stock;
        private static readonly List<ItemSpriteModifier> NoModifiers = (List<ItemSpriteModifier>)
            AccessTools.Field(typeof(GameItemElement), "noSpriteModifiers").GetValue(null);

        private static List<GameItem> SpriteChildren(GameInventory inventory)
        {
            var children = inventory.childItems;
            if (!Stock || !GridInventoryIndex.IsStandardGrid(inventory.GetType()) ||
                inventory.parentItemSpriteModifierForItemFunc != null || NoModifiers.Count != 0) return children;

            int skip = 0;
            while (skip < children.Count && children[skip]?.GetType() == typeof(GameItemElement) &&
                children[skip].parentItemSpriteModifierForItemFunc == null) skip++;
            // A callback can install another modifier on any later child.
            if (skip > 0) children.RemoveRange(0, skip);
            return children;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.PropertyGetter(typeof(GameInventory), nameof(GameInventory.childItems)),
                AccessTools.DeclaredMethod(typeof(ContainerSprites), nameof(SpriteChildren)));
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetParentWithIdentifier))]
    internal static class TransferParents
    {
        internal static bool Stock;

        private static GameInventory Find(GraphNodeStorage node, string identifier)
        {
            while (Stock && node != null)
            {
                GraphNodeStorage parent;
                if (GridInventoryIndex.IsStandardGrid(node.GetType()))
                    parent = ((GameInventory)node).parent;
                else if (node.GetType() == typeof(GameItemElement))
                    parent = ((GameItem)node).parentInventory;
                else break;
                if (parent == null) return null;
                if (node is GameInventory here && here.identifier == identifier) return here;
                if (parent is GameInventory next && next.identifier == identifier) return next;
                node = parent;
            }
            return GameItem.FindParentWithIdentifier(node, identifier);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GameItem), nameof(GameItem.FindParentWithIdentifier)),
                AccessTools.DeclaredMethod(typeof(TransferParents), nameof(Find)));
    }
}
