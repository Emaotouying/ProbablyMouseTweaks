using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    // 工具刷：按住左键不放并移动时，让已装备的工具连续作用于光标扫过的物品。
    //
    // 原版行为：左键点击一个物品 → 工具作用于它。
    // 本功能：按住左键移动 → 光标扫过的每个物品都被作用一次。
    //
    // ⚠️ 必须有「本次按住已处理」的记录：
    //    否则移回刚处理过的物品（例如刚被切死的老鼠）会再处理一次，
    //    导致老鼠尸体被二次切割变成肉块。
    internal static class ToolBrush
    {
        // 本次按住期间已处理过的物品（按底层指针去重）。
        private static readonly HashSet<IntPtr> _done = new HashSet<IntPtr>();

        // 我们自己派发时置位，避免把自己的调用当成"用户点击"。
        private static bool _applying;

        // 上一帧左键是否已按下。用于识别"按下的那一帧"。
        private static bool _wasHeld;

        internal static void Reset()
        {
            _done.Clear();
            _applying = false;
            _wasHeld = false;
        }

        // 由 ItemBehaviourManager.Target 的 Prefix 调用：
        // 把游戏自己处理的物品也记入已处理，避免我们随后再处理它一次。
        internal static void NoteGameTarget(GameItem target)
        {
            if (_applying || target == null)
                return;   // 我们自己派发的，不算用户操作

            _done.Add(target.Pointer);
        }

        // 每帧轮询：按住左键移动时，对光标下尚未处理的物品执行同样的操作。
        internal static void Tick()
        {
            if (!Input.GetMouseButton(0))
            {
                Reset();   // 松手 → 本次结束，下次按住重新计数
                return;
            }

            if (UI.KeyBindPanel.IsBlockingInput)
                return;

            // 按下的那一帧不处理：游戏自己会对光标下的物品执行一次，
            // 而它的 Target 调用可能晚于本方法，flag 来不及记 —— 这里直接替它记上。
            if (!_wasHeld)
            {
                _wasHeld = true;
                GameItem atPress = ItemInteraction.RaycastTarget(null);
                if (atPress != null)
                    _done.Add(atPress.Pointer);
                return;
            }

            // 工具直接取当前装备的那个，无需等待用户先点一次。
            ItemSelectHandler select = ItemSelectHandler.current;
            if (select == null || !select.IsEquipped)
                return;

            GameItem tool = select.GetEquippedItem();
            if (tool == null)
                return;

            GameItem hovered = ItemInteraction.RaycastTarget(null);
            if (hovered == null || hovered.Pointer == tool.Pointer)
                return;
            if (!_done.Add(hovered.Pointer))
                return;   // 本次按住已经处理过它

            ApplyTo(tool, hovered);
        }

        private static void ApplyTo(GameItem tool, GameItem target)
        {
            _applying = true;
            try
            {
                ItemInteraction.Apply(tool, target);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[TOOL-BRUSH] 派发异常: " + ex);
            }
            finally
            {
                _applying = false;
            }
        }

        // 游戏自身的 Target 调用入口（挂在 ItemBehaviourManager.Target 的 Prefix）。
        [HarmonyPatch(typeof(ItemBehaviourManager), nameof(ItemBehaviourManager.Target))]
        internal static class TargetHook
        {
            private static void Prefix(GameItem target) => NoteGameTarget(target);
        }
    }
}
