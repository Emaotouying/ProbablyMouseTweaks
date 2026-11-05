using HarmonyLib;

namespace ProbablyMouseTweaks.Features
{
    // 批量操作路线的挂载点：圈定框选松手流程
    //（Prefix 记录 / Postfix 收尾判断，均不拦断）。
    [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventRelease")]
    internal static class GroupDropHook
    {
        private static void Prefix(
            bool __runOriginal,
            ItemMultiSelectHandler __instance,
            System.Collections.Generic.List<GameItemElement> ___selectedItems,
            GameItem ___hoverItem)
            => GroupDrop.EnterDrop(__runOriginal, __instance.HasSelection, ___selectedItems, ___hoverItem);

        private static void Postfix(bool __runOriginal) => GroupDrop.ExitDrop(__runOriginal);
    }
}
