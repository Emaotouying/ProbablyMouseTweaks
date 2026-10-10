using System;
using Il2Cpp;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品状态：**指纹** + **flag 标识**。
    //
    //   · Fingerprint —— 前后各取一次、比对是否变化，判断"这次交互到底有没有真的发生"。
    //     **覆盖机器 + 机器内部物品**：内部变了，机器自身的标签未必跟着变。
    //   · Flag / IsFlagged / ClearFlags —— 给对象打/查/清标记，按底层指针记录
    //
    // ⚠️ 本文件不要 using Il2CppSystem.Collections.Generic ——
    //    否则 System 版集合会被解析成 IL2CPP 版本而抛异常。
    internal static class ItemStateTracker
    {
        // 物品指纹。**若是机器，连带它内部物品的指纹** ——
        // 只比机器自身会漏判（如"往机器里的水罐倒水"：机器标签不变、内部水罐变了）。
        internal static string Fingerprint(GameItem item)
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
