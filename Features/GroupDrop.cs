using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线：框选后松手时，由我们执行交互（正向 + 逆向），随后取消群组拖拽完成收尾。
    // 不涉及 flag 标记（批量操作按次执行，不需要防重复）。
    internal static class GroupDrop
    {
        // 松手时调用（挂在 ItemMultiSelectHandler.OnEventRelease 的 Prefix）。
        // 只在"左键松开"这一下接管；返回 false 拦截原生处理，其余情况放行。
        internal static bool SuppressNativeDrop()
        {
            if (!Input.GetMouseButtonUp(0))
                return true;

            System.Collections.Generic.List<GameItem> sources = SourceProvider.ResolveGroup();
            GameItem target = CurrentTarget();
            if (sources == null || target == null)
                return true;

            InteractionLayer.Apply(
                sources,
                new System.Collections.Generic.List<GameItem> { target });

            CancelGroupDrag();
            return false;
        }

        // 悬停的目标物品（由游戏在拖拽期间更新）。
        private static GameItem CurrentTarget()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            return handler == null ? null : handler.hoverItem;
        }

        // 收尾：取消群组拖拽（恢复幽灵显示、清理选中集合与高亮）。
        private static void CancelGroupDrag()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            if (handler != null)
                handler.CustomCancel();
        }
    }
}
