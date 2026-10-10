using Il2Cpp;
using Il2CppSystem.Collections.Generic;

namespace ProbablyMouseTweaks.Targeting
{
    // 取「当前正在操作的物品列表」。
    //
    // 对外提供**三个**函数，对应三套互不相干的逻辑：
    //   · ResolveEquipped —— 工具装配状态
    //   · ResolveDrag     —— 单个物品左键拖拽
    //   · ResolveGroup    —— 多个物品框选
    //
    // 三者都**没拿到时返回 null**（不是空表）—— 调用方直接判 null 即可，不必再判断数量。
    //
    // ⚠️ 本文件 using 了 Il2CppSystem.Collections.Generic（因为 handler.selectedItems
    //    返回的是 IL2CPP 版 List），所以**自己 new 集合时必须写全名
    //    System.Collections.Generic.List<...>** —— 否则会被解析成 IL2CPP 版本，
    //    它对多数类型组合没有 AOT 代码，静态构造会直接抛异常。
    internal static class SourceProvider
    {
        // ──────────────────────────────── 工具装配 ────────────────────────────────

        // 当前装备的那一个工具。未装备时返回 null。
        internal static GameItem ResolveEquipped()
        {
            ItemSelectHandler handler = ItemSelectHandler.current;
            return handler == null ? null : handler.GetEquippedItem();
        }

        // ──────────────────────────────── 拖拽 ────────────────────────────────

        // 单个物品左键拖拽中的那一个。未拖拽时返回 null。
        internal static GameItem ResolveDrag()
        {
            ItemMouseDragHandler handler = ItemMouseDragHandler.current;
            return handler == null ? null : handler.GetCurrentItem();
        }

        // ──────────────────────────────── 批量框选 ────────────────────────────────

        // 框选中的全部物品。无框选时返回 null。
        internal static System.Collections.Generic.List<GameItem> ResolveGroup()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            if (handler == null || !handler.HasSelection)
                return null;

            List<GameItemElement> selected = handler.selectedItems;
            if (selected == null || selected.Count == 0)
                return null;

            var items = new System.Collections.Generic.List<GameItem>(selected.Count);
            for (int i = 0; i < selected.Count; i++)
            {
                GameItemElement element = selected[i];
                if (element != null && !element.IsDestroyed())
                    items.Add(element);
            }

            return items.Count == 0 ? null : items;
        }
    }
}
