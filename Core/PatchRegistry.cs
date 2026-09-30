using System;
using System.Collections.Generic;
using HarmonyLib;
using JacksonPerks.RightClickVanillaDrop;

namespace JacksonPerks.Core
{
    internal static class PatchRegistry
    {
        private static readonly List<Action> _registrations = new List<Action>();

        static PatchRegistry()
        {
            _registrations.Add(Registration.Register);
        }

        public static void ApplyAll(HarmonyLib.Harmony harmony)
        {
            ManualPatcher.SetHarmony(harmony);
            foreach (Action reg in _registrations)
            {
                try { reg(); }
                catch (Exception ex) { LogMsg.Out("切片注册异常: " + ex.Message); }
            }
        }
    }
}
