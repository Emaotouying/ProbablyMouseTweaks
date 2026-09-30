using System;
using UnityEngine;
using JacksonPerks.Core;
using JacksonPerks.Patches;
using Il2Cpp;

namespace JacksonPerks.RightClickVanillaDrop
{
    internal static class Registration
    {
        public static void Register()
        {
            Lifecycle.AddFrameCheck(RightClickVanillaDrop.OnFrameCheck);
        }
    }

    internal static class RightClickVanillaDrop
    {
        private static bool _lastRightWasDown = false;
        private static int _ourStartDragAttemptsLeft = 0;

        internal static void OnFrameCheck()
        {
            try
            {
                ItemMouseDragHandler drag = ItemMouseDragHandler.current;
                if (drag == null) return;

                int curFrame = Time.frameCount;

                if (_ourStartDragAttemptsLeft > 0)
                {
                    try
                    {
                        bool isNow = drag.IsDraggingItem;
                        if (isNow)
                        {
                            Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 已经在拖拽中，停止重试");
                            _ourStartDragAttemptsLeft = 0;
                        }
                        else
                        {
                            Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 手动StartDrag()");
                            drag.StartDrag();
                            bool after = drag.IsDraggingItem;
                            Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 后IsDragging=" + after);
                            if (after) _ourStartDragAttemptsLeft = 0;
                        }
                    }
                    catch (Exception ex) { Console.WriteLine("[VC-DROP] 重试手动StartDrag ERR: " + ex.Message); }
                    if (_ourStartDragAttemptsLeft > 0) _ourStartDragAttemptsLeft--;
                }

                bool leftDown = Input.GetMouseButton(0);
                bool rightNow = Input.GetMouseButton(1);
                bool rightJust = rightNow && !_lastRightWasDown;
                _lastRightWasDown = rightNow;
                if (!rightJust || !leftDown) return;

                if (!drag.IsDraggingItem) return;

                Console.WriteLine("[VC-DROP] 左键按住+右键按下+正在拖物品 (f=" + curFrame + ")");
                try
                {
                    _ourStartDragAttemptsLeft = 3;
                    drag.EndDrag();
                    Console.WriteLine("[VC-DROP]   调EndDrag()完成，接下来3帧自动重试StartDrag");
                }
                catch (Exception ex) { Console.WriteLine("[VC-DROP] EndDrag ERR: " + ex.Message); }
            }
            catch (Exception ex) { Console.WriteLine("[VC-DROP] OnFrameCheck ERR: " + ex.Message); }
        }
    }
}
