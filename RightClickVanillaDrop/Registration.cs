using System;
using HarmonyLib;
using Il2Cpp;
using ProbablyMouseTweaks.Core;
using UnityEngine;

namespace ProbablyMouseTweaks.RightClickVanillaDrop
{
    internal static class Registration
    {
        public static void Register()
        {
            RightClickVanillaDrop.Reset();
        }

        public static void Reset() => RightClickVanillaDrop.Reset();
    }

    // 事件触发：把游戏原生「按键按下」事件接到业务逻辑上。
    // InputActionManager 检测到按键时会调用 ItemMouseDragHandler.OnEventPress，
    // 我们在其 Postfix（原生逻辑执行完后）检测右键，触发快捷应用。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventPress))]
    internal static class RightClickPressHook
    {
        private static void Postfix()
        {
            // 仅在「左键拖拽中 + 右键刚按下」时触发
            if (!Input.GetMouseButton(0) || !Input.GetMouseButtonDown(1))
                return;
            RightClickVanillaDrop.TryApply();
        }
    }

    internal static class RightClickVanillaDrop
    {
        private static int _lastTriggerFrame = -1;

        internal static void Reset()
        {
            _lastTriggerFrame = -1;
        }

        // 事件入口：右键按下时执行（由 RightClickPressHook 调用）
        internal static void TryApply()
        {
            try
            {
                if (!Application.isFocused || _lastTriggerFrame == Time.frameCount)
                    return;

                _lastTriggerFrame = Time.frameCount;
                var drag = ItemMouseDragHandler.current;
                GameItemElement source = drag.currentItem;
                Vector3 mouse = Input.mousePosition;
                GameItem target = RenderHandler.RaycastElement<GameItem>(
                    new Vector2(mouse.x, mouse.y), source.fakeBackground);

                RightClickItemInteractionService service = new RightClickItemInteractionService(source, target);
                if (!service.IsValid())
                    return;

                UndoNativeFlip(source);
                bool oldLock = source.validateLock;
                source.validateLock = true;
                try
                {
                    service.ApplyOnRightClick();
                }
                finally
                {
                    source.validateLock = oldLock;
                }
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] input/target error: " + ex);
            }
        }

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
    }
}
