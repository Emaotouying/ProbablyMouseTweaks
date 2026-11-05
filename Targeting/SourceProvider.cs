namespace ProbablyMouseTweaks.Targeting
{
    // 框选列表 → 可作用的物品列表。
    //
    // 本文件**只做列表转换**，不读任何游戏私有字段：`selectedItems` 等字段的取值
    // 由各 patch 通过 Harmony 的 `___字段名` 参数注入后传进来。
    internal static class SourceProvider
    {
        // 框选中的全部物品；没有有效物品时返回 null。
        internal static System.Collections.Generic.List<GameItem> ResolveGroup(
            System.Collections.Generic.List<GameItemElement> selected)
        {
            if (selected.Count == 0)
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
