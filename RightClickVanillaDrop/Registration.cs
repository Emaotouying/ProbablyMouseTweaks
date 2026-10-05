using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Machine;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.RightClickVanillaDrop
{
    internal static class Registration
    {
        public static void Reset()
        {
            RightClickVanillaDrop.Reset();
            DropReversal.Reset();
            ToolBrush.Reset();
        }
    }

    // 触发键钩子：把游戏原生「按键按下」事件接到右键快捷应用上。
    //
    // ⚠️ 这条路径只对**游戏自己监听的按键**有效：InputActionManager 只会为
    //    ItemMouseDragHandler.keyListeners 里列出的按键调用 OnEventPress。
    //    鼠标键在列表里（拖拽需要），任意键盘键不在 —— 因此键盘触发键走 Core.OnLateUpdate 的轮询。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.OnEventPress))]
    internal static class RightClickPressHook
    {
        private static void Postfix() => RightClickVanillaDrop.Poll();
    }

    // 拦截**游戏自身**的交互派发。
    //
    // 场景：空瓶右键水源装上水后松手，游戏会再执行一次「瓶子 → 水源」把水倒回去 ——
    // 这一步走的是游戏自己的逻辑，我们的「刚反应过」标记拦不到，只能在这里拦。
    //
    // 用 Prefix 返回 false 跳过原方法：**只拦这一次交互，不影响物品放置**
    // （这也是选这里而不是 EndDrag 的原因 —— 跳过 EndDrag 物品就不会被放下了）。
    [HarmonyPatch(typeof(ItemBehaviourManager), nameof(ItemBehaviourManager.Target))]
    internal static class BlockVanillaTargetHook
    {
        private static bool Prefix(GameItem source, GameItem target)
        {
            if (ItemInteraction.IsOurDispatch)
                return true;   // 我们自己派的，放行

            // 只拦"正好把刚做过那一步反过来"的调用 —— 语义精确，不会误伤无关交互。
            return !ReactionTracker.WasDeep(source) && !ReactionTracker.WasDeep(target);
        }
    }

    // 拦第二阶段的 `GameItem.Target`。
    //
    // 原生派发是两阶段：manager.Target(s,t) → source.Target(t)。
    // 实测只拦 manager.Target 不够 —— 日志显示它确实被拦住了（源刚反应过=True），
    // 但水仍被倒回去，说明**第二阶段自己也能完成交互**。
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.Target))]
    internal static class BlockVanillaItemTargetHook
    {
        private static bool Prefix(GameItem __instance, GameItem targetItem)
        {
            if (ItemInteraction.IsOurDispatch)
                return true;

            return !ReactionTracker.WasDeep(__instance) && !ReactionTracker.WasDeep(targetItem);
        }
    }

    // 拖拽开始的钩子：清空「刚反应过」的标记。
    //
    // 标记只在**同一次拖拽内**有意义 —— 新拖拽开始时旧标记必须作废，
    // 否则会挡住本应发生的反转（例如上一轮右键过的对象，这一轮拖东西上去就该能反转）。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.StartDrag))]
    internal static class SingleDragStartHook
    {
        private static void Prefix() => ReactionTracker.Clear();
    }

    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.StartGroupDrag))]
    internal static class GroupDragStartHook
    {
        private static void Prefix() => ReactionTracker.Clear();
    }

    // 单个物品拖拽的「松手」钩子。EndDrag 是单个拖拽实际执行"放下"的地方。
    [HarmonyPatch(typeof(ItemMouseDragHandler), nameof(ItemMouseDragHandler.EndDrag))]
    internal static class SingleDragDropHook
    {
        // Prefix：游戏自身交互还没执行 → 捕获物品并记录状态指纹
        private static void Prefix() => DropReversal.CaptureSingleDrag();

        // Postfix：游戏自身交互已执行完 → 对比指纹决定是否反转
        private static void Postfix() => DropReversal.ReverseIfNothingHappened();
    }

    // 框选群组拖拽的「松手」钩子。EndGroupDrag 是群组拖拽实际执行"放下"的地方。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.EndGroupDrag))]
    internal static class GroupDragDropHook
    {
        private static void Prefix() => DropReversal.CaptureMultiSelect();

        private static void Postfix() => DropReversal.ReverseIfNothingHappened();
    }

    // 右键快捷应用：拖拽中按下触发键，直接完成原本需要松手放下的交互。
    internal static class RightClickVanillaDrop
    {
        private static int _lastTriggerFrame = -1;

        // 电池（电源物品）的判定标签。
        //
        // 实测（2026-10-01）：能量电池 identifier=energy_credit、itemTypes=ENERGY_CELL，
        // 标签含 power_source_item / ENERGY_CELL / power_source_item_energy 等。
        // 这里取 **power_source_item** —— 它是通用的"这是个电源物品"类别标记，
        // 可覆盖所有电池类型；ENERGY_CELL 只是其中一种。
        private const string PowerSourceTag = "power_source_item";

        private static bool IsBattery(GameItem item) =>
            item != null && item.IsTag(PowerSourceTag);

        private static void RemoveBatteries<T>(List<T> items) where T : GameItem
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (IsBattery(items[i]))
                    items.RemoveAt(i);
            }
        }

        internal static void Reset() => _lastTriggerFrame = -1;

        // 轮询入口：供 Core.OnLateUpdate 调用。
        //
        // 为什么需要它：游戏只会为 ItemMouseDragHandler.keyListeners 里列出的按键
        // 派发 OnEventPress，任意键盘键不在其中 —— 只靠那个 Postfix 的话，键盘触发键永远不生效。
        // TryApply 内部有同帧去重，因此与 Postfix 两条路径不会重复执行。
        internal static void Poll()
        {
            if (UI.KeyBindPanel.IsBlockingInput)
                return;
            if (!Input.GetMouseButton(0) || !IsTriggerPressed())
                return;
            TryApply();
        }

        // 触发键本帧是否刚按下。
        // 鼠标键走 GetMouseButtonDown、键盘键走 GetKeyDown —— 不依赖 GetKeyDown 对
        // KeyCode.MouseX 的支持，行为更确定。KeyCode.None 表示关闭该功能。
        internal static bool IsTriggerPressed()
        {
            KeyCode key = ModConfig.TriggerKey;
            if (key == KeyCode.None)
                return false;

            if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6)
                return Input.GetMouseButtonDown(key - KeyCode.Mouse0);

            return Input.GetKeyDown(key);
        }

        // 事件入口：触发键按下时执行（由 RightClickPressHook 与 Poll 调用）
        internal static void TryApply()
        {
            try
            {
                if (!Application.isFocused || _lastTriggerFrame == Time.frameCount)
                    return;

                _lastTriggerFrame = Time.frameCount;

                ItemMouseDragHandler drag = ItemMouseDragHandler.current;
                if (!IsDragReady(drag))
                    return;

                // 拖拽对象与右键对象都以「列表」形式流转：
                // 普通情况各只有一个元素；拖到机器时会把机器内部的物品一并纳入，
                // 因此流程里不需要任何分支判断。
                List<GameItemElement> sources = ResolveSources(drag);
                List<GameItem> targets = ResolveTargets(sources);

                // 特判：「拖拽对象」与「右键对象」都是机器时，把电池从两边列表中排除。
                //
                // 原因：电池之间互相生效会触发 bug。原生流程换电池前会先过
                //       PowerHelper.MayBatterySwap 校验（private static，无法调用），
                //       而我们走的是 manager.Target(...) 业务直调，绕过了那道闸门。
                //       因此这里直接从源头排除电池，避免该交互发生；
                //       即便将来仍出现问题，也不应退化成"互换电池"这种兜底。
                GameItem dragged = sources.Count > 0 ? sources[0] : null;
                GameItem hit = targets.Count > 0 ? targets[0] : null;
                if (MachineItemProvider.IsMachine(dragged) && MachineItemProvider.IsMachine(hit))
                {
                    RemoveBatteries(sources);
                    RemoveBatteries(targets);
                }

                ApplyAll(sources, targets);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[QUICK-APPLY] 输入/目标异常: " + ex);
            }
        }

        // 拖拽状态是否满足触发条件。全局前提，整轮只需判一次。
        private static bool IsDragReady(ItemMouseDragHandler drag) =>
            drag != null && drag.currentItem != null &&
            drag.isActiveAndEnabled && drag.IsDraggingItem &&
            ItemBehaviourManager.current != null && RenderHandler.current != null;

        // 源物品是否可用于交互。建源列表时逐个过滤。
        private static bool IsUsableSource(GameItemElement item) =>
            item != null && !item.IsDestroyed() &&
            !item.validateLock && item.fakeBackground != null;

        // 一对「源 × 目标」是否可执行。
        // 同指针（自己对自己）在这里挡掉，其余判据交给 ItemInteraction。
        private static bool CanApplyPair(GameItem source, GameItem target) =>
            target != null && target.Pointer != source.Pointer &&
            ItemInteraction.CanApply(source, target);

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
            if (!IsUsableSource(dragged))
                return sources;

            sources.Add(dragged);

            if (!MachineItemProvider.IsMachine(dragged))
                return sources;

            System.Collections.Generic.List<GameItem> inner =
                MachineItemProvider.GetContainedItems(dragged);

            for (int i = 0; i < inner.Count; i++)
            {
                // 交互只接受 GameItemElement，转换失败时留痕，避免机器右键静默无反应。
                GameItemElement element = inner[i].TryCast<GameItemElement>();
                if (element == null)
                {
                    MelonLogger.Msg("[QUICK-APPLY] 机器内部物品不是 GameItemElement，已跳过: "
                        + inner[i].identifier);
                    continue;
                }
                if (IsUsableSource(element))
                    sources.Add(element);
            }

            return sources;
        }

        // 右键对象列表。与 ResolveSources 对称：命中的是机器时，把机器自身与内部物品一并作为候选。
        // 目标列表是 List<GameItem>，内部物品可直接放入，无需类型转换。
        private static List<GameItem> ResolveTargets(List<GameItemElement> sources)
        {
            var targets = new List<GameItem>();

            GameItem hit = ItemInteraction.RaycastTarget(sources.Count > 0 ? sources[0] : null);
            if (hit == null)
                return targets;

            targets.Add(hit);

            if (!MachineItemProvider.IsMachine(hit))
                return targets;

            targets.AddRange(MachineItemProvider.GetContainedItems(hit));
            return targets;
        }

        // 是否存在至少一对可执行的「源 × 目标」—— 正向或反向任一可行都算。
        private static bool HasValidPair(List<GameItemElement> sources, List<GameItem> targets)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                for (int j = 0; j < targets.Count; j++)
                {
                    if (CanApplyPair(sources[i], targets[j]))
                        return true;
                    if (CanApplyPair(targets[j], sources[i]))
                        return true;   // 反向可行也算
                }
            }
            return false;
        }

        // 源列表 × 目标列表，逐对执行。
        private static void ApplyAll(List<GameItemElement> sources, List<GameItem> targets)
        {
            GameItemElement dragged = sources.Count > 0 ? sources[0] : null;

            // 取消原生右键对拖拽元素造成的镜像。
            //
            // ⚠️ 仅当触发键是鼠标右键时才需要：只有右键才会让原生处理器镜像物品，
            //    键盘触发时原生没动过，若照样 Flip 反而会把物品镜像掉。
            // 另两个约束：作用于拖拽元素本身（不是各个 source）；且只执行一次
            //    （FlipX/FlipY 是对合操作，两次会抵消回镜像态）。
            if (ModConfig.TriggerKey == KeyCode.Mouse1 && HasValidPair(sources, targets))
                UndoNativeFlip(dragged);

            // 列表版派发：正向 × 反向的判断、以及「刚反应过」的标记都在工具类里完成。
            ItemInteraction.ApplyLists(sources, targets, dragged);

            if (dragged != null)
                RefreshDraggedVisual(dragged);
        }

        // 松手时的正向补派发：把给定的物品作用于**目标的内部物品**。
        //
        // 为什么需要：原版松手只会把物品作用于光标下的那一个目标，
        // **不会**作用于机器的内部物品 —— 于是「拖有水的瓶子到机器上松手」不会有任何效果。
        // 这里复用右键路径的 ApplyPair，把机器内部的物品也作为作用对象。
        //
        // ⚠️ 只补「物品 → 机器内部」这一段：物品 → 机器自身 由原版自己处理，
        //    再补一次会重复生效。
        internal static void ApplyToMachineContents(List<GameItemElement> items, GameItem target)
        {
            if (items == null || items.Count == 0 || target == null)
                return;
            if (!MachineItemProvider.IsMachine(target))
                return;

            List<GameItem> inner = MachineItemProvider.GetContainedItems(target);
            for (int i = 0; i < items.Count; i++)
            {
                for (int j = 0; j < inner.Count; j++)
                    ItemInteraction.ApplyPair(items[i], inner[j], items[0]);
            }
        }

        // 单个「源 × 目标」的完整处理：校验 → 派发 → 视觉刷新。
        // 刷新拖拽元素（屏幕上显示的那个）的贴图与手持数量显示。
        private static void RefreshDraggedVisual(GameItemElement dragged)
        {
            if (!IsLive(dragged))
                return;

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
