using HarmonyLib;
using ProbablyMouseTweaks.Targeting;

namespace ProbablyMouseTweaks.Features
{
    // 松手路线的挂载点：
    //   · `EndDrag`         —— 圈定松手流程（Prefix 记录 / Postfix 判断，不拦断）
    //   · `GameItem.Target` —— 观测原版有没有执行有效 target；触发键已交互过的松手则拦截（防重复）
    internal static class DropApplyHooks
    {
        internal static void Enter(bool runOriginal, GameItemElement current, GameItem last)
        {
            SkipDraggedValidateHook.InEndDrag = true;
            DropApply.EnterDrop(runOriginal, current, last);
        }

        internal static void Exit(bool runOriginal)
        {
            SkipDraggedValidateHook.InEndDrag = false;
            DropApply.ExitDrop(runOriginal);
        }

        internal static bool OnTarget() => DropApply.SuppressTarget();
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    internal static class EndDragHook
    {
        private static void Prefix(bool __runOriginal, GameItemElement ___currentItem, GameItem ___lastItem)
            => DropApplyHooks.Enter(__runOriginal, ___currentItem, ___lastItem);

        private static void Postfix(bool __runOriginal) => DropApplyHooks.Exit(__runOriginal);
    }

    // 观测原版对 (source, target) 的调用；触发键已交互过的松手则拦截（防重复）。
    // 设最后执行 —— 若有其他 mod 也补丁此函数，让他们先跑，把拦截的影响面压到最小。
    [HarmonyPatch(typeof(GameItem), "Target")]
    [HarmonyPriority(Priority.Last)]
    internal static class GameItemTargetHook
    {
        private static bool Prefix(GameItem __instance, GameItem targetItem)
        {
            DropApply.ObserveNativeTarget(__instance, targetItem);
            GroupDrop.ObserveNativeTarget(__instance, targetItem);
            return !DropApplyHooks.OnTarget();
        }
    }
}
