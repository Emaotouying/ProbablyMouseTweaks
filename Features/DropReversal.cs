using System;
using System.Collections.Generic;
using Il2Cpp;
using ProbablyMouseTweaks.Targeting;
using MelonLoader;
using ProbablyMouseTweaks.Machine;
using ProbablyMouseTweaks.MultiSelect;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 松手反转：拖拽松手后，若游戏自身的交互没有产生任何变化，就把对象反转再试一次。
    //
    // 为什么用「对比前后状态」而不是「预测」：
    //   CanTarget 只能回答"这个交互被允许吗"，回答不了"会不会有实际效果"
    //   —— 实测「空瓶→水容器」与「水容器→空瓶」两个方向的 CanTarget 都是 true。
    //   所以这里改为观察结果：Prefix 记录指纹 → 游戏执行 → Postfix 对比。
    //
    // 挂点（两者对称，逻辑共用）：
    //   单个拖拽  ItemMouseDragHandler.EndDrag
    //   群组拖拽  ItemMultiSelectHandler.EndGroupDrag
    internal static class DropReversal
    {
        // 两个挂点每次松手都会被调用两次（相隔 0~1ms，同一帧），
        // 不去重会导致反转执行两遍（实测：老鼠被切两次，直接变肉块而非尸体）。
        private static int _lastCaptureFrame = -1;

        private static Context _pending;

        internal static void Reset()
        {
            _lastCaptureFrame = -1;
            _pending = null;
        }

        // Prefix（单个拖拽）：捕获拖拽中的那一个物品。
        internal static void CaptureSingleDrag()
        {
            if (!BeginFrame())
                return;

            ItemMouseDragHandler drag = ItemMouseDragHandler.current;
            if (drag == null || drag.currentItem == null)
                return;

            Capture(new System.Collections.Generic.List<GameItemElement>(1) { drag.currentItem });
        }

        // Prefix（群组拖拽）：捕获框选列表。
        // 必须在 Prefix 捕获 —— Postfix 时原生可能已 ClearSelection，读不到列表。
        internal static void CaptureMultiSelect()
        {
            if (!BeginFrame())
                return;

            System.Collections.Generic.List<GameItemElement> selected =
                MultiSelectProvider.GetAliveSelectedItems();
            if (selected == null || selected.Count == 0)
                return;

            Capture(selected);
        }

        // Postfix：游戏自身的交互已执行完毕。
        internal static void ReverseIfNothingHappened()
        {
            Context context = _pending;
            _pending = null;   // 用完即弃：第二次 Postfix 会因这里为 null 而直接返回

            if (context == null)
                return;

            try
            {
                // ① 本次拖拽期间已经发生过交互（右键作用过）→ 松手什么都不做。
                //
                // ⚠️ 这一关必须放在最前面：机器场景的松手反应**全部由我们自己的代码完成**
                //    （游戏不处理机器内部物品），所以"补派发"和"反转"都可能把刚做完的
                //    操作撤销 —— 例如右键把水灌进瓶子后，补派发又会把水倒回机器。
                if (AnyRecentlyReacted(context))
                    return;

                // ② 正向补派发：原版松手不会把物品作用于机器的内部物品，这里补上。
                //    放在指纹对比之前 —— 若它产生了变化，下面的对比自然会发现。
                TriggerKeyApply.ApplyToMachineContents(
                    context.Items, context.Target);

                // ③ 反转判断：有变化说明正向已生效，不插手。
                if (AnyChanged(context))
                    return;

                ApplyReversed(context);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[QUICK-APPLY] 反转异常: " + ex);
            }
        }

        // 接下来要做的事（补派发 / 反转）会不会撤销"刚做过的那一次交互"。
        //
        // ⚠️ 用"交互对"判断而不是"某物品刚反应过"：后者语义太宽 ——
        //    实测场景：容器去机器取了水，回来想给小瓶倒水，结果被"容器刚反应过"挡住。
        private static bool AnyRecentlyReacted(Context context)
        {
            if (ReactionTracker.WasDeep(context.Target))
                return true;

            for (int i = 0; i < context.Items.Count; i++)
            {
                if (ReactionTracker.Was(context.Items[i]))
                    return true;
            }
            return false;
        }

        // 反转的派发：把「放置目标」当作工具，作用于每一个框选对象。
        //
        // 目标不是机器 → 只用目标本身；
        // 目标是机器   → 机器自身 + 它内部的物品，全部作为候选工具
        //                （与右键路径 ResolveSources 的语义一致：机器本身也可能有交互）。
        //
        // 不适用的一对会在 ItemInteraction.Apply 内部自动跳过。
        private static void ApplyReversed(Context context)
        {
            var tools = new System.Collections.Generic.List<GameItem> { context.Target };

            if (MachineItemProvider.IsMachine(context.Target))
                tools.AddRange(MachineItemProvider.GetContainedItems(context.Target));

            for (int i = 0; i < context.Items.Count; i++)
            {
                for (int t = 0; t < tools.Count; t++)
                    ItemInteraction.Apply(tools[t], context.Items[i]);
            }
        }

        // ---------------------------------------------------------------- 内部

        private sealed class Context
        {
            internal System.Collections.Generic.List<GameItemElement> Items;
            internal System.Collections.Generic.List<string> Before;
            internal GameItem Target;
        }

        // 同帧只捕获一次（两个挂点都会被调用两次）。
        private static bool BeginFrame()
        {
            if (_lastCaptureFrame == Time.frameCount)
                return false;
            _lastCaptureFrame = Time.frameCount;
            return true;
        }

        private static void Capture(System.Collections.Generic.List<GameItemElement> items)
        {
            GameItem target = ItemInteraction.RaycastTarget(items[0]);
            if (target == null)
                return;

            var before = new System.Collections.Generic.List<string>(items.Count);
            for (int i = 0; i < items.Count; i++)
                before.Add(ItemInteraction.Fingerprint(items[i]));

            _pending = new Context { Items = items, Before = before, Target = target };
        }

        private static bool AnyChanged(Context context)
        {
            for (int i = 0; i < context.Items.Count; i++)
            {
                if (ItemInteraction.Fingerprint(context.Items[i]) != context.Before[i])
                    return true;
            }
            return false;
        }
    }
}
