using System;
using Il2Cpp;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品的表现层刷新。
    //
    // 我们走 `manager.Target(...)` 业务直调，**绕过了游戏自身的表现层刷新** ——
    // 于是物品的数据已经变了、贴图却还是旧的（例如酿好的酒倒空后仍显示酒瓶贴图）。
    //
    // 采用「**标记脏 → 帧末统一刷**」的方式，而不是让调用方各自刷新：
    //   · 派发处只管 MarkDirty（O(1)，且调用方不需要知道刷新的存在）
    //   · 帧末 Flush 一次，按对象去重 → 复杂度 N+M（不是逐对的 N×M）
    //   · 帧末统一刷还能保证贴图反映的是**最终**状态，不会读到中间态
    // 这样"调用方忘记刷新"这类 bug 从结构上就不可能发生。
    internal static class ItemVisuals
    {
        // 待刷新的物品（按底层指针去重，同时保存引用供帧末使用）。
        private static readonly System.Collections.Generic.HashSet<IntPtr> _dirty =
            new System.Collections.Generic.HashSet<IntPtr>();
        private static readonly System.Collections.Generic.List<GameItem> _dirtyItems =
            new System.Collections.Generic.List<GameItem>();

        // 标记某个物品的表现层已过期。派发处调用，O(1)。
        internal static void MarkDirty(GameItem item)
        {
            if (item == null)
                return;
            if (_dirty.Add(item.Pointer))
                _dirtyItems.Add(item);
        }

        // 刷新**正被拖拽**元素的手持数量显示。
        //
        // ⚠️ 这里**必须立即执行**，不能像贴图同步那样延到帧末 ——
        //    它会改 `drag.maxRemove` / `drag.currentRemove`（**游戏的拖拽状态**），
        //    延后到帧末执行会干扰正在进行的拖拽（实测：按住触发键后物体直接归位）。
        internal static void RefreshDragged(GameItemElement dragged)
        {
            if (dragged == null || dragged.IsDestroyed())
                return;

            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            if (drag == null || !drag.IsDraggingItem)
                return;

            drag.maxRemove = dragged.MaxNumRemove();
            drag.currentRemove = Math.Max(0, Math.Min(drag.currentRemove, drag.maxRemove));
            dragged.UpdateFakeReal(drag.currentRemove);
        }

        // 帧末统一刷新。
        internal static void Flush()
        {
            for (int i = 0; i < _dirtyItems.Count; i++)
                Refresh(_dirtyItems[i]);

            _dirty.Clear();
            _dirtyItems.Clear();
        }

        // 立即刷新一个物品。该物品是机器时，连它内部的物品一起刷。
        internal static void Refresh(GameItem item)
        {
            RefreshSingle(item);

            if (item == null || !MachineItemProvider.IsMachine(item))
                return;

            System.Collections.Generic.List<GameItem> inner =
                MachineItemProvider.GetContainedItems(item);
            for (int i = 0; i < inner.Count; i++)
                RefreshSingle(inner[i]);
        }

        // 「数据 → 贴图」同步。任何元素都可以安全调用。
        private static void RefreshSingle(GameItem item)
        {
            GameItemElement element = item.TryCast<GameItemElement>();
            if (element == null || element.IsDestroyed())
                return;

            element.ValidatePartialSprite();
            element.HandleInnateModSprite();
            SpriteAnimationHelper.SyncSpriteAnimation(element);
        }
    }
}
