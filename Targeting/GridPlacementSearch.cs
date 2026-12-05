using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    [HarmonyPatch]
    internal static class GridPlacementSearch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var args = new[] { typeof(GameItem), typeof(int), typeof(UnityEngine.Vector2), typeof(GridShape), typeof(TagSystem) };
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.TryInventorySlot), args);
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.CheckInventorySlotStillValid));
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.CheckShapePlacement));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.TryInventorySlot), args);
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.CheckInventorySlotStillValid));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.CheckShapePlacement));
        }
        // 每个库存独立记录阻挡物的列表下标，不同位置或朝向可以共用同一格提示。
        // 下标只用于寻找候选，命中仍需用当次原版谓词确认。
        private static bool? _stockGeometry;

        internal static void ResetCompatibility()
        {
            _stockGeometry = null;
            GridParentLookup.StockCallbacks = ContainerSprites.Stock = TransferParents.Stock = false;
            DropWindowLookup.StockLookup = ContainerModifiers.StockModifiers = false;
            BatchGridSearch.StockSearch = BatchGridSearch.StockChildren = DropWindowOrder.StockAdopt = false;
        }

        internal static void WarmCompatibility()
        {
            _stockGeometry = GeometryIsUnpatched();
            BatchGridSearch.CheckCompatibility();
        }
        internal static bool StockGeometry => _stockGeometry ??= GeometryIsUnpatched();

        private static bool GeometryIsUnpatched()
        {
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var type = method.DeclaringType;
                if (type == typeof(GridShape) || type == typeof(GridShapeBuilder) ||
                    (type == typeof(GameItem) && (method.Name == "get_modifiedShape" || method.Name == "get_unitCount")) ||
                    (GridInventoryIndex.IsStandardGrid(type?.DeclaringType) &&
                     (method.Name.StartsWith("<TryInventorySlot>b__", StringComparison.Ordinal) ||
                      method.Name.StartsWith("<CheckInventorySlotStillValid>b__", StringComparison.Ordinal) ||
                      method.Name.StartsWith("<CheckShapePlacement>b__", StringComparison.Ordinal))))
                    return false;
            }
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            bool group = __originalMethod.Name == nameof(GameGridInventory.CheckShapePlacement);
            int marker = code.FindIndex(i => i.opcode == OpCodes.Newobj &&
                i.operand is ConstructorInfo ctor && ctor.DeclaringType == typeof(SlotMarker));
            if (!group && (marker < 0 || marker + 1 >= code.Count ||
                !code[marker + 1].opcode.Name.StartsWith("stloc", StringComparison.Ordinal)))
                return code;

            if (__originalMethod.Name == nameof(GameInventory.TryInventorySlot))
            {
                bool fixedGrid = __originalMethod.DeclaringType == typeof(GameGridInventory);
                var bounds = fixedGrid ? AccessTools.DeclaredMethod(typeof(GridShape), "FullyIntersects")
                                       : AccessTools.DeclaredMethod(typeof(GridShape), "FullyIntersectsRect");
                int at = code.FindIndex(i => i.Calls(bounds));
                if (at >= 0)
                {
                    var call = code[at];
                    call.opcode = OpCodes.Call;
                    call.operand = fixedGrid ? AccessTools.DeclaredMethod(typeof(GridPlacementSearch), nameof(FitsMask))
                                             : AccessTools.DeclaredMethod(typeof(GridPlacementSearch), nameof(FitsRect));
                    code.InsertRange(at + 1, new[] {
                        new CodeInstruction(OpCodes.Ldarg_0),
                        fixedGrid ? CodeInstruction.LoadField(typeof(GameGridInventory), "items")
                                  : CodeInstruction.LoadField(typeof(GameGridScrollableInventory), "items"),
                        CodeInstruction.LoadLocal(code[marker + 1].LocalIndex()),
                        CodeInstruction.Call(typeof(GridPlacementSearch), nameof(MayFitCell))
                    });
                }
            }

            for (int i = 2; i < code.Count; i++)
            {
                if (code[i].operand is MethodInfo all && all.DeclaringType == typeof(Enumerable) &&
                    all.Name == nameof(Enumerable.All) && code[i - 1].opcode == OpCodes.Newobj &&
                    code[i - 2].opcode == OpCodes.Ldftn && code[i - 2].operand is MethodInfo predicate &&
                    predicate.DeclaringType.DeclaringType == __originalMethod.DeclaringType &&
                    predicate.Name.StartsWith("<" + __originalMethod.Name + ">b__", StringComparison.Ordinal))
                {
                    var call = code[i];
                    var load = group ? new CodeInstruction(OpCodes.Ldarg_2) : CodeInstruction.LoadLocal(code[marker + 1].LocalIndex());
                    load.MoveLabelsFrom(code[i]);
                    code.Insert(i, load);
                    if (group) code.Insert(i + 1, new CodeInstruction(OpCodes.Ldarg_3));
                    call.operand = group
                        ? AccessTools.DeclaredMethod(typeof(GridPlacementSearch), nameof(IsGroupClear))
                        : AccessTools.DeclaredMethod(typeof(GridPlacementSearch), nameof(IsClear));
                    break;
                }
            }
            return code;
        }

        // A confirmed blocker can use the game's existing rejection branch before the All delegate is built.
        private static bool MayFitCell(bool fits, List<GameItem> items, SlotMarker slot)
        {
            if (!fits || items.Count < 16 || !BatchGridSearch.StockSearch || !StockGeometry || GridInventoryIndex.Loading ||
                !(slot.itemGridShape is GridShapeBuilder cell) || cell.GetType() != typeof(GridShapeBuilder) ||
                cell.width != 1 || cell.height != 1 || cell.outside != 0) return fits;

            int hint = GridInventoryIndex.GetBlockers(items)[GridInventoryIndex.Cell(cell.minX, cell.minY)] - 1;
            if ((uint)hint >= (uint)items.Count) return true;
            var resident = items[hint];
            if (resident == slot.item || !(resident?.modifiedShape is GridShapeBuilder other) ||
                other.GetType() != typeof(GridShapeBuilder) || other.minX != cell.minX || other.minY != cell.minY ||
                other.width != 1 || other.height != 1) return true;
            byte value = cell.GetLocal(0, 0);
            return value == 0 || value != other.GetLocal(0, 0) || !StandardPrefix(items, hint);
        }

        private static bool StandardPrefix(List<GameItem> items, int end)
        {
            for (int i = 0; i < end; i++)
                if (items[i]?.modifiedShape?.GetType() != typeof(GridShapeBuilder)) return false;
            return true;
        }

        private static bool FitsMask(GridShape query, GridShape mask, Func<byte, byte, bool> condition)
        {
            if (BatchGridSearch.StockSearch && query is GridShapeBuilder cell && cell.GetType() == typeof(GridShapeBuilder) &&
                cell.width == 1 && cell.height == 1 && mask is GridShapeBuilder grid &&
                grid.GetType() == typeof(GridShapeBuilder) && grid.orientation == 0 && !grid.flipped)
                return condition(cell.GetLocal(0, 0), grid.GetLocal(cell.minX - grid.minX, cell.minY - grid.minY));
            return query.FullyIntersects(mask, condition);
        }

        private static bool FitsRect(GridShape query, int width, int height, Func<byte, byte, bool> condition)
        {
            if (BatchGridSearch.StockSearch && query is GridShapeBuilder cell && cell.GetType() == typeof(GridShapeBuilder) &&
                cell.width == 1 && cell.height == 1)
                return condition(cell.GetLocal(0, 0), (byte)(cell.minX >= 0 && cell.minX < width &&
                    cell.minY >= 0 && cell.minY < height ? 0 : 1));
            return query.FullyIntersectsRect(width, height, condition);
        }

        internal static bool IsClear(IEnumerable<GameItem> source, Func<GameItem, bool> allowed, SlotMarker slot)
            => CheckBounds(source, allowed, slot.itemGridShape, slot);

        private static bool IsGroupClear(IEnumerable<GameItem> source, Func<GameItem, bool> allowed,
            GridShape shape, List<GameItem> ignored)
        {
            if (ignored == null) return source.All(allowed);
            foreach (var item in ignored)
                if (item != null && item.GetType() != typeof(GameItemElement))
                    return source.All(allowed);
            return CheckBounds(source, allowed, shape, null);
        }

        private static bool CheckBounds(IEnumerable<GameItem> source, Func<GameItem, bool> allowed, GridShape query, SlotMarker slot)
        {
            if (GridInventoryIndex.Loading || !(source is List<GameItem> items) || items.Count < 16 ||
                query?.GetType() != typeof(GridShapeBuilder) ||
                !StockGeometry)
                return source.All(allowed);

            var shape = (GridShapeBuilder)query;
            if (shape.outside != 0)
                return items.All(allowed);
            int left = shape.minX, top = shape.minY;
            var blockers = GridInventoryIndex.GetBlockers(items);
            int cell = GridInventoryIndex.Cell(left, top);
            int hint = blockers[cell] - 1;
            if ((uint)hint < (uint)items.Count && items[hint]?.modifiedShape is GridShapeBuilder blocker &&
                blocker.GetType() == typeof(GridShapeBuilder))
            {
                bool sameCell = slot != null && items[hint] != slot.item && shape.width == 1 && shape.height == 1 &&
                    blocker.width == 1 && blocker.height == 1 && left == blocker.minX && top == blocker.minY;
                if (sameCell || blocker.minX <= shape.maxX && blocker.minY <= shape.maxY &&
                    blocker.maxX >= left && blocker.maxY >= top)
                {
                    // Earlier custom shapes must observe the original evaluation order.
                    if (!StandardPrefix(items, hint)) return items.All(allowed);
                    if (sameCell)
                    {
                        byte value = shape.GetLocal(0, 0);
                        if (value != 0 && value == blocker.GetLocal(0, 0)) return false;
                    }
                    else if (!allowed(items[hint])) return false;
                }
            }
            int right = shape.maxX, bottom = shape.maxY;
            int position = 0;
            foreach (GameItem resident in items)
            {
                if (resident?.modifiedShape?.GetType() != typeof(GridShapeBuilder))
                    return items.All(allowed);
                var other = (GridShapeBuilder)resident.modifiedShape;
                if (other.minX <= right && other.minY <= bottom && other.maxX >= left && other.maxY >= top &&
                    !allowed(resident))
                {
                    blockers[cell] = position + 1;
                    return false;
                }
                position++;
            }
            return true;
        }
    }
}
