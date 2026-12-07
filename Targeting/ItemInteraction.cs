namespace ProbablyMouseTweaks.Targeting
{
    // 物品交互工具：把 A 与 B 两两派发。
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
        // 资格回调也能改变物品，前态必须早于 MayTarget。有效 Target 直接确定结果。
        internal static bool ApplyPairs(
            System.Collections.Generic.List<GameItem> a,
            System.Collections.Generic.List<GameItem> b,
            out bool interacted,
            System.Collections.Generic.List<int> targetMachineEnds = null)
        {
            interacted = false;
            bool effective = false;

            if (a == null || b == null || a.Count == 0 || b.Count == 0)
                return false;

            if (a.Count == 1 && b.Count == 1 && a[0] == b[0])
                return false;

            using var beforeA = ItemSnapshot.Capture(a);
            using var beforeB = ItemSnapshot.Capture(b);

            for (int i = 0; i < a.Count; i++)
            {
                GameItem source = a[i];
                bool machineDropper = targetMachineEnds != null && source != null
                    && source.IsTag(WaterHelper.LIQUID_CONTAINER_DROPPER_TAG);
                for (int j = 0; j < b.Count; j++)
                {
                    GameItem target = b[j];

                    // 拖拽中物品跟着光标走，光标下的目标可能就是它自己 —— 跳过。
                    if (source != null && target != null && source == target)
                        continue;

                    if (!CanApply(source, target))
                        continue;

                    // 空水瓶 / 满水容器：这次 target 不算有效（必须在调用前判断，调用后状态已变）。
                    effective |= !IsIneffectivePour(source, target);

                    interacted = true;
                    if (machineDropper && targetMachineEnds[j] > 0 && target.IsTag("LIQUID_CONTAINER_TAG"))
                    {
                        int volume = WaterHelper.GetTotalVolume(source);
                        source.Target(target);
                        if (WaterHelper.GetTotalVolume(source) != volume)
                        {
                            effective = true;
                            // 已在这台机器内转移液体，下一对从下一个原始目标开始。
                            j = targetMachineEnds[j] - 1;
                        }
                    }
                    else
                    {
                        source.Target(target);
                    }
                }
            }

            return effective || beforeA.HasChanged(a) || beforeB.HasChanged(b);
        }

        internal static bool IsIneffectivePour(GameItem source, GameItem target) =>
            source.IsTag("LIQUID_CONTAINER_TAG")
            && target.IsTag("LIQUID_CONTAINER_TAG")
            && (WaterHelper.IsEmpty(source) || WaterHelper.GetFreeCapacity(target) <= FullToleranceUl);

        // 一对物品能否交互。判据与游戏原生拖放一致（物品层面那套）。
        private static bool CanApply(GameItem source, GameItem target) =>
            source != null && target != null &&
            !(source is GameItemElement from && from.IsDestroyed()) &&
            !(target is GameItemElement to && to.IsDestroyed()) &&
            source.MayTarget(target) && source.CanTarget(target);
    }
}
