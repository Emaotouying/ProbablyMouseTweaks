using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线：不拦断原版流程（OnEventRelease），只在流程结束后检查"原版有没有产生变化" ——
    //   没变化 → 执行我们的交互（InteractionLayer.Apply：正向 / 逆向 / 拆机器）；
    //   有变化 → 采用原版的结果（放进与交互都由原版完成）。
    // 被其它 mod 拦断时（runOriginal = false）全程让位，不做任何事。
    // 不涉及 flag 标记（批量操作按次执行，不需要防重复）。
    internal static class GroupDrop
    {
        private static bool _active;       // 本次框选松手是否在跟踪中（OnEventRelease 执行期间）
        private static System.Collections.Generic.List<GameItem> _sources;   // 框选的物品
        private static GameItem _target;   // 悬停的目标
        private static string _before;     // 松手流程开始时的指纹（全部物品）

        // 松手流程开始（挂在 OnEventRelease 的 Prefix）：记录框选物品 / 目标 / 指纹。
        // runOriginal 为 false 表示原方法已被其它补丁拦断 —— 不跟踪（让位）。
        internal static void EnterDrop(bool runOriginal)
        {
            if (!runOriginal || !Input.GetMouseButtonUp(0))
                return;

            System.Collections.Generic.List<GameItem> sources = SourceProvider.ResolveGroup();
            GameItem target = CurrentTarget();
            if (sources == null || target == null)
                return;

            _active = true;
            _sources = sources;
            _target = target;
            _before = Fingerprints(sources);
        }

        // 松手流程结束（挂在 OnEventRelease 的 Postfix）：原版没产生变化时才执行我们的交互。
        // runOriginal 为 false（被其它补丁拦断）→ 让位，什么都不做。
        internal static void ExitDrop(bool runOriginal)
        {
            if (!_active)
                return;

            _active = false;

            if (!runOriginal)
                return;

            // 原版流程已经产生了变化 → 采用原版的结果。
            if (Fingerprints(_sources) != _before)
                return;

            InteractionLayer.Apply(
                _sources,
                new System.Collections.Generic.List<GameItem> { _target });
        }

        // 全部物品的指纹（拼接成一个字符串）。
        private static string Fingerprints(System.Collections.Generic.List<GameItem> items)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < items.Count; i++)
                sb.Append(ItemStateTracker.Fingerprint(items[i])).Append(';');
            return sb.ToString();
        }

        // 悬停的目标物品（由游戏在拖拽期间更新）。
        private static GameItem CurrentTarget()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            return handler == null ? null : handler.hoverItem;
        }
    }
}
