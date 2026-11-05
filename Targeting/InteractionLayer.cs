using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 交互中间层 —— 三条链路（工具装配 / 单个拖拽 / 批量框选）最终都调这里。
    //
    // 因为游戏里有「机器标签」的物品，这里按四步依次尝试，任一步**有效果**就停：
    //   ① 正向          ② 正向 + 拆开机器
    //   ③ 反向          ④ 反向 + 拆开机器
    //
    // 「有没有效果」是双重门禁，任一成立即为有效果：
    //   · 指纹变化（ItemInteraction.ApplyPairs 返回值，含机器内部物品）；
    //   · 有效 target（ApplyPairs 的 effective，排除空瓶 / 满容器这类必然无效的液体转移）。
    //
    // ⚠️ 本文件不要 using System.Collections.Generic。
    internal static class InteractionLayer
    {
        // 目标未被作用过时执行一次交互（含 flag 去重与打标）；返回有没有发生变化。
        // interacted：是否派发过交互（门禁通过），与"指纹有没有变化"无关。
        // flag 由调用方在"本轮结束"时用 ItemStateTracker.ClearFlags 清理。
        // 两个都是机器时，拆分机器时排除电池（玩家交互两台机器基本不是为了互换电池）。
        internal static bool TryApply(GameItem item, GameItem target, out bool interacted)
        {
            interacted = false;

            if (ItemStateTracker.IsFlagged(target))
                return false;

            bool excludeBattery = MachineItemProvider.IsMachine(item) && MachineItemProvider.IsMachine(target);

            bool changed = Apply(
                new System.Collections.Generic.List<GameItem> { item },
                new System.Collections.Generic.List<GameItem> { target },
                out interacted,
                excludeBattery);

            ItemStateTracker.Flag(target);
            return changed;
        }

        // 执行 a 与 b 之间的交互；返回**有没有任何一步产生了效果**（指纹变化或有效 target）。
        // interacted：是否有任何一步派发过交互（门禁通过）。
        // excludeBattery：拆分机器时排除电池（两个都是机器的场景）。
        internal static bool Apply(
            System.Collections.Generic.List<GameItem> a,
            System.Collections.Generic.List<GameItem> b,
            out bool interacted,
            bool excludeBattery = false)
        {
            interacted = false;

            if (a == null || b == null || a.Count == 0 || b.Count == 0)
                return false;

            bool mayHaveMachine = HasMachine(a) || HasMachine(b);

            bool forward = ItemInteraction.ApplyPairs(a, b, out bool forwardInteracted, out bool forwardEffective);
            interacted |= forwardInteracted;
            if (forward || forwardEffective)
                return true;

            if (mayHaveMachine)
            {
                bool forwardMachines = ItemInteraction.ApplyPairs(
                    ExpandMachines(a, excludeBattery), ExpandMachines(b, excludeBattery),
                    out bool forwardMachineInteracted, out bool forwardMachineEffective);
                interacted |= forwardMachineInteracted;
                if (forwardMachines || forwardMachineEffective)
                    return true;
            }

            bool reverse = ItemInteraction.ApplyPairs(b, a, out bool reverseInteracted, out bool reverseEffective);
            interacted |= reverseInteracted;
            if (reverse || reverseEffective)
                return true;

            if (mayHaveMachine)
            {
                bool reverseMachines = ItemInteraction.ApplyPairs(
                    ExpandMachines(b, excludeBattery), ExpandMachines(a, excludeBattery),
                    out bool reverseMachineInteracted, out bool reverseMachineEffective);
                interacted |= reverseMachineInteracted;
                return reverseMachines || reverseMachineEffective;
            }

            return false;
        }

        private static bool HasMachine(System.Collections.Generic.List<GameItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (MachineItemProvider.IsMachine(items[i]))
                    return true;
            }
            return false;
        }

        // 机器换成它内部的物品；非机器原样保留。
        // excludeBattery：拆出的内部物品里跳过电池。
        private static System.Collections.Generic.List<GameItem> ExpandMachines(
            System.Collections.Generic.List<GameItem> items,
            bool excludeBattery)
        {
            var result = new System.Collections.Generic.List<GameItem>(items.Count);

            for (int i = 0; i < items.Count; i++)
            {
                GameItem item = items[i];
                if (item == null)
                    continue;

                if (MachineItemProvider.IsMachine(item))
                {
                    System.Collections.Generic.List<GameItem> inner =
                        MachineItemProvider.GetContainedItems(item);

                    for (int j = 0; j < inner.Count; j++)
                    {
                        if (excludeBattery && inner[j].IsTag("power_source_item"))
                            continue;

                        result.Add(inner[j]);
                    }
                }
                else
                {
                    result.Add(item);
                }
            }

            return result;
        }
    }
}
