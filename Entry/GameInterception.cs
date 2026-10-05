using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Machine;
using ProbablyMouseTweaks.Features;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Entry
{
    // 拦截**游戏自身**的交互派发。
    //
    // 场景：空瓶右键水源装上水后松手，游戏会再执行一次「瓶子 → 水源」把水倒回去 ——
    // 这一步走的是游戏自己的逻辑，我们的「刚反应过」标记拦不到，只能在这里拦。
    //
    // 用 Prefix 返回 false 跳过原方法：**只拦这一次交互，不影响物品放置**
    // （这也是选这里而不是 EndDrag 的原因 —— 跳过 EndDrag 物品就不会被放下了）。
    [HarmonyPatch(typeof(ItemBehaviourManager), nameof(ItemBehaviourManager.Target))]
    internal static class BlockVanillaTargetHook
    {
        private static bool Prefix(GameItem source, GameItem target)
        {
            if (ItemInteraction.IsOurDispatch)
                return true;   // 我们自己派的，放行

            // 只拦"正好把刚做过那一步反过来"的调用 —— 语义精确，不会误伤无关交互。
            return !ReactionTracker.WasDeep(source) && !ReactionTracker.WasDeep(target);
        }
    }

    // 拦第二阶段的 `GameItem.Target`。
    //
    // 原生派发是两阶段：manager.Target(s,t) → source.Target(t)。
    // 实测只拦 manager.Target 不够 —— 日志显示它确实被拦住了（源刚反应过=True），
    // 但水仍被倒回去，说明**第二阶段自己也能完成交互**。
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.Target))]
    internal static class BlockVanillaItemTargetHook
    {
        private static bool Prefix(GameItem __instance, GameItem targetItem)
        {
            if (ItemInteraction.IsOurDispatch)
                return true;

            return !ReactionTracker.WasDeep(__instance) && !ReactionTracker.WasDeep(targetItem);
        }
    }
}
