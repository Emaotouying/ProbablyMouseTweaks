using System;
using Il2Cpp;
using ProbablyMouseTweaks.Core;
using UnityEngine;

namespace ProbablyMouseTweaks.RightClickVanillaDrop
{
    internal static class Registration
    {
        internal const string BuildId = "quick-apply-native-20260930-2";

        public static void Register()
        {
            RightClickVanillaDrop.Reset();
            LogMsg.Out("[QUICK-APPLY] " + BuildId + " (typed APIs, no Harmony)");
        }

        public static void LateUpdate() => RightClickVanillaDrop.OnFrameCheck();
        public static void Reset() => RightClickVanillaDrop.Reset();
    }

    internal static class RightClickVanillaDrop
    {
        private static int _lastTriggerFrame = -1;
        private static GameItemElement _observedSource;
        private static int _observeUntilFrame = -1;

        internal static void Reset()
        {
            _lastTriggerFrame = -1;
            _observedSource = null;
            _observeUntilFrame = -1;
        }

        internal static void OnFrameCheck()
        {
            try
            {
                ObserveDrag();
                if (!Application.isFocused || !Input.GetMouseButton(0) ||
                    !Input.GetMouseButtonDown(1) || _lastTriggerFrame == Time.frameCount)
                    return;

                _lastTriggerFrame = Time.frameCount;
                var drag = ItemMouseDragHandler.current;
                var manager = ItemBehaviourManager.current;
                if (drag == null || !drag.isActiveAndEnabled || !drag.IsDraggingItem ||
                    manager == null || RenderHandler.current == null)
                    return;

                // The displayed item IS the GameItem; it has no nested Item property.
                GameItemElement source = drag.currentItem;
                if (!IsLive(source) || source.validateLock || source.fakeBackground == null)
                    return;

                // Same raycast and ignored node as native Drag(), refreshed on this click.
                Vector3 mouse = Input.mousePosition;
                GameItem target = RenderHandler.RaycastElement<GameItem>(
                    new Vector2(mouse.x, mouse.y), source.fakeBackground);
                if (target == null || target.Pointer == source.Pointer)
                    return;

                GameItemElement targetElement = target.TryCast<GameItemElement>();
                if (targetElement != null && !IsLive(targetElement))
                    return;

                Apply(drag, manager, source, target, targetElement);
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] input/target error: " + ex);
            }
        }

        private static void Apply(ItemMouseDragHandler drag, ItemBehaviourManager manager,
            GameItemElement source, GameItem target, GameItemElement targetElement)
        {
            string pair = source.identifier + "#" + source.uniqueId +
                " -> " + target.identifier + "#" + target.uniqueId;
            try
            {
                // Native EndDrag checks the item-wide rules, NOT manager.MayTarget.
                if (!source.MayTarget(target) || !source.CanTarget(target))
                {
                    LogMsg.Out("[QUICK-APPLY] rejected: " + pair);
                    return;
                }
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] validation error: " + pair + " " + ex);
                return;
            }

            LogMsg.Out("[QUICK-APPLY] begin f=" + Time.frameCount + " " + pair);
            UndoNativeFlip(source);
            bool oldLock = source.validateLock;
            source.validateLock = true;
            try
            {
                // Preserve the native two-stage business dispatch, without its drag teardown.
                manager.Target(source, target);
                if (IsLive(source) && (targetElement == null || IsLive(targetElement)) &&
                    source.MayTarget(target) && source.CanTarget(target))
                    source.Target(target);

                if (IsLive(targetElement))
                    targetElement.Validate();
            }
            catch (Exception ex)
            {
                // An action may have partly succeeded. Never swap or retry it.
                LogMsg.Out("[QUICK-APPLY] action error (not retried): " + pair + " " + ex);
            }
            finally
            {
                source.validateLock = oldLock;
            }

            try
            {
                if (!IsLive(source))
                {
                    // Native OnEventUpdate handles a destroyed drag source.
                    LogMsg.Out("[QUICK-APPLY] source consumed: " + pair);
                    return;
                }

                // ValidateSelect resets fakeMiddle. Refresh only sprites and picked-up counts.
                source.ValidatePartialSprite();
                source.HandleInnateModSprite();
                SpriteAnimationHelper.SyncSpriteAnimation(source);
                if (drag.IsDraggingItem && drag.currentItem != null &&
                    drag.currentItem.Pointer == source.Pointer)
                {
                    drag.maxRemove = source.MaxNumRemove();
                    drag.currentRemove = Math.Max(0, Math.Min(drag.currentRemove, drag.maxRemove));
                    source.UpdateFakeReal(drag.currentRemove);
                    _observedSource = source;
                    _observeUntilFrame = Time.frameCount + 10;
                    ObserveDrag();
                }
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] visual refresh error: " + pair + " " + ex);
            }
        }

        // The native right-click handler mirrors the held item earlier in the same
        // frame (ItemMouseDragHandler.OnEventPress -> FlipX/FlipY). When we run our own
        // apply action instead, cancel that mirror so the item stays un-flipped.
        // FlipX/FlipY are involutions: calling the same one again restores the state.
        // The axis is stable across flips: FlipX leaves tempShape.orientation alone,
        // FlipY adds 2 (mod 4), so orientation bit 0 still tells which one fired.
        private static void UndoNativeFlip(GameItemElement source)
        {
            var opt = EmporiumOption.Instance;
            if (opt == null || opt.swapDragRotateFlip)
                return; // rotate mode: right-click rotates, nothing to un-flip.
            if (!IsLive(source) || source.tempShape == null)
                return;

            if ((source.tempShape.orientation & 1) != 0)
                source.FlipY();
            else
                source.FlipX();
        }

        private static bool IsLive(GameItemElement item) =>
            item != null && !item.IsDestroyed();

        private static void ObserveDrag()
        {
            if (_observedSource == null)
                return;

            if (Time.frameCount > _observeUntilFrame || !Input.GetMouseButton(0) ||
                !IsLive(_observedSource))
            {
                _observedSource = null;
                return;
            }

            var drag = ItemMouseDragHandler.current;
            var middle = _observedSource.fakeMiddle;
            if (drag == null || middle == null)
            {
                _observedSource = null;
                return;
            }

            var rect = middle.rectTransform;
            var parent = rect.parent;
            bool same = drag.currentItem != null &&
                drag.currentItem.Pointer == _observedSource.Pointer;
            LogMsg.Out("[QUICK-APPLY] trace f=" + Time.frameCount +
                " id=" + _observedSource.uniqueId + " dragging=" + drag.IsDraggingItem +
                " same=" + same + " node=" + middle.GetInstanceID() +
                " parent=" + (parent != null ? parent.GetInstanceID() : 0) +
                " world=" + rect.position + " active=" + middle.gameObject.activeInHierarchy);
        }
    }
}
