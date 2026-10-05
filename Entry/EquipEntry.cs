using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using ProbablyMouseTweaks.Features;

namespace ProbablyMouseTweaks.Entry
{
    // 装备入口。
    //
    // 与 DragEntry 同理：**判断当前是否处于装备状态，并驱动对应路线** ——
    //   已装备 → 工具刷（按住左键移动，工具连续作用于扫过的物品）
    // 未装备 → 什么都不做
    //
    // 状态判断与逐帧驱动都在 ToolBrush.Tick 内部（它检查 ItemSelectHandler.IsEquipped）；
    // 这里只负责挂钩子。
    internal static class EquipEntry
    {
        // 记录游戏自身派发过的目标，供工具刷去重（避免同一个物品被处理两次）。
        [HarmonyPatch(typeof(ItemBehaviourManager), nameof(ItemBehaviourManager.Target))]
        internal static class TargetHook
        {
            private static void Prefix(GameItem target) => ToolBrush.NoteGameTarget(target);
        }
    }
}
