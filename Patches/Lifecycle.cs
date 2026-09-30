using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;

namespace JacksonPerks.Patches
{
    [HarmonyPatch(typeof(InputActionManager), "Update")]
    internal static class Lifecycle
    {
        private static readonly List<Action> _frameChecks = new List<Action>();

        public static void AddFrameCheck(Action check)
        {
            if (check != null && !_frameChecks.Contains(check))
                _frameChecks.Add(check);
        }

        private static void Postfix()
        {
            foreach (Action check in _frameChecks)
            {
                try { check(); }
                catch { }
            }
        }

        public static void FrameUpdate()
        {
            foreach (Action check in _frameChecks)
            {
                try { check(); }
                catch { }
            }
        }
    }
}
