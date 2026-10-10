using HarmonyLib;
using Il2Cpp;

namespace ProbablyMouseTweaks.Entry
{
    // 松手路线的挂载点：拦截原版的结束拖拽处理（EndDrag），
    // 放入容器 / 物体逻辑交互改由我们手动执行。
    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    [HarmonyWrapSafe]
    internal static class EndDragHook
    {
        private static bool Prefix() => Features.DropApply.SuppressNativeEndDrag();
    }
}
