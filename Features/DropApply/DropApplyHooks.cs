using HarmonyLib;
using Il2Cpp;
using ProbablyMouseTweaks.Targeting;

namespace ProbablyMouseTweaks.Features
{
    // 松手路线的挂载点：
    //   · `EndDrag`         —— 圈定松手流程（Prefix 记录指纹 / Postfix 复核指纹，不拦断）
    //   · `GameItem.Target` —— 触发键已交互过的松手，拦截原版这一步交互（防重复）
    internal static class DropApplyHooks
    {
        internal static void Enter(bool runOriginal)
        {
            SkipDraggedValidateHook.InEndDrag = true;
            DropApply.EnterDrop(runOriginal);
        }

        internal static void Exit(bool runOriginal)
        {
            SkipDraggedValidateHook.InEndDrag = false;
            DropApply.ExitDrop(runOriginal);
        }

        internal static bool OnTarget() => DropApply.SuppressTarget();
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    [HarmonyWrapSafe]
    internal static class EndDragHook
    {
        private static void Prefix(bool __runOriginal) => DropApplyHooks.Enter(__runOriginal);

        private static void Postfix(bool __runOriginal) => DropApplyHooks.Exit(__runOriginal);
    }

    // 触发键已交互过的松手：拦截原版这一步交互（防重复）。
    // 设最后执行 —— 若有其他 mod 也补丁此函数，让他们先跑，把拦截的影响面压到最小。
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.Target))]
    [HarmonyPriority(Priority.Last)]
    [HarmonyWrapSafe]
    internal static class GameItemTargetHook
    {
        private static bool Prefix() => !DropApplyHooks.OnTarget();
    }
}
