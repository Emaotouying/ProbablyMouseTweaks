using HarmonyLib;

namespace ProbablyMouseTweaks.Targeting
{
    // 跳过「正在被拖拽的那个元素」的贴图刷新。
    //
    // 原因：`GameItemElement.Validate()` 内部走 `ValidateSelect` → `ValidateSelectLocked`，
    // 那里**同时**做两件事：
    //   ① 刷新 sprite（我们要 ✅）
    //   ② 更新 RectTransform 的位置（**会把拖拽中的物品重排回原槽位** ❌）
    // 两件事绑在同一个函数里，没法只取一半。
    //
    // 所以：**拦掉它的 `Validate`**，改由我们自己调 `ValidatePartialSprite()` 等
    // （那些只刷贴图，不碰 RectTransform）。
    //
    // ⚠️ 只拦**拖拽中的那一个元素**，其它元素照常走原版 —— 否则整个界面的贴图都不刷了。
    // ⚠️ 原版 `EndDrag` 执行期间放行（那里的刷新是松手收尾，拦了会"物品消失"）。
    // ⚠️ 实测撤掉本钩子后，连容器贴图都会归位 —— 说明它是"防止拖拽元素被重排"的必要手段。
    [HarmonyPatch(typeof(GameItemElement), "Validate")]
    internal static class SkipDraggedValidateHook
    {
        // 原版 EndDrag 执行期间：放行（那里的刷新用于松手收尾，拦了会"物品消失"）。
        public static bool InEndDrag = false;

        internal static GameItemElement TimedItem;
        internal static long LastValidateStart;

        private static bool Prefix(GameItemElement __instance)
        {
            if (InEndDrag)
            {
                if (ReferenceEquals(__instance, TimedItem))
                    LastValidateStart = System.Diagnostics.Stopwatch.GetTimestamp();
                return true;
            }
            if (!IsDragged(__instance))
                return true;

            // 拦掉原版（它会重排 RectTransform 把物品归位），只补刷贴图。
            __instance.ValidatePartialSprite();
            return false;
        }

        // 拖拽中（且不在 EndDrag 收尾）→ 拦拖拽元素的 Validate。
        private static bool IsDragged(GameItemElement element)
        {
            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            if (drag == null || !drag.IsDraggingItem)
                return false;

            return drag.GetCurrentItem() == element;
        }
    }
}
