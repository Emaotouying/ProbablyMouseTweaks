using System;
using System.Collections.Generic;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 交互中间层 —— 三条链路（工具装配 / 单个拖拽 / 批量框选）最终都调这里。
    //
    // 因为游戏里有「机器标签」的物品，这里按四步依次尝试，任一步**有效果**就停：
    //   ① 正向          ② 正向 + 拆开机器
    //   ③ 反向          ④ 反向 + 拆开机器
    //
    // 每一步完成全部配对，普通 Target 或已观测到的状态变化均视为生效。
    //
    internal static class InteractionLayer
    {
        // 目标未被作用过时执行一次交互（含 flag 去重与打标）；返回有没有发生变化。
        // interacted：是否派发过交互（门禁通过），与"状态有没有变化"无关。
        // flag 由调用方在"本轮结束"时用 ItemStateTracker.ClearFlags 清理。
        // 两个都是机器时，拆分机器时排除电池（玩家交互两台机器基本不是为了互换电池）。
        internal static bool TryApply(GameItem item, GameItem target, out bool interacted)
        {
            interacted = false;

            if (ItemStateTracker.IsFlagged(target))
                return false;

            bool sourceMachine = MachineItemProvider.IsMachine(item);
            bool targetMachine = MachineItemProvider.IsMachine(target);

            using var pair = PairLists.Rent();
            pair.Sources.Add(item);
            pair.Targets.Add(target);
            bool changed = Apply(pair.Sources, pair.Targets, out interacted,
                sourceMachine || targetMachine, sourceMachine && targetMachine);

            ItemStateTracker.Flag(target);
            return changed;
        }

        // 执行 a 与 b 之间的交互；返回**有没有任何一步产生了效果**（状态变化或有效 target）。
        // interacted：是否有任何一步派发过交互（门禁通过）。
        // excludeBattery：拆分机器时排除电池（两个都是机器的场景）。
        internal static bool Apply(
            List<GameItem> a,
            List<GameItem> b,
            out bool interacted)
        {
            interacted = false;

            if (a == null || b == null || a.Count == 0 || b.Count == 0)
                return false;

            return Apply(a, b, out interacted, HasMachine(a) || HasMachine(b), false);
        }

        private static bool Apply(List<GameItem> a, List<GameItem> b, out bool interacted,
            bool mayHaveMachine, bool excludeBattery)
        {
            bool forward = ItemInteraction.ApplyPairs(a, b, out bool forwardInteracted);
            interacted = forwardInteracted;
            if (forward)
                return true;

            if (mayHaveMachine)
            {
                bool forwardMachines = ApplyMachinePairs(a, b, excludeBattery, out bool forwardMachineInteracted);
                interacted |= forwardMachineInteracted;
                if (forwardMachines)
                    return true;
            }

            bool reverse = ItemInteraction.ApplyPairs(b, a, out bool reverseInteracted);
            interacted |= reverseInteracted;
            if (reverse)
                return true;

            if (mayHaveMachine)
            {
                bool reverseMachines = ApplyMachinePairs(b, a, excludeBattery, out bool reverseMachineInteracted);
                interacted |= reverseMachineInteracted;
                return reverseMachines;
            }

            return false;
        }

        private static bool HasMachine(List<GameItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (MachineItemProvider.IsMachine(items[i]))
                    return true;
            }
            return false;
        }

        private static bool ApplyMachinePairs(
            List<GameItem> sources,
            List<GameItem> targets,
            bool excludeBattery,
            out bool interacted)
        {
            using var pair = PairLists.Rent();
            ExpandMachines(sources, excludeBattery, pair.Sources);
            ExpandMachines(targets, excludeBattery, pair.Targets, pair.MachineEnds);
            return ItemInteraction.ApplyPairs(pair.Sources, pair.Targets, out interacted, pair.MachineEnds);
        }

        // 每次展开都重读当前机器。原始配对及回调重入期间，各自独占列表。
        internal sealed class PairLists : IDisposable
        {
            [ThreadStatic] private static Stack<PairLists> _available;
            internal readonly List<GameItem> Sources = new List<GameItem>();
            internal readonly List<GameItem> Targets = new List<GameItem>();
            internal readonly List<int> MachineEnds = new List<int>();

            internal static PairLists Rent()
            {
                _available ??= new Stack<PairLists>();
                return _available.Count == 0 ? new PairLists() : _available.Pop();
            }

            public void Dispose()
            {
                Sources.Clear();
                Targets.Clear();
                MachineEnds.Clear();
                _available.Push(this);
            }
        }

        private static void ExpandMachines(List<GameItem> items, bool excludeBattery,
            List<GameItem> result, List<int> machineEnds = null)
        {
            for (int i = 0; i < items.Count; i++)
            {
                GameItem item = items[i];
                if (item == null)
                    continue;

                if (MachineItemProvider.IsMachine(item))
                {
                    using var contents = MachineItemProvider.GetContainedItems(item);
                    var inner = contents.Items;

                    int start = result.Count;
                    for (int j = 0; j < inner.Count; j++)
                    {
                        if (excludeBattery && inner[j].IsTag("power_source_item"))
                            continue;

                        result.Add(inner[j]);
                    }
                    if (machineEnds != null)
                        for (int j = start; j < result.Count; j++)
                            machineEnds.Add(result.Count);
                }
                else
                {
                    result.Add(item);
                    machineEnds?.Add(0);
                }
            }

        }
    }
}
