using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;
using ModSettings = ProbablyMouseTweaks.Core.ModSettings;

namespace ProbablyMouseTweaks.Features
{
    // 触发键路线：拖拽中按下触发键时，对光标下的目标施加交互；并处理原版右键翻转的抵消 / 放行。
    internal static class TriggerKeyApply
    {
        private static bool _started;      // 本轮按住是否已开始
        private static bool _flipUndone;   // 本轮是否已抵消过原版的翻转
        private static GameItemElement _dragged;   // 本轮的拖拽物品
        private static int _lastPressFrame = -1;   // 同帧去重（一次按下会收到多个 press 事件）
        private static bool _interacted;           // 本轮是否派发过交互（与指纹变化无关，翻转放行用）

        // 每帧调用（挂在 ItemMouseDragHandler.OnEventUpdate 上）：按住期间持续施加交互。
        internal static void OnFrame(GameItemElement currentItem, GameItem lastItem)
        {
            if (!IsTriggerHeld())
            {
                if (_started)
                    ReleaseHold();
                return;
            }

            if (currentItem == null)
                return;

            if (!_started)
                StartHold(currentItem);

            Apply(currentItem, lastItem);
        }

        // 按键按下时调用（挂在 ItemMouseDragHandler.OnEventPress 上）：抵消原版在按下时做的翻转。
        internal static void OnPress(GameItemElement currentItem)
        {
            if (!IsPressKeyHit())
                return;

            _lastPressFrame = Time.frameCount;

            if (currentItem == null)
                return;

            _flipUndone = true;
            Flip(currentItem);
        }

        // 手势结束时调用（挂在 ItemMouseDragHandler.OnEventRelease 上）：
        // 触发键还按着、拖拽还在进行时不算结束。
        // 注意：OnEventRelease 末尾会调 OnEventReset 把 currentItem 置空，
        //       所以这里用 StartHold 记下的 _dragged，不用注入的字段。
        internal static void Reset(ItemMouseDragHandler drag)
        {
            if (IsGestureAlive(drag))
                return;

            ReleaseHold();
        }

        // 结束本轮按住：没产生交互就把原版翻转放行，然后清理状态。
        private static void ReleaseHold()
        {
            if (ShouldReleaseFlip())
                Flip(_dragged);

            EndHold();
        }

        // 触发键是否刚刚按下：右键、界面未阻塞、本帧还未处理过。
        private static bool IsPressKeyHit() =>
            !UI.KeyBindPanel.IsBlockingInput
            && ModSettings.TriggerKey == KeyCode.Mouse1
            && _lastPressFrame != Time.frameCount
            && IsKeyDown(ModSettings.TriggerKey);

        // 手势是否还没结束：触发键仍按住、拖拽仍在进行。
        private static bool IsGestureAlive(ItemMouseDragHandler drag)
        {
            return IsTriggerHeld() && drag.IsDraggingItem;
        }

        // 本轮没派发过交互 → 应把原版翻转放行。
        private static bool ShouldReleaseFlip()
        {
            if (_dragged == null || !_flipUndone)
                return false;

            return !_interacted;
        }

        // 记下本轮按住的拖拽物品，并重置交互记录。
        private static void StartHold(GameItemElement item)
        {
            _started = true;
            _dragged = item;
            _interacted = false;
        }

        // 清理本轮状态（拖拽级的 `_dragChanged` 由 TriggerKeyHooks 在左键按下 / 松开时清理）。
        private static void EndHold()
        {
            _started = false;
            _dragged = null;
            _interacted = false;
            _flipUndone = false;

            ItemStateTracker.ClearFlags();
        }

        // 对 item 施加一次交互；目标取自光标下的 lastItem。
        private static void Apply(GameItem item, GameItem target)
        {
            if (target == null)
                return;

            bool applied = InteractionLayer.TryApply(item, target, out bool interacted);
            if (interacted)
                _interacted = true;
            // 顺序不能反：RefreshInnate 会把"真层开/假层关"写一遍，必须由 RefreshFakeReal 最后复位显隐。
            if (applied)
                RefreshInnate(item);          // 执行过有效 target 才重建 innate 水层
            RefreshFakeReal(item);            // 每帧重算虚拟贴图（本帧最后一次写 image.enabled）

            if (applied)
                TriggerKeyHooks.MarkDragChanged();
        }

        // 重算物品的虚拟贴图显示状态。
        private static void RefreshFakeReal(GameItem item)
        {
            GameItemElement element = item as GameItemElement;
            if (element == null || element.IsDestroyed())
                return;

            element.UpdateFakeReal(item.MaxNumRemove());
        }

        // 重建 innate 贴图层（水贴图的颜色 / 水量层等）。
        private static void RefreshInnate(GameItem item)
        {
            GameItemElement element = item as GameItemElement;
            if (element == null || element.IsDestroyed())
                return;

            element.HandleInnateModSprite();
        }

        // 复刻 ItemMouseDragHandler.FlipHeldItem() 的翻转分支（private）。
        // 两个调用点（OnPress / ReleaseHold）都已判过 item 非空。
        private static void Flip(GameItemElement item)
        {
            EmporiumOption option = EmporiumOption.Instance;
            if (option == null || option.swapDragRotateFlip)
                return;

            if (item.tempShape.orientation % 2 == 0)
                item.FlipX();
            else
                item.FlipY();
        }

        // 触发键当前是否按住；KeyCode.None 表示关闭该功能。
        private static bool IsTriggerHeld()
        {
            KeyCode key = ModSettings.TriggerKey;
            return key != KeyCode.None && IsKeyHeld(key);
        }

        // key 是否刚按下（鼠标键走 GetMouseButtonDown，键盘键走 GetKeyDown）。
        private static bool IsKeyDown(KeyCode key) =>
            key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6
                ? Input.GetMouseButtonDown(key - KeyCode.Mouse0)
                : Input.GetKeyDown(key);

        // key 是否按住（鼠标键走 GetMouseButton，键盘键走 GetKey）。
        private static bool IsKeyHeld(KeyCode key) =>
            key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6
                ? Input.GetMouseButton(key - KeyCode.Mouse0)
                : Input.GetKey(key);
    }
}
