using System;
using System.Reflection;
using HarmonyLib;

namespace JacksonPerks.Core
{
    internal static class ManualPatcher
    {
        private static HarmonyLib.Harmony _harmony;

        public static void SetHarmony(HarmonyLib.Harmony harmony)
        {
            _harmony = harmony;
        }

        public static bool TryPatch(Type hostClass, string methodName, string prefixMethod, string postfixMethod, Type patchHost = null)
        {
            try
            {
                if (_harmony == null)
                {
                    LogMsg.Out("ManualPatcher 未初始化 Harmony 实例");
                    return false;
                }

                MethodInfo original = AccessTools.Method(hostClass, methodName);
                if (original == null)
                {
                    LogMsg.Out("TryPatch 找不到方法: " + hostClass.Name + "." + methodName);
                    return false;
                }

                HarmonyMethod prefix = null;
                if (!string.IsNullOrEmpty(prefixMethod))
                {
                    Type host = patchHost ?? hostClass;
                    MethodInfo prefixInfo = AccessTools.Method(host, prefixMethod);
                    if (prefixInfo == null)
                    {
                        LogMsg.Out("TryPatch 找不到 Prefix 方法: " + host.Name + "." + prefixMethod);
                        return false;
                    }
                    prefix = new HarmonyMethod(prefixInfo);
                }

                HarmonyMethod postfix = null;
                if (!string.IsNullOrEmpty(postfixMethod))
                {
                    Type host = patchHost ?? hostClass;
                    MethodInfo postfixInfo = AccessTools.Method(host, postfixMethod);
                    if (postfixInfo == null)
                    {
                        LogMsg.Out("TryPatch 找不到 Postfix 方法: " + host.Name + "." + postfixMethod);
                        return false;
                    }
                    postfix = new HarmonyMethod(postfixInfo);
                }

                _harmony.Patch(original, prefix, postfix);
                LogMsg.Out("TryPatch 成功: " + hostClass.Name + "." + methodName
                    + (prefix != null ? " +Prefix:" + prefixMethod : "")
                    + (postfix != null ? " +Postfix:" + postfixMethod : ""));
                return true;
            }
            catch (Exception ex)
            {
                LogMsg.Out("TryPatch 异常: " + hostClass.Name + "." + methodName + " → " + ex.Message);
                return false;
            }
        }
    }
}
