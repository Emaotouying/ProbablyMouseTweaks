using HarmonyLib;
using Il2Cpp;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线的挂载点：圈定框选松手流程
    //（Prefix 记录 / Postfix 收尾判断，均不拦断）。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), nameof(ItemMultiSelectHandler.OnEventRelease))]
    [HarmonyWrapSafe]
    internal static class GroupDropHook
    {
        private static void Prefix(bool __runOriginal) => GroupDrop.EnterDrop(__runOriginal);

        private static void Postfix(bool __runOriginal) => GroupDrop.ExitDrop(__runOriginal);
    }
}
