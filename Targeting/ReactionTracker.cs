using System;
using Il2Cpp;
using ProbablyMouseTweaks.Machine;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
{
    // 「刚反应过」标记。
    //
    // 语义很简单：**某对象刚做过一次交互 → 短时间内的相关处理跳过**，
    // 避免把刚做完的操作撤销（例如空瓶右键装上水后松手，游戏会再把水倒回去）。
    //
    // 只认对象，不认"跟谁交互" —— 不需要那一层维度。
    //
    // 生命周期：
    //   标记 —— 每次成功反应之后（见 ItemInteraction.Apply）
    //   检查 —— 处理之前（拦截钩子 / DropReversal）
    //   清空 —— 入口类在拖拽开始时（见 Registration 的 StartDrag 钩子）
    //
    // ⚠️ 本文件未 using Il2CppSystem.Collections.Generic，故 Dictionary 直接写 System 版；
    //    若将来引入该命名空间，务必改成全名，否则会被解析成 IL2CPP 版本而抛异常。
    internal static class ReactionTracker
    {
        private static readonly System.Collections.Generic.Dictionary<IntPtr, float> _reacted =
            new System.Collections.Generic.Dictionary<IntPtr, float>();

        // 过期兜底：拖拽通常很短，3 秒足够；避免异常情况下永久挡住后续操作。
        private const float WindowSeconds = 3f;

        // 超过这个数量就顺手清理过期项，避免字典无限增长。
        private const int PruneThreshold = 32;

        internal static void Mark(GameItem item)
        {
            if (item == null)
                return;

            float now = Time.time;
            _reacted[item.Pointer] = now + WindowSeconds;

            if (_reacted.Count > PruneThreshold)
                Prune(now);
        }

        // 该对象是否刚被作用过。
        internal static bool Was(GameItem item)
        {
            if (item == null)
                return false;

            float expiry;
            if (!_reacted.TryGetValue(item.Pointer, out expiry))
                return false;

            if (Time.time > expiry)
            {
                _reacted.Remove(item.Pointer);
                return false;
            }
            return true;
        }

        // 该对象**或其所属机器内部的物品**是否刚被作用过。
        // 拦截钩子用这个：游戏调用时的目标可能是机器，而实际反应的是机器内部的容器。
        internal static bool WasDeep(GameItem item)
        {
            if (Was(item))
                return true;
            if (!MachineItemProvider.IsMachine(item))
                return false;

            System.Collections.Generic.List<GameItem> inner =
                MachineItemProvider.GetContainedItems(item);
            for (int i = 0; i < inner.Count; i++)
            {
                if (Was(inner[i]))
                    return true;
            }
            return false;
        }

        internal static void Clear() => _reacted.Clear();

        private static void Prune(float now)
        {
            var expired = new System.Collections.Generic.List<IntPtr>();
            foreach (var pair in _reacted)
            {
                if (now > pair.Value)
                    expired.Add(pair.Key);
            }
            for (int i = 0; i < expired.Count; i++)
                _reacted.Remove(expired[i]);
        }
    }
}
