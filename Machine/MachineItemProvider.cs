using System;
using System.Diagnostics;

namespace ProbablyMouseTweaks.Machine
{
    // 机器（MACHINE）内部物品的读取工具。
    //
    // 单一职责：只负责「把机器里面的物品取出来」。
    //   水容器判定、容量判定不属于本类，请用 GameItem.IsTag("LIQUID_CONTAINER_TAG") / WaterHelper 自行处理。
    //
    // 除主职责外只做两件事：IsMachine、IsValidContainedItem。
    //
    // 实现：机器内部是图结构（GameItem → PixelWindow → GameInventory → ...），
    //       从 machine.children 递归收集，不写死层级，故机器种类变化也能取到物品。
    //
    // 注意：本文件 using 了 System.Collections.Generic（游戏的 List），
    //       因此对外返回的 .NET List 必须写全名 System.Collections.Generic.List<T>。
    internal static class MachineItemProvider
    {
        // 递归深度上限：图结构理论上可能成环，没有上限会栈溢出崩溃。
        // 实测层级仅 3 层（机器 → PixelWindow → GameInventory → 物品），10 层余量充足。
        private const int MaxDepth = 10;

        // 下面两个 "MACHINE" 值相同但**属于不同命名空间**（一个是 tag 名、一个是 itemTypes 值），
        // 游戏数据若调整可能只改其中之一，故刻意分开定义、不要合并。
        private const string StandardMachineTag = "STANDARD_MACHINE_TAG";
        private const string MachineTag = "MACHINE";
        private const string MachineTypeName = "MACHINE";

        // 慢松手日志按前后差值取样。仅包围本模组的收集，不修改游戏库存方法。
        [ThreadStatic] internal static long CollectionTicks;
        [ThreadStatic] internal static long Collections;
        [ThreadStatic] internal static long SlotChecks;

        // 返回机器内部的所有合法物品（不含机器自身）。
        // 调用方已判定为机器。
        internal static Collector GetContainedItems(GameItem machine)
        {
            long priorTicks = CollectionTicks;
            long start = Stopwatch.GetTimestamp();
            var collector = Collector.Rent();
            Collections++;

            // 主路径：children 图。实测机器内容物正是挂在这里。
            System.Collections.Generic.List<GraphNodeStorage> children = machine.children;
            if (children != null)
            {
                for (int i = 0; i < children.Count; i++)
                    collector.Walk(children[i], 0);
            }

            // 兜底：个别机器的内容物可能只挂在 contentWindow 下；重叠部分由 Collector 按指针去重。
            PixelWindow contentWindow = machine.contentWindow;
            if (contentWindow != null && (children == null || !children.Contains(contentWindow)))
                collector.Walk(contentWindow as GraphNodeStorage, 0);

            // 若槽位回调重入，外层的时间已经包含内层耗时。
            CollectionTicks = priorTicks + (Stopwatch.GetTimestamp() - start);
            return collector;
        }

        // 传入的对象是不是「机器」。
        // 多信号「或」判断，偏宽松：漏判会让机器功能完全失效。
        //
        // ⚠️ 但"误判无副作用"这个曾经的判断是**错的** —— 实测教训（2026-10-07）：
        //    误判会让**其他 mod 的机器**进入我们的处理流程，它内部的物品被打了 flag，
        //    随后那台机器的交互全部被拦截（表现为"其他 mod 的电池松手失效"）。
        //    现在调用方已收窄（不再对目标机器做额外派发、拦截也只查对象本身），
        //    但**新增调用方时仍要考虑"误判会不会带来连带影响"**。
        internal static bool IsMachine(GameItem item)
        {
            if (item == null)
                return false;

            if (item.IsTag(StandardMachineTag))
                return true;
            if (item.IsTag(MachineTag))
                return true;

            System.Collections.Generic.List<string> types = item.itemTypes;
            if (types == null)
                return false;

            for (int i = 0; i < types.Count; i++)
            {
                if (string.Equals(types[i], MachineTypeName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // 机器内部的物品是否合法：非空、未销毁、且仍合法地位于其所属库存的槽位中。
        internal static bool IsValidContainedItem(GameItem item)
        {
            if (item == null)
                return false;

            // IsDestroyed() 定义在 GameItemElement 上，GameItem 基类没有，故转一下再判断。
            var asElement = item as GameItemElement;
            if (asElement != null && asElement.IsDestroyed())
                return false;

            GameInventory inventory = item.parentInventory;
            if (inventory == null)
                return false;

            SlotChecks++;
            return inventory.CheckInventorySlotStillValid(item, item.modifiedShape, item.modifiedState);
        }

        // 收集上下文：结果列表 + 去重集合。用嵌套类而非多传参数，避免递归签名膨胀。
        internal sealed class Collector : IDisposable
        {
            [ThreadStatic] private static System.Collections.Generic.Stack<Collector> _available;

            internal static Collector Rent()
            {
                _available ??= new System.Collections.Generic.Stack<Collector>();
                return _available.Count == 0 ? new Collector() : _available.Pop();
            }

            public void Dispose()
            {
                Items.Clear();
                _seen.Clear();
                _available.Push(this);
            }

            internal readonly System.Collections.Generic.List<GameItem> Items =
                new System.Collections.Generic.List<GameItem>();

            private readonly System.Collections.Generic.HashSet<GameItem> _seen =
                new System.Collections.Generic.HashSet<GameItem>();

            internal void Walk(GraphNodeStorage node, int depth)
            {
                if (node == null || depth > MaxDepth)
                    return;

                // 物品节点：收下后不再深入。
                // 不再深入是刻意的 —— 否则会把「容器自己装的东西」也算成机器的内容。
                var asItem = node as GameItem;
                if (asItem != null)
                {
                    Add(asItem);
                    return;
                }

                // 库存节点：它的内容物就是机器里的物品。
                var asInventory = node as GameInventory;
                if (asInventory != null)
                {
                    System.Collections.Generic.List<GameItem> childItems = asInventory.childItems;
                    if (childItems != null)
                    {
                        for (int i = 0; i < childItems.Count; i++)
                            Add(childItems[i]);
                    }
                }

                // 窗口等其它节点：继续往下找。
                System.Collections.Generic.List<GraphNodeStorage> children = node.children;
                if (children == null)
                    return;
                for (int i = 0; i < children.Count; i++)
                    Walk(children[i], depth + 1);
            }

            // 只收合法物品；按底层指针去重，避免同一物品被多条路径重复收集。
            private void Add(GameItem item)
            {
                if (_seen.Add(item) && IsValidContainedItem(item))
                    Items.Add(item);
            }
        }
    }
}
