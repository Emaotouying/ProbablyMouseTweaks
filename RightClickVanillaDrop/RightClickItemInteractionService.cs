using Il2Cpp;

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
        // 视觉刷新在 Registration 的 RefreshDraggedVisual（作用于拖拽元素，而非这里的 source）。
        // 这里不做异常兜底 —— 失败由调用方（TryApply）统一捕获上报，避免层层吞异常掩盖真实错误。
        public void ApplyOnRightClick()
        {
            manager.Target(source, target);
            source.Target(target);
        }
    }
}