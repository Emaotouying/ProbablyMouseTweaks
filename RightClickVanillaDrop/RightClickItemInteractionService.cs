using System;
using Il2Cpp;
using ProbablyMouseTweaks.Core;

namespace ProbablyMouseTweaks.RightClickVanillaDrop
{
    internal class RightClickItemInteractionService
    {
        private readonly ItemMouseDragHandler drag;
        private readonly ItemBehaviourManager manager;
        private readonly GameItemElement source;
        private readonly GameItem target;

        public RightClickItemInteractionService(GameItemElement source, GameItem target)
        {
            this.source = source;
            this.target = target;
            drag = ItemMouseDragHandler.current;
            manager = ItemBehaviourManager.current;
        }

        public bool IsValid()
        {
            if (drag == null || !drag.isActiveAndEnabled || !drag.IsDraggingItem ||
                manager == null || RenderHandler.current == null)
                return false;
            if (source == null || source.IsDestroyed())
                return false;
            if (source.validateLock || source.fakeBackground == null)
                return false;
            if (target == null || target.Pointer == source.Pointer)
                return false;
            return source.MayTarget(target) && source.CanTarget(target);
        }

        // 只负责「对象A × 对象B」的业务派发。
        // 视觉刷新已移至 Registration 的 RefreshDraggedVisual —— 它作用于拖拽元素（屏幕上那个），
        // 而不是这里的 source（机器场景下 source 是机器内部的容器，没有可见元素）。
        public void ApplyOnRightClick()
        {
            try
            {
                manager.Target(source, target);
                source.Target(target);
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] ApplyOnRightClick error: " + source + " -> " + target + " " + ex);
            }
        }
    }
}