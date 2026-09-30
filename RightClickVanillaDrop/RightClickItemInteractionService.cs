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

            try
            {
                source.ValidatePartialSprite();
                source.HandleInnateModSprite();
                SpriteAnimationHelper.SyncSpriteAnimation(source);
                if (drag.IsDraggingItem && drag.currentItem != null &&
                    drag.currentItem.Pointer == source.Pointer)
                {
                    drag.maxRemove = source.MaxNumRemove();
                    drag.currentRemove = Math.Max(0, Math.Min(drag.currentRemove, drag.maxRemove));
                    source.UpdateFakeReal(drag.currentRemove);
                }
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] visual refresh error: " + source + " " + ex);
            }
        }
    }
}