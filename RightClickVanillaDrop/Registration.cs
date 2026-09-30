using System;
using System.Reflection;
using Il2Cpp;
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
        private static bool _typesResolved = false;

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
                _mEndDrag = _tDrag.GetMethod("EndDrag", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Console.WriteLine("[VC-DROP] Ensure OK: EndDrag=" + (_mEndDrag != null));
                return _tDrag != null && _pCurrent != null && _pIsDraggingItem != null && _mEndDrag != null;
            }
            catch (Exception ex) { Console.WriteLine("[VC-DROP] Ensure ERR: " + ex.Message); return false; }
        }

        internal static void OnFrameCheck()
        {
            try
            {
                if (!Ensure()) return;

                bool leftDown = Input.GetMouseButton(0);
                bool rightNow = Input.GetMouseButton(1);
                bool rightJust = rightNow && !_lastRightWasDown;
                _lastRightWasDown = rightNow;
                if (!rightJust || !leftDown) return;

                object drag = _pCurrent.GetValue(null, null);
                if (drag == null) return;
                if (!(bool)_pIsDraggingItem.GetValue(drag, null)) return;

                Console.WriteLine("[VC-DROP] 左键按住+右键按下+正在拖物品，触发EndDrag()");
                try { _mEndDrag.Invoke(drag, null); }
                catch (Exception ex) { Console.WriteLine("[VC-DROP] EndDrag ERR: " + ex.Message); }
            }
            catch (Exception ex) { Console.WriteLine("[VC-DROP] OnFrameCheck ERR: " + ex.Message); }
        }
    }
}
