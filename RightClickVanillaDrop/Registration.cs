using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Machine;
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

                ItemMouseDragHandler drag = ItemMouseDragHandler.current;
                if (drag == null || drag.currentItem == null)
                    return;

                // 拖拽对象与右键对象都以「列表」形式流转：
                // 普通情况各只有一个元素；拖到机器时会把机器内部的物品一并纳入，
                // 因此流程里不需要任何分支判断。
                List<GameItemElement> sources = ResolveSources(drag);
                List<GameItem> targets = ResolveTargets(sources);

                ApplyAll(sources, targets);
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] input/target error: " + ex);
            }
        }

        // 拖拽对象列表。
        //
        // 普通情况：只有拖拽中的那一个物品。
        // 拖的是机器：机器自身 + 它内部的物品，全部作为候选源。
        //   —— 机器自身要保留，因为机器本身也可能有交互。
        //   —— 内部物品一并加入后，ApplyAll 会自动逐对尝试。
        private static List<GameItemElement> ResolveSources(ItemMouseDragHandler drag)
        {
            var sources = new List<GameItemElement>();

            GameItemElement dragged = drag.currentItem;
            if (dragged == null)
                return sources;

            sources.Add(dragged);

            if (!MachineItemProvider.IsMachine(dragged))
                return sources;

            System.Collections.Generic.List<GameItem> inner =
                MachineItemProvider.GetContainedItems(dragged);

            for (int i = 0; i < inner.Count; i++)
            {
                // 交互服务只接受 GameItemElement，转换失败时留痕，避免机器右键静默无反应。
                GameItemElement element = inner[i].TryCast<GameItemElement>();
                if (element == null)
                {
                    LogMsg.Out("[QUICK-APPLY] 机器内部物品不是 GameItemElement，已跳过: "
                        + inner[i].identifier);
                    continue;
                }
                sources.Add(element);
            }

            return sources;
        }

        // 右键对象列表。与 ResolveSources 对称：命中的是机器时，把机器自身与内部物品一并作为候选。
        // 目标列表是 List<GameItem>，内部物品可直接放入，无需类型转换。
        private static List<GameItem> ResolveTargets(List<GameItemElement> sources)
        {
            var targets = new List<GameItem>();

            Vector3 mouse = Input.mousePosition;
            TreeNodeRender ignore = sources.Count > 0 ? sources[0].fakeBackground : null;
            GameItem hit = RenderHandler.RaycastElement<GameItem>(
                new Vector2(mouse.x, mouse.y), ignore);

            if (hit == null)
                return targets;

            targets.Add(hit);

            if (!MachineItemProvider.IsMachine(hit))
                return targets;

            targets.AddRange(MachineItemProvider.GetContainedItems(hit));
            return targets;
        }

        // 源列表 × 目标列表，逐对执行。
        private static void ApplyAll(List<GameItemElement> sources, List<GameItem> targets)
        {
            GameItemElement dragged = sources.Count > 0 ? sources[0] : null;

            // 取消原生右键对拖拽元素造成的镜像。
            // 原版 source 恒等于拖拽元素，取消动作天然落在它身上；机器场景下 source 是内部容器，
            // 必须显式作用于拖拽元素。仅当确实会接管交互时才执行（与原版 IsValid 之后的时机一致）。
            if (HasValidPair(sources, targets))
                UndoNativeFlip(dragged);

            for (int i = 0; i < sources.Count; i++)
            {
                for (int j = 0; j < targets.Count; j++)
                    ApplyPair(dragged, sources[i], targets[j]);
            }
        }

        // 单个「源 × 目标」的完整处理：校验 → 记录位置 → 派发 → 写回位置 → 视觉刷新。
        private static void ApplyPair(GameItemElement dragged, GameItemElement source, GameItem target)
        {
            RightClickItemInteractionService service =
                new RightClickItemInteractionService(source, target);
            if (!service.IsValid())
                return;

            // 游戏在派发过程中会把拖拽元素重新布局回原槽位（固定世界坐标），
            // 必须当场写回，否则元素会闪现回槽位、再由拖拽缓动慢慢滑回光标位置（即"闪回"）。
            // 节点与父级全程不变（无销毁重建），因此直接写 Transform 是安全的。
            Vector3 before = GetMiddlePosition(dragged);
            Apply(service, source);
            SetMiddlePosition(dragged, before);

            RefreshDraggedVisual(dragged);
        }

        // 是否存在至少一对可执行的「源 × 目标」。
        private static bool HasValidPair(List<GameItemElement> sources, List<GameItem> targets)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                for (int j = 0; j < targets.Count; j++)
                {
                    if (new RightClickItemInteractionService(sources[i], targets[j]).IsValid())
                        return true;
                }
            }
            return false;
        }

        // 加锁 → 交给业务服务派发 → 解锁。
        private static void Apply(RightClickItemInteractionService service, GameItemElement source)
        {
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

        // 刷新拖拽元素（屏幕上显示的那个）的贴图与手持数量显示。
        private static void RefreshDraggedVisual(GameItemElement dragged)
        {
            if (!IsLive(dragged))
                return;

            try
            {
                dragged.ValidatePartialSprite();
                dragged.HandleInnateModSprite();
                SpriteAnimationHelper.SyncSpriteAnimation(dragged);

                ItemMouseDragHandler drag = ItemMouseDragHandler.current;
                if (drag != null && drag.IsDraggingItem)
                {
                    drag.maxRemove = dragged.MaxNumRemove();
                    drag.currentRemove = Math.Max(0, Math.Min(drag.currentRemove, drag.maxRemove));
                    dragged.UpdateFakeReal(drag.currentRemove);
                }
            }
            catch (Exception ex)
            {
                LogMsg.Out("[QUICK-APPLY] visual refresh error: " + dragged + " " + ex);
            }
        }

        // 读取/写回拖拽元素视觉节点的世界坐标。
        private static Vector3 GetMiddlePosition(GameItemElement element)
        {
            if (element == null)
                return Vector3.zero;
            TreeNodeRender middle = element.fakeMiddle;
            return middle == null ? Vector3.zero : middle.rectTransform.position;
        }

        private static void SetMiddlePosition(GameItemElement element, Vector3 position)
        {
            if (element == null)
                return;
            TreeNodeRender middle = element.fakeMiddle;
            if (middle != null)
                middle.rectTransform.position = position;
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
