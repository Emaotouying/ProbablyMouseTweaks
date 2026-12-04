using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    internal sealed class GridInventoryIndex
    {
        internal static bool IsStandardGrid(Type type) => type == typeof(GameGridInventory) || type == typeof(GameGridScrollableInventory);
        private const int BatchSize = 16;
        private static readonly FieldInfo ItemsField = AccessTools.DeclaredField(typeof(GameGridInventory), "items");
        private static readonly FieldInfo ScrollItemsField = AccessTools.DeclaredField(typeof(GameGridScrollableInventory), "items");
        private static ConditionalWeakTable<List<GameItem>, GridInventoryIndex> _indexes = new ConditionalWeakTable<List<GameItem>, GridInventoryIndex>();
        private static readonly Queue<GridInventoryIndex> Pending = new Queue<GridInventoryIndex>();
        private static List<GameItem> _frameItems;
        private static GridInventoryIndex _frameIndex;
        private static bool? _stockGetter;
        private static bool _loading;
        internal static bool Loading => _loading;

        private int _next;
        private int _cellOffset;
        private int _warmedCount = -1;
        private bool _queued;
        private bool _revisit;
        private readonly WeakReference<List<GameItem>> _items;
        // 提示只保存序号，每次使用都按实时形状及当前列表复核。
        private int[] _blockers;
        private int[] Blockers => _blockers ??= new int[1024];
        private GridInventoryIndex(List<GameItem> items) => _items = new WeakReference<List<GameItem>>(items);
        internal static int Cell(int x, int y) => (x & 31) | ((y & 31) << 5);
        private static GridInventoryIndex For(List<GameItem> items) =>
            _indexes.GetValue(items, list => new GridInventoryIndex(list));

        internal static int[] GetBlockers(List<GameItem> items)
        {
            if (!ReferenceEquals(items, _frameItems))
            {
                _frameItems = items;
                _frameIndex = For(items);
                _frameIndex.Enqueue(items);
            }
            return _frameIndex.Blockers;
        }

        internal static void MembershipChanged(List<GameItem> items)
        {
            if (_loading || !_indexes.TryGetValue(items, out var index)) return;
            index._warmedCount = -1;
            // 连续整理时先走完当前批次，再补扫已经经过的部分。
            index._revisit |= index._next != 0 || index._cellOffset != 0;
            if (items.Count >= BatchSize) index.Enqueue(items);
        }

        internal static void Reset()
        {
            Pending.Clear();
            _frameItems = null;
            _frameIndex = null;
            _indexes = new ConditionalWeakTable<List<GameItem>, GridInventoryIndex>();
            _stockGetter = null;
            _loading = false;
        }

        internal static void BeginLoad()
        {
            Reset();
            _loading = true;
        }

        internal static void EndLoad()
        {
            _loading = false;
            _stockGetter = UnmodifiedGetter();
            var entry = EmporiumEntry.Instance;
            if (entry != null)
            {
                Schedule(entry.invElement);
                Schedule(entry.backInvinvElement);
                Schedule(entry.showcaseElement);
            }
            if (WindowsHandler.current != null)
                foreach (var window in WindowsHandler.current.visibleWindows)
                    ScheduleWindow(window);
            Work(Stopwatch.Frequency / 2000);
        }

        internal static void ScheduleWindow(PixelWindow window)
        {
            if (_loading) return;
            PixelElement element = window.childElement;
            while (element is ScrollElement scroll)
                element = scroll.childElement;
            if (element is GameInventory grid)
                Schedule(grid);
            else if (element is MachineryTabs || element is MachineryIntake)
                foreach (var node in MachineryContainerUtils.Collect(element))
                    if (node is GameInventory page)
                        Schedule(page);
        }

        private static bool UnmodifiedGetter() =>
            !Harmony.GetAllPatchedMethods().Any(m =>
                (IsStandardGrid(m.DeclaringType)
                    && m.Name == "get_childItems") ||
                (m.DeclaringType == typeof(GameItem) && m.Name == "get_modifiedShape"));

        private static bool Supported(GameInventory grid) => !_loading &&
            IsStandardGrid(grid?.GetType()) && (_stockGetter ??= UnmodifiedGetter());

        private static void Schedule(GameInventory grid)
        {
            if (!Supported(grid) || !GridPlacementSearch.StockGeometry) return;
            var field = grid is GameGridInventory ? ItemsField : ScrollItemsField;
            var items = (List<GameItem>)field.GetValue(grid);
            if (items.Count >= BatchSize)
                For(items).Enqueue(items);
        }

        private void Enqueue(List<GameItem> items)
        {
            if (!_queued && _warmedCount != items.Count)
            {
                _queued = true;
                Pending.Enqueue(this);
            }
        }

        internal static void Work(long budget)
        {
            _frameItems = null;
            _frameIndex = null;
            if (Pending.Count == 0) return;
            long start = Stopwatch.GetTimestamp();
            do
            {
                var index = Pending.Dequeue();
                index._queued = false;
                if (!index._items.TryGetTarget(out var items)) continue;
                index.Extend(items);
                index.Enqueue(items);
            } while (Pending.Count != 0 && Stopwatch.GetTimestamp() - start < budget);
        }

        private void Extend(List<GameItem> items)
        {
            for (int work = 0; work < BatchSize && _next < items.Count; work++)
            {
                var item = items[_next];
                if (item?.modifiedShape?.GetType() == typeof(GridShapeBuilder))
                {
                    var shape = (GridShapeBuilder)item.modifiedShape;
                    int width = Math.Min(32, shape.globalWidth);
                    int cells = width * Math.Min(32, shape.globalHeight);
                    if (_cellOffset < cells)
                    {
                        int x = shape.minX + _cellOffset % width;
                        int y = shape.minY + _cellOffset / width;
                        if (((GridShape)shape).Get(x, y) != 0)
                            Blockers[Cell(x, y)] = _next + 1;
                        if (++_cellOffset < cells) continue;
                    }
                }
                _cellOffset = 0;
                _next++;
            }
            if (_next >= items.Count)
            {
                _warmedCount = _revisit ? -1 : items.Count;
                _revisit = false;
                _next = 0;
                _cellOffset = 0;
            }
        }

        private static int Lookup(GameInventory grid, List<GameItem> items, GameItem item)
        {
            var type = grid.GetType();
            if (_loading || !IsStandardGrid(type) ||
                !(_stockGetter ??= UnmodifiedGetter()) || item?.GetType() != typeof(GameItemElement))
                return grid.childItems.IndexOf(item);
            for (int i = 0; i < items.Count; i++)
            {
                var resident = items[i];
                if (ReferenceEquals(resident, item)) return i;
                // 原版在副本上执行 IndexOf。自定义 Equals 即使改变库存也按原时序处理。
                if (resident != null && resident.GetType() != typeof(GameItemElement))
                    return grid.childItems.IndexOf(item);
            }
            return -1;
        }
        internal static IEnumerable<CodeInstruction> ReplaceIndexLookup(IEnumerable<CodeInstruction> instructions, Type inventoryType)
        {
            var code = instructions.ToList();
            var indexOf = AccessTools.DeclaredMethod(typeof(List<GameItem>), "IndexOf", new[] { typeof(GameItem) });
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (!(code[i].operand is MethodInfo getter) || getter.Name != "get_childItems" ||
                    (getter.DeclaringType != inventoryType && getter.DeclaringType != typeof(GameInventory)) ||
                    code[i + 1].opcode != OpCodes.Ldarg_1 || !code[i + 2].Calls(indexOf)) continue;
                code[i].opcode = OpCodes.Dup;
                code[i].operand = null;
                code[i + 2].opcode = OpCodes.Call;
                code[i + 2].operand = AccessTools.DeclaredMethod(typeof(GridInventoryIndex), nameof(Lookup));
                code.Insert(i + 1, new CodeInstruction(OpCodes.Ldfld, inventoryType == typeof(GameGridInventory) ? ItemsField : ScrollItemsField));
                break;
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class GridSlotLookupHook
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.GetIncompleteItemInventorySlot));
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.GetItemInventorySlot));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.GetIncompleteItemInventorySlot));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.GetItemInventorySlot));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
            => GridInventoryIndex.ReplaceIndexLookup(instructions, __originalMethod.DeclaringType);
    }
    [HarmonyPatch]
    internal static class GridWindowHook
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(PixelWindow), nameof(PixelWindow.Show), Type.EmptyTypes);
            yield return AccessTools.DeclaredMethod(typeof(PixelWindow), nameof(PixelWindow.Show),
                new[] { typeof(UnityEngine.Vector2), typeof(UnityEngine.Vector2), typeof(bool) });
        }

        // Show 与 ToFront 共用 TryAddWindow。只有真正显示窗口的调用点需要预热。
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(
                AccessTools.DeclaredMethod(typeof(WindowsHandler), nameof(WindowsHandler.TryAddWindow)),
                AccessTools.DeclaredMethod(typeof(GridWindowHook), nameof(AddShownWindow)));

        private static bool AddShownWindow(PixelWindow window)
        {
            bool added = WindowsHandler.TryAddWindow(window);
            if (added) GridInventoryIndex.ScheduleWindow(window);
            return added;
        }
    }

    [HarmonyPatch]
    internal static class GridMembershipHook
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.UncheckedAccept));
            yield return AccessTools.DeclaredMethod(typeof(GameGridInventory), nameof(GameInventory.Expel));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.UncheckedAccept));
            yield return AccessTools.DeclaredMethod(typeof(GameGridScrollableInventory), nameof(GameInventory.Expel));
        }

        private static void Postfix(bool __result, List<GameItem> ___items)
        {
            if (__result) GridInventoryIndex.MembershipChanged(___items);
        }
    }
}
