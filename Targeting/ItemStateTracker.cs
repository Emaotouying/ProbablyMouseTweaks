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
    //   · DebugString —— 明文指纹（调试显示用，不参与判定）。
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

        // ---------------------------------------------------------------- 明文指纹（调试）

        // 明文指纹（调试显示用；判定走上面的 64 位指纹）。
        internal static string DebugString(GameItem item)
        {
            var sb = new System.Text.StringBuilder();
            AppendSelf(sb, item);

            if (item != null && MachineItemProvider.IsMachine(item))
            {
                System.Collections.Generic.List<GameItem> inner =
                    MachineItemProvider.GetContainedItems(item);
                for (int i = 0; i < inner.Count; i++)
                {
                    sb.Append('|');
                    AppendSelf(sb, inner[i]);
                }
            }

            return sb.ToString();
        }

        // 单个物品**自身**的指纹（不含它的内容物）。
        private static void AppendSelf(System.Text.StringBuilder sb, GameItem item)
        {
            if (item == null)
            {
                sb.Append("null");
                return;
            }

            sb.Append(item.Pointer).Append('|');

            GameItemElement element = item.TryCast<GameItemElement>();
            sb.Append(element != null && element.IsDestroyed() ? "dead" : "alive").Append('|');
            sb.Append(item.identifier).Append('|');

            GameInventory parent = item.parentInventory;
            sb.Append(parent == null ? "noinv" : parent.Pointer.ToString()).Append('|');

            // 所属容器（机器等）。
            // ⚠️ 仅凭 parentInventory 抓不到「物品被放进机器」这种变化 ——
            //    实测：拖水容器到机器上松手，容器被放进机器，位置明显变了，
            //    但旧指纹判定"没变化"，于是错误地走了反转（水倒进自己 → 水消失）。
            GameItem owner = parent == null ? null : parent.GetParentItem();
            sb.Append(owner == null ? "noroot" : owner.Pointer.ToString()).Append('|');

            // ⚠️ 这里**不要**用 TryInventorySlot 取槽位下标 ——
            //    它是一次网格搜索，实测 7 个物品时单次指纹要 6.6ms（1 个物品时仅 0.08ms），
            //    批量场景下指纹要算 O(N×M) 次，会直接造成明显卡顿（实测 46ms/次）。
            //    位置变化用上面两个便宜字段（parentInventory + 所属容器）判断即可。

            TagSystem state = item.state;
            Il2CppSystem.Collections.Generic.Dictionary<string, TagState> tags =
                state == null ? null : state.dict;
            if (tags == null)
                return;

            var keys = new System.Collections.Generic.List<string>();
            foreach (var pair in tags)
                keys.Add(pair.Key);
            keys.Sort();

            for (int i = 0; i < keys.Count; i++)
            {
                TagState tag = tags[keys[i]];
                sb.Append(keys[i]).Append(':');
                if (tag == null)
                    sb.Append('?');
                else
                    sb.Append(tag.valueEnabled ? '1' : '0')
                      .Append(',').Append(tag.valueInt)
                      .Append(',').Append(tag.valueFloat)
                      .Append(',').Append(tag.valueBool ? '1' : '0');
                sb.Append(';');
            }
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
