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
        private static bool _active;        // 本次框选松手是否在跟踪中（OnEventRelease 执行期间）
        private static System.Collections.Generic.List<GameItem> _sources;   // 框选的物品
        private static GameItem _target;    // 悬停的目标
        private static long[] _before;      // 松手流程开始时这批物品的指纹
        private static bool _nativeCalled;  // 原版有没有对这批物品执行过有效 target

        // 松手流程开始（挂在 OnEventRelease 的 Prefix）：记录框选物品 / 目标 / 指纹。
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

            if (!hasSelection)
                return;

            System.Collections.Generic.List<GameItem> sources = SourceProvider.ResolveGroup(selected);
            if (sources == null || hover == null)
                return;

            _active = true;
            _sources = sources;
            _target = hover;
            _before = ItemStateTracker.Fingerprints(sources);
            _nativeCalled = false;
        }

        // 观测原版对这批物品的调用（挂在 GameItem.Target 的 Prefix，纯读）。
        // 空水瓶 / 满水容器这一下必然倒不出东西，不计入有效 target。
        internal static void ObserveNativeTarget(GameItem source, GameItem target)
        {
            if (!_active || target != _target)
                return;

            for (int i = 0; i < _sources.Count; i++)
            {
                if (_sources[i] != source)
                    continue;

                if (ItemInteraction.IsIneffectivePour(source, target))
                    return;

                _nativeCalled = true;
                return;
            }
        }

        // 松手流程结束（挂在 OnEventRelease 的 Postfix）：原版没执行过有效 target、且这批物品状态没变时才执行我们的交互。
        // runOriginal 为 false（被其它补丁拦断）→ 让位，什么都不做。
        internal static void ExitDrop(bool runOriginal)
        {
            if (!_active)
                return;

            _active = false;

            if (!runOriginal)
                return;

            // 原版已经执行过有效 target → 采用原版的结果。
            if (_nativeCalled)
                return;

            // 这批物品的状态已经变了（原版或其它 mod 做了事）→ 采用既成结果。
            if (ItemStateTracker.IsChanged(_before, ItemStateTracker.Fingerprints(_sources)))
                return;

            InteractionLayer.Apply(
                _sources,
                new System.Collections.Generic.List<GameItem> { _target },
                out _);
        }
    }
}
