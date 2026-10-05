using System;
using HarmonyLib;
using Il2Cpp;
using Il2CppSystem.Collections.Generic;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品之间交互的通用工具。
    //
    // 对外能力：
    //   1) CanApply     —— 一对物品能否交互
    //   2) Apply        —— 单对派发（严格对齐游戏原生顺序）
    //   3) ApplyPair    —— 单对派发 + 加锁
    //   4) ApplyLists   —— 列表版：两个列表整体判断要不要反转
    //   5) Fingerprint  —— 物品状态指纹（判断"有没有产生变化"的依据）
    //   6) 反应标记由 ReactionTracker 负责（该对象是否刚被作用过）
    //   7) RaycastTarget—— 光标下的目标物品
    //
    // 只做判断与派发：不涉及界面、不涉及拖拽状态、不关心调用方是谁。
    internal static class ItemInteraction
    {
        // ⚠️ 本文件 using 了 Il2CppSystem.Collections.Generic，
        //    自己 new 集合时必须写全名 System.Collections.Generic.*，
        //    否则会被解析成 IL2CPP 版本 —— 它对多数类型组合没有 AOT 代码，
        //    静态构造会直接抛异常，导致整个类不可用（实测：物品完全拖不动）。

        // 我们自己正在派发时置位。
        // 拦截钩子据此放行，避免拦到自己的调用。
        internal static bool IsOurDispatch { get; private set; }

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
        //
        // ⚠️ 这里**不做**「是否在撤销刚做过那次」的检查 —— Apply 是所有派发的公共出口，
        //    包括我们自己的右键路径；在这里拦会把右键功能本身也挡掉（实测：右键完全失效）。
        //    该检查只放在两处「处理之前」：
        //      ① 拦截钩子（挡住游戏自身的 Target 调用）
        //      ② DropReversal（挡住松手反转与补派发）
        internal static void Apply(GameItem source, GameItem target)
        {
            if (!CanApply(source, target))
                return;

            ItemBehaviourManager manager = ItemBehaviourManager.current;
            if (manager == null)
                return;

            // 派发前记指纹，用来判断这次到底有没有真的产生变化。
            string sourceBefore = Fingerprint(source);
            string targetBefore = Fingerprint(target);

            IsOurDispatch = true;
            try
            {
                manager.Target(source, target);

                if (!IsAlive(source) || !IsAlive(target))
                    return;
                if (!CanApply(source, target))
                    return;

                source.Target(target);
            }
            finally
            {
                IsOurDispatch = false;
            }

            // 只有**指纹真的变了**才算"真的反应了"，才标记。
            // 光看 CanApply 不够 —— 实测「空瓶 → 水容器」的 CanApply 也是 true，
            // 但空瓶倒不出东西，什么都没发生，这种空操作不该被标记。
            if (Fingerprint(source) != sourceBefore)
                ReactionTracker.Mark(source);
            if (Fingerprint(target) != targetBefore)
                ReactionTracker.Mark(target);

            // 交互可能销毁/改变了物品，但直调绕过了游戏自身的高亮刷新，
            // 会留下"可操作对象"的蓝色背景格 —— 这里补一次刷新。
            RefreshHighlights();
        }

        // 单对派发 + 加锁。
        //
        // ⚠️ 必须同时锁住「源」与「拖拽元素」—— 这是「闪回」的根因修复：
        //   原版里 source 恒等于拖拽元素，validateLock 天然保护了拖拽元素，派发中它不会被重新布局；
        //   机器场景下 source 是机器内部的容器，拖拽元素失去保护，游戏便会在派发过程中
        //   把它重排回原槽位，随后由拖拽缓动慢慢滑回 —— 即"闪回"。
        internal static void ApplyPair(GameItemElement source, GameItem target, GameItemElement dragged)
        {
            if (!CanApply(source, target))
                return;

            bool oldSourceLock = source.validateLock;
            bool oldDragLock = dragged != null && dragged.validateLock;

            source.validateLock = true;
            if (dragged != null)
                dragged.validateLock = true;
            try
            {
                Apply(source, target);
            }
            finally
            {
                source.validateLock = oldSourceLock;
                if (dragged != null)
                    dragged.validateLock = oldDragLock;
            }
        }

        // 列表版交互：对两个列表整体判断是否需要反转。
        //
        // ① 先按 sources × targets **正向**派发；
        // ② 若整体**没有产生任何变化**，交换两个列表再派发一次（**反向**）。
        //
        // ⚠️ 判断依据是**指纹对比**，不是 CanApply ——
        //    实测「空瓶 → 水容器」的 CanApply 也是 true，但空瓶倒不出东西，正向实际无事发生。
        //    只有看执行结果才知道真实情况。
        internal static void ApplyLists(
            System.Collections.Generic.List<GameItemElement> sources,
            System.Collections.Generic.List<GameItem> targets,
            GameItemElement dragged)
        {
            if (sources == null || targets == null)
                return;
            if (sources.Count == 0 || targets.Count == 0)
                return;

            var before = Snapshot(sources, targets);

            ApplyPairs(sources, targets, dragged);
            if (HasChanged(sources, targets, before))
                return;

            ApplyPairsReversed(targets, sources, dragged);
        }

        // 物品状态指纹：身份 + 存活 + 标识 + **所属库存** + 全部标签及其值。
        //
        // ⚠️ 必须含「所属库存」：像「机器里的电池与外部电池互换位置」这种交互，
        //    交换前后是**同样两个对象**、标签也没变，只有所在库存变了 ——
        //    不含位置就会误判为"没变化"，进而触发反转把交换又换回去
        //    （表现为：交换音效响了，但电池没换）。
        //
        // 标签字典无序，故按键名排序后拼接，保证同一状态得到同一字符串。
        internal static string Fingerprint(GameItem item)
        {
            if (item == null)
                return "null";

            var sb = new System.Text.StringBuilder();
            sb.Append(item.Pointer).Append('|');

            GameItemElement element = item.TryCast<GameItemElement>();
            sb.Append(element != null && element.IsDestroyed() ? "dead" : "alive").Append('|');
            sb.Append(item.identifier).Append('|');

            GameInventory parent = item.parentInventory;
            sb.Append(parent == null ? "noinv" : parent.Pointer.ToString()).Append('|');

            TagSystem state = item.state;
            Il2CppSystem.Collections.Generic.Dictionary<string, TagState> tags =
                state == null ? null : state.dict;
            if (tags == null)
                return sb.ToString();

            var keys = new System.Collections.Generic.List<string>();
            foreach (var pair in tags)
                keys.Add(pair.Key);
            keys.Sort();

            for (int i = 0; i < keys.Count; i++)
            {
                TagState tag = tags[keys[i]];
                sb.Append(keys[i]).Append(':');
                if (tag == null)
                    sb.Append('?');
                else
                    sb.Append(tag.valueEnabled ? '1' : '0')
                      .Append(',').Append(tag.valueInt)
                      .Append(',').Append(tag.valueFloat)
                      .Append(',').Append(tag.valueBool ? '1' : '0');
                sb.Append(';');
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 内部

        // 指纹快照：前半段是 sources，后半段是 targets。
        private static System.Collections.Generic.List<string> Snapshot(
            System.Collections.Generic.List<GameItemElement> sources,
            System.Collections.Generic.List<GameItem> targets)
        {
            var before = new System.Collections.Generic.List<string>(sources.Count + targets.Count);
            for (int i = 0; i < sources.Count; i++)
                before.Add(Fingerprint(sources[i]));
            for (int j = 0; j < targets.Count; j++)
                before.Add(Fingerprint(targets[j]));
            return before;
        }

        private static bool HasChanged(
            System.Collections.Generic.List<GameItemElement> sources,
            System.Collections.Generic.List<GameItem> targets,
            System.Collections.Generic.List<string> before)
        {
            int k = 0;
            for (int i = 0; i < sources.Count; i++, k++)
            {
                if (Fingerprint(sources[i]) != before[k])
                    return true;
            }
            for (int j = 0; j < targets.Count; j++, k++)
            {
                if (Fingerprint(targets[j]) != before[k])
                    return true;
            }
            return false;
        }

        private static void ApplyPairs(
            System.Collections.Generic.List<GameItemElement> sources,
            System.Collections.Generic.List<GameItem> targets,
            GameItemElement dragged)
        {
            for (int i = 0; i < sources.Count; i++)
            {
                for (int j = 0; j < targets.Count; j++)
                    ApplyPair(sources[i], targets[j], dragged);
            }
        }

        // 反向：把 targets 当作源。GameItem 需转成 GameItemElement 才能加锁，转不了就跳过。
        private static void ApplyPairsReversed(
            System.Collections.Generic.List<GameItem> targets,
            System.Collections.Generic.List<GameItemElement> sources,
            GameItemElement dragged)
        {
            for (int t = 0; t < targets.Count; t++)
            {
                GameItemElement element = targets[t].TryCast<GameItemElement>();
                if (element == null)
                    continue;

                for (int s = 0; s < sources.Count; s++)
                    ApplyPair(element, sources[s], dragged);
            }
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

        // IsDestroyed() 定义在 GameItemElement 上，GameItem 基类没有，故转一下再判断。
        // 非元素类型无法判断存活，视为存活。
        private static bool IsAlive(GameItem item)
        {
            GameItemElement element = item.TryCast<GameItemElement>();
            return element == null || !element.IsDestroyed();
        }
    }
}
