using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 松手路线：不拦断原版流程（EndDrag），只在流程结束后检查"原版有没有产生变化" ——
    //   没变化 → 执行我们的交互（InteractionLayer.TryApply）；
    //   有变化 → 采用原版的结果（包含"放进生效"的互斥）。
    // 被其它 mod 拦断时（runOriginal = false）全程让位，不做任何事。
    // 例外：拖拽中触发键已有效交互过（DragChanged）→ 拦截原版这一步 target（防重复）。
    internal static class DropApply
    {
        private static bool _active;       // 本次松手是否在跟踪中（EndDrag 执行期间）
        private static GameItem _source;   // 拖拽物
        private static GameItem _target;   // 光标下的目标
        private static long[] _before;     // 松手流程开始时的指纹

        // 松手流程开始（挂在 EndDrag 的 Prefix）：记录拖拽物 / 目标 / 指纹。
        // runOriginal 为 false 表示原方法已被其它补丁拦断 —— 不跟踪（让位）。
        internal static void EnterDrop(bool runOriginal)
        {
            if (!runOriginal)
                return;

            if (!Input.GetMouseButtonUp(0))
            {
                // 非左键松手的结束（界面重置等）→ 本轮拖拽作废，清掉交互记录。
                TriggerKeyHooks.ClearDragChanged();
                return;
            }

            GameItem source = SourceProvider.ResolveDrag();
            GameItem target = CurrentTarget();
            if (source == null || target == null || source.Pointer == target.Pointer)
                return;

            _active = true;
            _source = source;
            _target = target;
            _before = ItemStateTracker.Fingerprints(source);
        }

        // 松手流程结束（挂在 EndDrag 的 Postfix）：原版没产生变化时才执行我们的交互。
        // runOriginal 为 false（被其它补丁拦断）→ 让位，什么都不做。
        internal static void ExitDrop(bool runOriginal)
        {
            if (!_active)
                return;

            _active = false;

            if (!runOriginal)
                return;

            // 本轮拖拽中用触发键交互过 → 松手不再重复作用。
            if (TriggerKeyHooks.DragChanged)
                return;

            // 原版流程已经产生了变化 → 采用原版的结果。
            if (ItemStateTracker.IsChanged(_before, ItemStateTracker.Fingerprints(_source)))
                return;

            InteractionLayer.TryApply(_source, _target, out _);
        }

        // 松手流程中、且本轮拖拽用触发键交互过（DragChanged）时，拦截原版这一步 target（防重复）。
        // 返回 true 表示应拦截；其余情况一律放行。
        internal static bool SuppressTarget() =>
            _active && TriggerKeyHooks.DragChanged;

        // 光标下的目标（由游戏每帧算好）。
        private static GameItem CurrentTarget()
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            return drag == null ? null : drag.lastItem;
        }
    }
}
