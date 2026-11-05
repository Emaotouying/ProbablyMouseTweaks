
namespace ProbablyMouseTweaks.Targeting
{
    // 物品交互工具：把 A 与 B 两两派发。
    //
    // 「要不要逆向、要不要拆机器」在 InteractionLayer 决定；
    // 这里负责派发，并回报两层结果：
    //   · 返回值 = **有没有发生指纹变化**（调用方据此判断"交互到底发没发生"）；
    //   · effective = **有没有执行过有效 target**（排除空瓶 / 满容器这类必然无效的液体转移）。
    //
    // **真正的交互函数是 `GameItem.Target(target)`**，判定用 `MayTarget`/`CanTarget`。
    // ⚠️ 不要用 `ItemBehaviourManager.Target(s, t)` —— 那只派发"外部注册的行为"，
    //    基础游戏一条都没注册，恒返回 false。
    //
    // ⚠️ 本文件不要 using System.Collections.Generic。
    internal static class ItemInteraction
    {
        // 液体容量容差（µl）：沿用指纹的 WaterTolerance（10）。
        // 目标剩余容量 ≤ 该值视为"满"。
        private const int FullToleranceUl = 10;

        // 执行 A × B 的全部两两交互。
        // 返回值：有没有发生指纹变化（派发前后各取一次全部物品的指纹对比，含机器内部物品）。
        // interacted：是否有任何一对通过了门禁（Target 被派发过），与指纹变化无关。
        // effective：是否有任何一对是"有效 target"（不是空瓶 / 满容器）。
        internal static bool ApplyPairs(
            System.Collections.Generic.List<GameItem> a,
            System.Collections.Generic.List<GameItem> b,
            out bool interacted,
            out bool effective)
        {
            interacted = false;
            effective = false;

            if (a == null || b == null)
                return false;

            long[] beforeA = ItemStateTracker.Fingerprints(a);
            long[] beforeB = ItemStateTracker.Fingerprints(b);

            for (int i = 0; i < a.Count; i++)
            {
                for (int j = 0; j < b.Count; j++)
                {
                    GameItem source = a[i];
                    GameItem target = b[j];

                    // 拖拽中物品跟着光标走，光标下的目标可能就是它自己 —— 跳过。
                    if (source != null && target != null && source == target)
                        continue;

                    if (!CanApply(source, target))
                        continue;

                    // 空水瓶 / 满水容器：这次 target 不算有效（必须在调用前判断，调用后状态已变）。
                    bool ineffective = IsIneffectivePour(source, target);

                    interacted = true;
                    source.Target(target);

                    if (!ineffective)
                        effective = true;
                }
            }

            return ItemStateTracker.IsChanged(beforeA, ItemStateTracker.Fingerprints(a))
                || ItemStateTracker.IsChanged(beforeB, ItemStateTracker.Fingerprints(b));
        }

        // 源是空液体容器：倒不出东西。
        internal static bool IsEmptySource(GameItem source, GameItem target) =>
            source.IsTag("LIQUID_CONTAINER_TAG")
            && target.IsTag("LIQUID_CONTAINER_TAG")
            && WaterHelper.IsEmpty(source);

        // 目标是满液体容器：倒不进去。
        internal static bool IsFullTarget(GameItem source, GameItem target) =>
            source.IsTag("LIQUID_CONTAINER_TAG")
            && target.IsTag("LIQUID_CONTAINER_TAG")
            && WaterHelper.GetFreeCapacity(target) <= FullToleranceUl;

        // 这次液体转移是否无效（空水瓶 / 满水容器）。
        internal static bool IsIneffectivePour(GameItem source, GameItem target) =>
            IsEmptySource(source, target) || IsFullTarget(source, target);

        // 一对物品能否交互。判据与游戏原生拖放一致（物品层面那套）。
        private static bool CanApply(GameItem source, GameItem target) =>
            source != null && target != null &&
            source.MayTarget(target) && source.CanTarget(target);
    }
}
