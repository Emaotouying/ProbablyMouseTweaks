namespace ProbablyMouseTweaks.Targeting
{
    // 物品状态标记：给对象打/查/清 flag，用于"每个目标每轮只施加一次"。
    internal static class ItemStateTracker
    {
        private static readonly System.Collections.Generic.HashSet<GameItem> _flagged =
            new System.Collections.Generic.HashSet<GameItem>();

        // 给对象打上 flag 标识。
        internal static void Flag(GameItem item)
        {
            if (item != null)
                _flagged.Add(item);
        }

        // 该对象是否已有 flag 标识。
        internal static bool IsFlagged(GameItem item) =>
            item != null && _flagged.Contains(item);

        // 清空全部 flag 标识。
        internal static void ClearFlags() => _flagged.Clear();
    }
}
