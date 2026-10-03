using System;
using HarmonyLib;
using Il2Cpp;
using Il2CppSystem.Collections.Generic;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品之间交互的通用工具。
    //
    // 职责：
    //   1) CanApply  —— 判断一对物品能否交互
    //   2) Apply     —— 执行交互（严格对齐游戏原生顺序）
    //   3) TryApplyReversed —— 正向不可行时，把 A/B 换位再执行同一套逻辑
    //   4) CanProceedWithAll —— 批量探测：列表里是否存在能被 tool 作用的对象
    //
    // 只做判断与派发：不涉及界面、不涉及拖拽状态、不关心调用方是谁。
    //
    // ⚠️ 游戏本体没有提供批量判断函数（ItemBehaviourManager 只有单对单的
    //    MayTarget/CanTarget，无 List 重载），故 CanProceedWithAll 自行遍历。
    internal static class ItemInteraction
    {
        // 光标下的目标物品，忽略拖拽中的那个（避免射线打到自己）。
        internal static GameItem RaycastTarget(GameItemElement ignore)
        {
            Vector3 mouse = Input.mousePosition;
            return RenderHandler.RaycastElement<GameItem>(
                new Vector2(mouse.x, mouse.y), ignore == null ? null : ignore.fakeBackground);
        }

        // 一对物品能否交互。判据与游戏原生拖放一致。
        internal static bool CanApply(GameItem source, GameItem target) =>
            source != null && target != null &&
            source.MayTarget(target) && source.CanTarget(target);

        // 执行交互。顺序严格对齐游戏原生（反汇编 RVA 0x7ba518 已确认）：
        //   MayTarget → CanTarget → manager.Target(s,t) → MayTarget → CanTarget → source.Target(t)
        //
        // ⚠️ 两阶段之间必须重新校验：manager.Target 可能消耗掉源物品、把容器填满、
        //    或转换物品类型，此时原版会跳过阶段2；不校验就会对已失效的对象再操作一次
        //    —— 轻则重复生效（水量变多、电量变负），重则访问已销毁的 IL2CPP 对象而崩溃。
        internal static void Apply(GameItem source, GameItem target)
        {
            if (!CanApply(source, target))
                return;

            ItemBehaviourManager manager = ItemBehaviourManager.current;
            if (manager == null)
                return;

            manager.Target(source, target);

            if (!IsAlive(source) || !IsAlive(target))
                return;
            if (!CanApply(source, target))
                return;

            source.Target(target);

            // 交互可能销毁/改变了物品，但直调绕过了游戏自身的高亮刷新，
            // 会留下"可操作对象"的蓝色背景格 —— 这里补一次刷新。
            RefreshHighlights();
        }

        // 刷新「可操作对象」高亮。
        //
        // ItemSelectHandler.RefreshHighlights 是 private，故用 Harmony 的 AccessTools 取方法再调用。
        // 失败时静默跳过：这只是表现层修补，不应影响交互本身。
        private static readonly System.Reflection.MethodInfo RefreshHighlightsMethod =
            AccessTools.Method(typeof(ItemSelectHandler), "RefreshHighlights");

        private static void RefreshHighlights()
        {
            try
            {
                ItemSelectHandler handler = ItemSelectHandler.current;
                if (handler == null || RefreshHighlightsMethod == null)
                    return;

                GameItem equipped = handler.GetEquippedItem();
                if (equipped == null)
                    return;

                RefreshHighlightsMethod.Invoke(handler, new object[] { equipped });
            }
            catch (Exception)
            {
                // 表现层修补，失败不影响功能
            }
        }

        // 反向交互：把 A/B 换位后执行同一套逻辑。
        //
        // 用途：原版只允许「拖水容器到空瓶上松手」，反向（拖空瓶到水容器上）不生效；
        //       这里补上反向，使两个方向都能完成同一件事。
        //
        // 返回是否真的执行了反向交互：
        //   正向可行 → 返回 false，不插手，交回原逻辑；
        //   正向不可行但反向可行 → 执行反向并返回 true；
        //   两个方向都不可行 → 返回 false，什么都不做。
        internal static bool TryApplyReversed(GameItem source, GameItem target)
        {
            if (CanApply(source, target))
                return false;
            if (!CanApply(target, source))
                return false;

            Apply(target, source);
            return true;
        }

        // 批量探测：列表里是否存在**任意一个**能被 tool 作用的对象。
        //
        // 存在则返回 false —— 表示本次列表对象不应继续后续逻辑。
        // 典型用途：反向逻辑落地前先探测批量拖拽里是否存在「能被空瓶作用的水容器」，
        //           若有则放弃反向，避免批量场景下的误操作。
        //
        // 参数用 IReadOnlyList<GameItem> 而非具体 List<T>：
        //   它是协变的，调用方传 List<GameItemElement> 可直接接收，无需转换。
        internal static bool CanProceedWithAll(System.Collections.Generic.IReadOnlyList<GameItem> items,
            GameItem tool)
        {
            if (items == null || tool == null)
                return true;

            for (int i = 0; i < items.Count; i++)
            {
                if (CanApply(tool, items[i]))
                    return false;
            }
            return true;
        }

        // IsDestroyed() 定义在 GameItemElement 上，GameItem 基类没有，故转一下再判断。
        // 非元素类型无法判断存活，视为存活。
        private static bool IsAlive(GameItem item)
        {
            GameItemElement element = item.TryCast<GameItemElement>();
            return element == null || !element.IsDestroyed();
        }
    }
}
