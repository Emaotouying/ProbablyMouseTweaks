using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    // 自动合堆和容器穿透已执行。每个朝向只跳过当场能证明必然相撞的连续单格。
    [HarmonyPatch]
    internal static class BatchGridSearch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "TryFindOneValidInventorySlot",
                new[] { typeof(GameItem), typeof(bool) });
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "TryFindOneValidInventorySlot",
                new[] { typeof(GameItem), typeof(bool) });
        }

        internal static bool StockSearch;
        internal static bool StockChildren;

        internal static void CheckCompatibility()
        {
            GridParentLookup.StockCallbacks = ContainerSprites.Stock = TransferParents.Stock = true;
            StockSearch = StockChildren = DropWindowOrder.StockAdopt = true;
            DropWindowLookup.StockLookup = ContainerModifiers.StockModifiers = true;
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var type = method.DeclaringType;
                var patches = Harmony.GetPatchInfo(method);
                if (!patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers)
                    .Any(p => p.PatchMethod.Module.Assembly != typeof(BatchGridSearch).Assembly)) continue;
                string name = method.Name;
                if (GridInventoryIndex.IsStandardGrid(type) && name == "get_children" ||
                    type == typeof(GraphUtils) && name == "FindChildEqualsIgnoreType")
                    DropWindowLookup.StockLookup = false;
                if (GridInventoryIndex.IsStandardGrid(type) && (name == "GetIncompleteItemInventorySlot" || name == "get_childItems") ||
                    type == typeof(GameItem) && (name == "GetParentShapeModifier" || name == "GetParentStateModifier" ||
                        name == "get_modifiedShape" || name == "get_state") ||
                    (type == typeof(GameItemFunc) || type == typeof(GameInventoryFunc)) && name.StartsWith("get_parentItem") ||
                    type == typeof(SlotMarker) && name == ".ctor" ||
                    type == typeof(GameItem) && name == "ComputeModifiedShapeState" &&
                        patches.Transpilers.Any(p => p.PatchMethod.Module.Assembly != typeof(BatchGridSearch).Assembly))
                    ContainerModifiers.StockModifiers = false;
                if ((type == typeof(GameItemFunc) || type == typeof(GameInventoryFunc)) && name == "get_parentItemSpriteModifierForItemFunc" ||
                    GridInventoryIndex.IsStandardGrid(type) && name == "get_childItems" ||
                    type == typeof(GameItemElement) && (name == "SortedByPriority" || name == "ValidateSelectLocked"))
                    ContainerSprites.Stock = false;
                if (type == typeof(GameInventory) && (name == "get_parents" || name == "get_parent") ||
                    type == typeof(GameItem) && (name == "get_parents" || name == "get_parentInventory" ||
                        name == "FindParentWithIdentifier" || name == "GetParentWithIdentifier"))
                    TransferParents.Stock = false;
                if (type == typeof(InvokeFuncExtensions) && name == "InvokeAllReduce") GridParentLookup.StockCallbacks = false;
                if (type == typeof(UIFamilyLayer) && (name == "Adopt" || name == "BringWindowsToFront"))
                    DropWindowOrder.StockAdopt = false;
                if (type == typeof(GraphUtils) && name == "FindChildrenType" ||
                    patches.Transpilers.Any(p => p.PatchMethod.Module.Assembly != typeof(BatchGridSearch).Assembly) &&
                        (type == typeof(GameItemElement) && name == "ValidateSelectLocked" ||
                         type == typeof(GameItem) && name == "ComputeModifiedShapeState") ||
                    type == typeof(GameItem) && (name == "get_children" || name == "get_child" ||
                        name == "get_contentWindow" || name == "get_examineWindow"))
                    StockChildren = false;
                if (GridInventoryIndex.IsStandardGrid(type) && (name == "TryInventorySlot" || name == "MayHaveValidInventorySlot" || name.StartsWith("get_")) ||
                    GridInventoryIndex.IsStandardGrid(type?.DeclaringType) && (name.Contains("TryInventorySlot") || name.Contains("TryFindOneValidInventorySlot")) ||
                    GridInventoryIndex.IsStandardGrid(type) && name == "TryFindOneValidInventorySlot" &&
                    patches.Transpilers.Any(p => p.PatchMethod.Module.Assembly != typeof(BatchGridSearch).Assembly) ||
                    type == typeof(GameInventory) && (name == "TryInventorySlot" || name == "IsInsertLocked" || name.StartsWith("get_")) ||
                    type == typeof(GameInventoryFunc) && name.StartsWith("get_") || type == typeof(GameItemFunc) && name.StartsWith("get_") ||
                    type == typeof(GraphUtils) && (name == "FindParentEquals" || name == "FindParentType") ||
                    type == typeof(GeneralHelper) && (name == "MayOwnershipAcceptItem" || name == "IsItemOwned") ||
                    type == typeof(HopperHelper) || type == typeof(GunHelper) && name == "IsServiceGun" ||
                    type == typeof(SlotMarker) && name == ".ctor" ||
                    type == typeof(TagSystem) || type == typeof(TagState) || type == typeof(GridShape) ||
                    type == typeof(GridShapeBuilder) || type == typeof(PixelWindow) && method.Name.StartsWith("get_") ||
                    type == typeof(GameItem) && (method.Name.StartsWith("get_") || method.Name == "IsTag"))
                    StockSearch = false;
            }
        }

        private static void SortForSearch(List<GameItem> items, Comparison<GameItem> comparison)
        {
            if (StockSearch && items.Count >= 16)
            {
                int prevX = 0, prevY = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var shape = items[i]?.modifiedShape;
                    if (shape?.GetType() != typeof(GridShapeBuilder)) break;
                    int y = shape.minY, x = shape.minX;
                    // Equal keys may be reordered by the stock unstable sort.
                    if (i > 0 && (y < prevY || y == prevY && x <= prevX)) break;
                    if (i == items.Count - 1)
                    {
                        // List.Sort invalidates existing enumerators even if order is unchanged.
                        items.Sort(0, 0, null);
                        return;
                    }
                    prevX = x;
                    prevY = y;
                }
            }
            items.Sort(comparison);
        }

        private static bool HasStandardParents(GraphNodeStorage node)
        {
            while (node != null)
            {
                var type = node.GetType();
                if (type == typeof(PixelWindow))
                {
                    var parents = ((PixelWindow)node).parentItems;
                    if (parents.Count == 0) return true;
                    if (parents.Count != 1) return false;
                    node = parents[0];
                }
                else if (type == typeof(GameItemElement)) node = ((GameItem)node).parentInventory;
                else if (GridInventoryIndex.IsStandardGrid(type)) node = ((GameInventory)node).parent;
                else return false;
            }
            return true;
        }

        private static void Advance(GameInventory grid, GameItem incoming, List<GameItem> items,
            GridShapeBuilder query, ref int x, ref int y)
        {
            if (y != 0 || !StockSearch || GridInventoryIndex.Loading || items.Count < 16 ||
                query.width != 1 || query.height != 1 || query.outside != 0 ||
                incoming.GetType() != typeof(GameItemElement) || incoming.modifiedShape.GetType() != typeof(GridShapeBuilder) ||
                incoming.mayInventoryAddItemFunc != null || grid.mayInventoryAddItemFunc != null ||
                !HasStandardParents(grid)) return;

            int width, height;
            if (grid is GameGridInventory fixedGrid)
            {
                if (fixedGrid.inventoryShape.GetType() != typeof(GridShapeBuilder)) return;
                width = fixedGrid.inventoryShape.width;
                height = fixedGrid.inventoryShape.height;
            }
            else
            {
                var scroll = (GameGridScrollableInventory)grid;
                width = scroll.width;
                height = scroll.height;
            }
            byte value = query.GetLocal(0, 0);
            if (value == 0) return;
            // 原方法按行排序。空洞、乱序或非标准格子只会缩短可证明的前缀。
            foreach (var resident in items)
            {
                if (resident == null || resident.modifiedShape?.GetType() != typeof(GridShapeBuilder)) break;
                var shape = (GridShapeBuilder)resident.modifiedShape;
                if (resident == incoming || shape.width != 1 || shape.height != 1 ||
                    shape.minX != x || shape.minY != y || shape.GetLocal(0, 0) != value) break;
                if (x == width - 1 && y == height - 1) break;
                if (++x == width) { x = 0; y++; }
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.MethodReplacer(
                AccessTools.DeclaredMethod(typeof(List<GameItem>), "Sort", new[] { typeof(Comparison<GameItem>) }),
                AccessTools.DeclaredMethod(typeof(BatchGridSearch), nameof(SortForSearch))).ToList();
            var set = AccessTools.DeclaredMethod(typeof(GridShapeBuilder), "SetTransform",
                new[] { typeof(int), typeof(int), typeof(bool), typeof(int) });
            int start = code.FindIndex(i => i.Calls(set)) - 5;
            if (start < 0 || !code.Skip(start).Take(5).All(i => i.opcode.Name.StartsWith("ldloc", StringComparison.Ordinal))) return code;
            int x = code[start + 1].LocalIndex(), y = code[start + 2].LocalIndex();
            int initX = code.FindLastIndex(start, i => i.opcode.Name.StartsWith("stloc", StringComparison.Ordinal) && i.LocalIndex() == x);
            if (initX < 1 || code[initX - 1].opcode != OpCodes.Ldc_I4_0) return code;
            var check = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_0),
                __originalMethod.DeclaringType == typeof(GameGridInventory)
                    ? CodeInstruction.LoadField(typeof(GameGridInventory), "items")
                    : CodeInstruction.LoadField(typeof(GameGridScrollableInventory), "items"),
                code[start].Clone(), CodeInstruction.LoadLocal(x, true), CodeInstruction.LoadLocal(y, true),
                CodeInstruction.Call(typeof(BatchGridSearch), nameof(Advance))
            };
            code.InsertRange(initX + 1, check);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class GridParentLookup
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), "MayHaveValidInventorySlot");
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), "MayHaveValidInventorySlot");
        }

        private static bool ContainsParent(GraphNodeStorage grid, GraphNodeStorage target)
        {
            if (BatchGridSearch.StockSearch && GridInventoryIndex.IsStandardGrid(grid.GetType()))
            {
                var parent = ((GameInventory)grid).parent;
                if (parent == null) return false;
                if (parent == target && parent != grid) return true;
                if (parent.GetType() == typeof(PixelWindow) && ((PixelWindow)parent).parentItems?.Count == 0) return false;
            }
            return GraphUtils.FindParentEquals(grid, target);
        }

        internal static bool StockCallbacks;

        private struct Callbacks
        {
            internal Func<GameItem, GameInventory, bool> Source;
            internal Delegate[] List;
        }

        [ThreadStatic] private static Callbacks itemCallbacks;
        [ThreadStatic] private static Callbacks gridCallbacks;

        internal static void EndDrop() { itemCallbacks = default; gridCallbacks = default; }

        private static bool InvokeCallbacks(Func<GameItem, GameInventory, bool> source, GameItem item,
            GameInventory inventory, Func<bool, bool, bool> reduce, ref Callbacks cache)
        {
            if (!Features.DropPhases.Active || !StockCallbacks)
                return source.InvokeAllReduce(item, inventory, reduce);
            if (!ReferenceEquals(cache.Source, source))
            {
                cache.List = source.GetInvocationList();
                cache.Source = source;
            }
            // A callback may re-enter this method with another delegate.
            var list = cache.List;
            bool result = ((Func<GameItem, GameInventory, bool>)list[0])(item, inventory);
            for (int i = 1; i < list.Length; i++)
                result = reduce(result, ((Func<GameItem, GameInventory, bool>)list[i])(item, inventory));
            return result;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var parent = AccessTools.DeclaredMethod(typeof(GraphUtils), nameof(GraphUtils.FindParentEquals));
            var getter = AccessTools.PropertyGetter(typeof(GameInventoryFunc), "mayInventoryAddItemFunc");
            string cache = nameof(itemCallbacks);
            foreach (var instruction in instructions.MethodReplacer(parent, AccessTools.DeclaredMethod(typeof(GridParentLookup), nameof(ContainsParent))))
            {
                if (instruction.Calls(getter)) cache = nameof(gridCallbacks);
                if (instruction.operand is MethodInfo m && m.DeclaringType == typeof(InvokeFuncExtensions) &&
                    m.Name == "InvokeAllReduce" && m.GetParameters()[0].ParameterType == typeof(Func<GameItem, GameInventory, bool>))
                {
                    yield return CodeInstruction.LoadField(typeof(GridParentLookup), cache, true).MoveLabelsFrom(instruction);
                    instruction.operand = AccessTools.DeclaredMethod(typeof(GridParentLookup), nameof(InvokeCallbacks));
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch]
    internal static class ItemInventoryWalk
    {
        private static readonly List<GameInventory> Empty = new List<GameInventory>();
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameItemElement), "ValidateSelectLocked");
            yield return AccessTools.DeclaredMethod(typeof(GameItem), "ComputeModifiedShapeState");
        }

        // 两个调用方只枚举返回值。没有窗口的原版物品在图中没有子节点。
        private static List<GameInventory> Inventories(GraphNodeStorage node,
            Func<GameInventory, bool> filter, Func<GameInventory, bool> passthrough)
        {
            if (BatchGridSearch.StockChildren && node?.GetType() == typeof(GameItemElement) &&
                node is GameItem item && item.contentWindow == null && item.examineWindow == null)
                return Empty;
            return GraphUtils.FindChildrenType(node, filter, passthrough);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GraphUtils), "FindChildrenType")
                .MakeGenericMethod(typeof(GameInventory)), AccessTools.DeclaredMethod(typeof(ItemInventoryWalk), nameof(Inventories)));
    }
}
