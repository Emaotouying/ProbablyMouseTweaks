using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    [HarmonyPatch(typeof(GameGridInventory), nameof(GameGridInventory.TryInventorySlot),
        new[] { typeof(GameItem), typeof(int), typeof(UnityEngine.Vector2), typeof(GridShape), typeof(TagSystem) })]
    internal static class GridPlacementSearch
    {
        // 每个格子只记上次挡住它的列表下标。不同库存、位置或朝向可以共用同一格提示。
        // 下标只用于寻找候选，命中仍需用当次原版谓词确认。
        [ThreadStatic] private static int[] _blockers;
        private static bool? _stockGeometry;

        internal static void ResetCompatibility() => _stockGeometry = null;
        internal static void WarmCompatibility() => _stockGeometry = GeometryIsUnpatched();

        private static bool GeometryIsUnpatched()
        {
            foreach (var method in Harmony.GetAllPatchedMethods())
            {
                var type = method.DeclaringType;
                if (type == typeof(GridShape) || type == typeof(GridShapeBuilder) ||
                    (type == typeof(GameItem) && (method.Name == "get_modifiedShape" || method.Name == "get_unitCount")) ||
                    (type?.DeclaringType == typeof(GameGridInventory) &&
                     method.Name.StartsWith("<TryInventorySlot>b__", StringComparison.Ordinal)))
                    return false;
            }
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int marker = code.FindIndex(i => i.opcode == OpCodes.Newobj &&
                i.operand is ConstructorInfo ctor && ctor.DeclaringType == typeof(SlotMarker));
            if (marker < 0 || marker + 1 >= code.Count || !code[marker + 1].opcode.Name.StartsWith("stloc", StringComparison.Ordinal))
                return code;

            for (int i = 2; i < code.Count; i++)
            {
                if (code[i].operand is MethodInfo all && all.DeclaringType == typeof(Enumerable) &&
                    all.Name == nameof(Enumerable.All) && code[i - 1].opcode == OpCodes.Newobj &&
                    code[i - 2].opcode == OpCodes.Ldftn && code[i - 2].operand is MethodInfo predicate &&
                    predicate.DeclaringType.DeclaringType == typeof(GameGridInventory) &&
                    predicate.Name.StartsWith("<TryInventorySlot>b__", StringComparison.Ordinal))
                {
                    var load = CodeInstruction.LoadLocal(code[marker + 1].LocalIndex());
                    load.MoveLabelsFrom(code[i]);
                    code.Insert(i, load);
                    code[i + 1].operand = AccessTools.DeclaredMethod(typeof(GridPlacementSearch), nameof(IsClear));
                    break;
                }
            }
            return code;
        }

        internal static bool IsClear(IEnumerable<GameItem> source, Func<GameItem, bool> allowed, SlotMarker slot)
        {
            if (!(source is List<GameItem> items) || items.Count < 16 ||
                slot.itemGridShape?.GetType() != typeof(GridShapeBuilder) ||
                !(_stockGeometry ??= GeometryIsUnpatched()))
                return source.All(allowed);

            var shape = (GridShapeBuilder)slot.itemGridShape;
            if (shape.outside != 0)
                return items.All(allowed);
            int left = shape.minX, right = shape.maxX, top = shape.minY, bottom = shape.maxY;
            var blockers = _blockers ??= new int[256];
            int cell = (left + 17 * top) & 255;
            int hint = blockers[cell] - 1;
            // 只在纯原版形状构成的前缀内提前确认碰撞。自定义形状可能有回调。
            if ((uint)hint < (uint)items.Count)
            {
                int index = 0;
                while (index <= hint && items[index]?.modifiedShape?.GetType() == typeof(GridShapeBuilder))
                    index++;
                if (index > hint && !allowed(items[hint]))
                    return false;
            }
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
