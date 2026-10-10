using Il2Cpp;

namespace ProbablyMouseTweaks.Targeting
{
    // 物品交互工具：把 A 与 B 两两派发。
    //
    // 「要不要逆向、要不要拆机器」在 InteractionLayer 决定；
    // 这里负责派发，并回报**有没有发生指纹变化**（调用方据此判断"交互到底发没发生"）。
    //
    // **真正的交互函数是 `GameItem.Target(target)`**，判定用 `MayTarget`/`CanTarget`。
    // ⚠️ 不要用 `ItemBehaviourManager.Target(s, t)` —— 那只派发"外部注册的行为"，
    //    基础游戏一条都没注册，恒返回 false。
    //
    // ⚠️ 本文件不要 using Il2CppSystem.Collections.Generic。
    internal static class ItemInteraction
    {
        // 执行 A × B 的全部两两交互；返回**有没有发生指纹变化**。
        // （派发前后各取一次全部物品的指纹对比，指纹含机器内部物品。）
        internal static bool ApplyPairs(
            System.Collections.Generic.List<GameItem> a,
            System.Collections.Generic.List<GameItem> b)
        {
            if (a == null || b == null)
                return false;

            string before = Snapshot(a, b);

            for (int i = 0; i < a.Count; i++)
            {
                for (int j = 0; j < b.Count; j++)
                {
                    GameItem source = a[i];
                    GameItem target = b[j];

                    // 拖拽中物品跟着光标走，光标下的目标可能就是它自己 —— 跳过。
                    if (source != null && target != null && source.Pointer == target.Pointer)
                        continue;

                    if (!CanApply(source, target))
                        continue;

                    source.Target(target);
                }
            }

            return Snapshot(a, b) != before;
        }

        // 两个列表全部物品的指纹（机器会连带它内部的物品）。
        private static string Snapshot(
            System.Collections.Generic.List<GameItem> a,
            System.Collections.Generic.List<GameItem> b)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < a.Count; i++)
                sb.Append(ItemStateTracker.Fingerprint(a[i])).Append(';');
            sb.Append('|');
            for (int j = 0; j < b.Count; j++)
                sb.Append(ItemStateTracker.Fingerprint(b[j])).Append(';');
            return sb.ToString();
        }

        // 一对物品能否交互。判据与游戏原生拖放一致（物品层面那套）。
        private static bool CanApply(GameItem source, GameItem target) =>
            source != null && target != null &&
            source.MayTarget(target) && source.CanTarget(target);
    }
}
