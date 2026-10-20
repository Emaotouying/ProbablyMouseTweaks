using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 装备工具路线：装备工具时按住左键，对光标下的目标逐个施加交互。
    internal static class EquipBrush
    {
        private static bool _started;   // 本轮左键按住是否已开始

        // 每帧调用（挂在 ItemSelectHandler.OnEventUpdate 上）。
        internal static void OnFrame()
        {
            if (!IsBrushHeld())
            {
                if (_started)
                    Reset();
                return;
            }

            GameItem tool = SourceProvider.ResolveEquipped();
            if (tool == null)
                return;

            _started = true;

            GameItem target = CurrentTarget();
            if (target == null)
                return;

            InteractionLayer.TryApply(tool, target, out _);
        }

        // 左键按下时调用（挂在 ItemSelectHandler.OnEventPress 的 Prefix）：
        // 拦截原生的"使用一次工具"，改由按住期间逐帧处理。
        // 没装备工具、或按的不是左键（如右键 = 取消装备）时放行，交回游戏。
        internal static bool SuppressNativePress()
        {
            if (SourceProvider.ResolveEquipped() == null)
                return true;

            return !Input.GetMouseButtonDown(0);
        }

        // 左键是否按住。
        private static bool IsBrushHeld() => Input.GetMouseButton(0);

        // 光标下的目标（由游戏每帧算好）。
        private static GameItem CurrentTarget()
        {
            ItemSelectHandler handler = ItemSelectHandler.current;
            return handler == null ? null : handler.lastItem;
        }

        // 本轮结束时清理 flag。
        private static void Reset()
        {
            _started = false;
            ItemStateTracker.ClearFlags();
        }
    }
}
