using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 松手路线：左键松手时接管原版的放下处理（EndDrag），手动执行：
    //   ① 放入容器（TryAcceptAll）—— 放进生效就到此为止
    //   ② 物体逻辑交互（InteractionLayer：正向 / 逆向 / 拆机器）—— 没放进才执行
    //   ③ 收尾（结束拖拽）
    //
    // 之所以拦 EndDrag 而不是 GameItem.Target：目标为机器时原版在 MayTarget 门禁
    // 就退出、根本不会调 Target —— 必须从更上层接管才能覆盖这类场景。
    internal static class DropApply
    {
        // 左键松手时调用（挂在 ItemMouseDragHandler.EndDrag 的 Prefix）。
        // 返回 false 拦截原版；不是左键松手 / 没有拖拽物 / 没有目标时放行。
        internal static bool SuppressNativeEndDrag()
        {
            if (!Input.GetMouseButtonUp(0))
                return true;

            GameItem source = SourceProvider.ResolveDrag();
            GameItem target = CurrentTarget();
            if (source == null || target == null || source.Pointer == target.Pointer)
                return true;

            // 放入容器；放进生效就不再交互（放进后再交互会作用到"刚放进去的自己"上）。
            string before = ItemStateTracker.Fingerprint(source);
            target.TryAcceptAll(source);
            bool placed = ItemStateTracker.Fingerprint(source) != before;

            // 拖拽中用触发键交互过 → 松手不再重复作用。
            if (!placed && !TriggerKeyApply.Changed)
                InteractionLayer.TryApply(source, target);

            CancelDrag();
            return false;
        }

        // 光标下的目标（由游戏每帧算好）。
        private static GameItem CurrentTarget()
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            return drag == null ? null : drag.lastItem;
        }

        // 收尾：结束本次拖拽（恢复显示、清理状态）。
        private static void CancelDrag()
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            if (drag != null)
                drag.Cancel();
        }
    }
}
