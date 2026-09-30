using System;
using System.Reflection;
using UnityEngine;
using JacksonPerks.Core;
using JacksonPerks.Patches;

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

        private static Type _tDrag = null;
        private static PropertyInfo _pCurrent = null;
        private static PropertyInfo _pIsDraggingItem = null;
        private static MethodInfo _mEndDrag = null;
        private static MethodInfo _mStartDrag0 = null;
        private static bool _typesResolved = false;

        private static int _ourStartDragAttemptsLeft = 0;

        private static bool Ensure()
        {
            if (_typesResolved) return _tDrag != null;
            _typesResolved = true;
            try
            {
                _tDrag = Type.GetType("Il2Cpp.ItemMouseDragHandler, Assembly-CSharp");
                if (_tDrag == null) _tDrag = Type.GetType("ItemMouseDragHandler, Assembly-CSharp");
                if (_tDrag == null) return false;
                _pCurrent = _tDrag.GetProperty("current", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                _pIsDraggingItem = _tDrag.GetProperty("IsDraggingItem");
                _mEndDrag = _tDrag.GetMethod("EndDrag", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, CallingConventions.HasThis, Type.EmptyTypes, null);
                _mStartDrag0 = _tDrag.GetMethod("StartDrag", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, CallingConventions.HasThis, Type.EmptyTypes, null);
                Console.WriteLine("[VC-DROP] Ensure OK: EndDrag=" + (_mEndDrag != null) + " StartDrag0=" + (_mStartDrag0 != null));
                return _tDrag != null && _pCurrent != null && _pIsDraggingItem != null && _mEndDrag != null && _mStartDrag0 != null;
            }
            catch (Exception ex) { Console.WriteLine("[VC-DROP] Ensure ERR: " + ex.Message); return false; }
        }

        internal static void OnFrameCheck()
        {
            try
            {
                if (!Ensure()) return;

                int curFrame = Time.frameCount;

                if (_ourStartDragAttemptsLeft > 0)
                {
                    try
                    {
                        object drag = _pCurrent.GetValue(null, null);
                        if (drag != null)
                        {
                            bool isNow = (bool)_pIsDraggingItem.GetValue(drag, null);
                            if (isNow)
                            {
                                Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 已经在拖拽中，停止重试");
                                _ourStartDragAttemptsLeft = 0;
                            }
                            else
                            {
                                Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 手动StartDrag()");
                                _mStartDrag0.Invoke(drag, null);
                                bool after = (bool)_pIsDraggingItem.GetValue(drag, null);
                                Console.WriteLine("[VC-DROP] 重试 " + _ourStartDragAttemptsLeft + "#: 后IsDragging=" + after);
                                if (after) _ourStartDragAttemptsLeft = 0;
                            }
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

                object curDrag = _pCurrent.GetValue(null, null);
                if (curDrag == null) return;
                if (!(bool)_pIsDraggingItem.GetValue(curDrag, null)) return;

                Console.WriteLine("[VC-DROP] 左键按住+右键按下+正在拖物品 (f=" + curFrame + ")");
                try
                {
                    _ourStartDragAttemptsLeft = 3;
                    _mEndDrag.Invoke(curDrag, null);
                    Console.WriteLine("[VC-DROP]   调EndDrag()完成，接下来3帧自动重试StartDrag");
                }
                catch (Exception ex) { Console.WriteLine("[VC-DROP] EndDrag ERR: " + ex.Message); }
            }
            catch (Exception ex) { Console.WriteLine("[VC-DROP] OnFrameCheck ERR: " + ex.Message); }
        }
    }
}
