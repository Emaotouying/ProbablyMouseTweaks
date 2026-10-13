using System;
using Il2Cpp;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品状态：**指纹** + **flag 标识**。
    //
    //   · Fingerprints —— 64 位指纹（低 32 位 = 水量；高 32 位 = 其余状态的哈希）：
    //     前后各取一次、用 IsChanged 判断"这次交互到底有没有真的发生"。
    //     **覆盖机器 + 机器内部物品**：每个物品各一个值（内部变了，机器自身未必变）。
    //   · Flag / IsFlagged / ClearFlags —— 给对象打/查/清标记，按底层指针记录
    //
    // ⚠️ 本文件不要 using Il2CppSystem.Collections.Generic ——
    //    否则 System 版集合会被解析成 IL2CPP 版本而抛异常。
    internal static class ItemStateTracker
    {
        // ---------------------------------------------------------------- 指纹生成（64 位）

        // 物品指纹：**机器连带它内部的物品** —— 每个物品各一个 long（自身在前，内部随后）。
        // 编码：低 32 位 = 水量（µl）；高 32 位 = 其余状态的哈希。
        internal static long[] Fingerprints(GameItem item)
        {
            if (item == null || !MachineItemProvider.IsMachine(item))
                return new long[] { ComputeOne(item) };

            System.Collections.Generic.List<GameItem> inner =
                MachineItemProvider.GetContainedItems(item);
            long[] result = new long[inner.Count + 1];
            result[0] = ComputeOne(item);
            for (int i = 0; i < inner.Count; i++)
                result[i + 1] = ComputeOne(inner[i]);
            return result;
        }

        // 一组物品的 64 位指纹（每物品展开成 1~N 个值，依序拼接）。
        internal static long[] Fingerprints(System.Collections.Generic.List<GameItem> items)
        {
            var all = new System.Collections.Generic.List<long>();
            for (int i = 0; i < items.Count; i++)
                all.AddRange(Fingerprints(items[i]));
            return all.ToArray();
        }

        // 单个物品**自身**的 64 位指纹（不含它的内部物品）。
        private static long ComputeOne(GameItem item)
        {
            uint hash = 2166136261u;   // FNV-1a 偏移基数
            int water = 0;

            if (item == null)
            {
                Mix(ref hash, "null");
                return (long)hash << 32;
            }

            Mix(ref hash, item.Pointer.ToInt64());

            GameItemElement element = item.TryCast<GameItemElement>();
            Mix(ref hash, element != null && element.IsDestroyed());

            Mix(ref hash, item.identifier);

            GameInventory parent = item.parentInventory;
            Mix(ref hash, parent != null);
            if (parent != null)
                Mix(ref hash, parent.Pointer.ToInt64());

            GameItem owner = parent == null ? null : parent.GetParentItem();
            Mix(ref hash, owner != null);
            if (owner != null)
                Mix(ref hash, owner.Pointer.ToInt64());

            TagSystem state = item.state;
            Il2CppSystem.Collections.Generic.Dictionary<string, TagState> tags =
                state == null ? null : state.dict;
            if (tags == null)
                return ((long)hash << 32) | (uint)water;

            var keys = new System.Collections.Generic.List<string>();
            foreach (var pair in tags)
                keys.Add(pair.Key);
            keys.Sort();

            for (int i = 0; i < keys.Count; i++)
            {
                TagState tag = tags[keys[i]];
                Mix(ref hash, keys[i]);
                if (tag == null)
                {
                    Mix(ref hash, "?");
                    continue;
                }

                Mix(ref hash, tag.valueEnabled);
                if (keys[i] == "CURRENT_PART_WATER")
                    water = tag.valueInt;          // 水只进低位，不进哈希
                else
                    Mix(ref hash, tag.valueInt);
                Mix(ref hash, tag.valueFloat);
                Mix(ref hash, tag.valueBool);
            }

            return ((long)hash << 32) | (uint)water;
        }

        // FNV-1a：把一个值混入 32 位哈希。
        private static void Mix(ref uint hash, int value)
        {
            hash = (hash ^ (byte)value) * 16777619u;
            hash = (hash ^ (byte)(value >> 8)) * 16777619u;
            hash = (hash ^ (byte)(value >> 16)) * 16777619u;
            hash = (hash ^ (byte)(value >> 24)) * 16777619u;
        }

        private static void Mix(ref uint hash, long value)
        {
            Mix(ref hash, (int)value);
            Mix(ref hash, (int)(value >> 32));
        }

        private static void Mix(ref uint hash, bool value) =>
            Mix(ref hash, value ? 1 : 0);

        private static void Mix(ref uint hash, float value) =>
            Mix(ref hash, BitConverter.SingleToInt32Bits(value));

        private static void Mix(ref uint hash, string value)
        {
            if (value == null)
            {
                Mix(ref hash, -1);
                return;
            }

            for (int i = 0; i < value.Length; i++)
                Mix(ref hash, (int)value[i]);
            Mix(ref hash, value.Length);
        }

        // ---------------------------------------------------------------- 指纹验证

        // 水量容差（µl）：比较两个指纹时，差值不超过该值的水变化视为"无变化"。
        private const long WaterTolerance = 10;

        // 两个指纹（long）之间是否发生了"有效变化"。
        // 编码约定：低 32 位 = 水量，高 32 位 = 其余状态的哈希。
        // 判定：高 32 位不同 → 有变化；高 32 位相同 → 低位差值 > WaterTolerance 才算变化。
        internal static bool IsChanged(long before, long after)
        {
            if ((before >> 32) != (after >> 32))
                return true;

            long dw = (after & 0xFFFFFFFFL) - (before & 0xFFFFFFFFL);
            return System.Math.Abs(dw) > WaterTolerance;
        }

        // 两组指纹之间是否发生了"有效变化"：长度不同 → 有变化；否则逐对判定，任一有变化即为真。
        internal static bool IsChanged(long[] before, long[] after)
        {
            if (before.Length != after.Length)
                return true;

            for (int i = 0; i < before.Length; i++)
            {
                if (IsChanged(before[i], after[i]))
                    return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- flag 标识

        private static readonly System.Collections.Generic.HashSet<IntPtr> _flagged =
            new System.Collections.Generic.HashSet<IntPtr>();

        // 给对象打上 flag 标识。
        internal static void Flag(GameItem item)
        {
            if (item != null)
                _flagged.Add(item.Pointer);
        }

        // 该对象是否已有 flag 标识。
        internal static bool IsFlagged(GameItem item) =>
            item != null && _flagged.Contains(item.Pointer);

        // 清空全部 flag 标识。
        internal static void ClearFlags() => _flagged.Clear();
    }
}
