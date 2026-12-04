using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线：不拦断原版流程（OnEventRelease），只在流程结束后检查"原版有没有执行过有效 target" ——
    //   没执行 → 执行我们的交互（InteractionLayer.Apply：正向 / 逆向 / 拆机器）；
    //   执行了 → 采用原版的结果（放进与交互都由原版完成）。
    // 被其它 mod 拦断时（runOriginal = false）全程让位，不做任何事。
    // 不涉及 flag 标记（批量操作按次执行，不需要防重复）。
    internal static class GroupDrop
    {
        private static InteractionLayer.PairLists _pair;
        private static readonly System.Collections.Generic.HashSet<GameItem> SourceSet = new System.Collections.Generic.HashSet<GameItem>();
        private static ItemSnapshot _before;      // 松手流程开始时这批物品的状态快照
        private static bool _nativeCalled;  // 原版有没有对这批物品执行过有效 target

        // 松手流程开始（挂在 OnEventRelease 的 Prefix）：记录框选物品 / 目标 / 状态快照。
        // 框选列表 / 悬停目标由 Harmony 从 handler 的私有字段注入（selectedItems / hoverItem）。
        // runOriginal 为 false 表示原方法已被其它补丁拦断 —— 不跟踪（让位）。
        internal static void EnterDrop(
            bool runOriginal,
            bool hasSelection,
            System.Collections.Generic.List<GameItemElement> selected,
            GameItem hover)
        {
            if (!runOriginal || !Input.GetMouseButtonUp(0))
                return;

            if (!hasSelection || hover == null)
                return;

            var pair = InteractionLayer.PairLists.Rent();
            for (int i = 0; i < selected.Count; i++)
            {
                var item = selected[i];
                if (item != null && !item.IsDestroyed())
                    pair.Sources.Add(item);
            }
            if (pair.Sources.Count == 0)
            {
                pair.Dispose();
                return;
            }

            pair.Targets.Add(hover);
            _pair = pair;
            SourceSet.Clear();
            _before = ItemSnapshot.Capture(pair.Sources);
            _nativeCalled = false;
        }

        // 观测原版对这批物品的调用（挂在 GameItem.Target 的 Prefix，纯读）。
        // 空水瓶 / 满水容器这一下必然倒不出东西，不计入有效 target。
        internal static void ObserveNativeTarget(GameItem source, GameItem target)
        {
            if (_pair == null || _nativeCalled || target != _pair.Targets[0])
                return;

            // 常见的第一个目标无需建索引。批量无效倒液或乱序回调复用同一份成员表。
            if (_pair.Sources[0] != source)
            {
                if (SourceSet.Count == 0)
                    foreach (GameItem item in _pair.Sources)
                        SourceSet.Add(item);
                if (!SourceSet.Contains(source))
                    return;
            }

            _nativeCalled = !ItemInteraction.IsIneffectivePour(source, target);
        }

        // 松手流程结束（挂在 OnEventRelease 的 Postfix）：原版没执行过有效 target、且这批物品状态没变时才执行我们的交互。
        // runOriginal 为 false（被其它补丁拦断）→ 让位，什么都不做。
        internal static void ExitDrop(bool runOriginal)
        {
            if (_pair == null)
                return;

            using var pair = _pair;
            _pair = null;
            SourceSet.Clear();
            using (var before = _before)
            {
                _before = null;
                if (!runOriginal || _nativeCalled || before.HasChanged(pair.Sources))
                    return;
            }

            InteractionLayer.Apply(pair.Sources, pair.Targets, out _);
        }
    }
}
