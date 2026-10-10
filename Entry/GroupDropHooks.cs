using HarmonyLib;
using Il2Cpp;

namespace ProbablyMouseTweaks.Entry
{
    // 批量操作路线的挂载点：拦截框选松手事件，交互改由我们自己执行（InteractionLayer）。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.OnEventRelease))]
    [HarmonyWrapSafe]
    internal static class GroupDropHook
    {
        private static bool Prefix() => Features.GroupDrop.SuppressNativeDrop();
    }
}
