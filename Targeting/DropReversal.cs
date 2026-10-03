using System;
using Il2Cpp;
using MelonLoader;
using ProbablyMouseTweaks.MultiSelect;
using UnityEngine;

namespace ProbablyMouseTweaks.Targeting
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

        // Postfix：游戏自身的交互已执行完毕。全部物品都没变化才反转。
        internal static void ReverseIfNothingHappened()
        {
            Context context = _pending;
            _pending = null;   // 用完即弃：第二次 Postfix 会因这里为 null 而直接返回

            if (context == null)
                return;

            try
            {
                if (AnyChanged(context))
                    return;

                for (int i = 0; i < context.Items.Count; i++)
                    ItemInteraction.Apply(context.Target, context.Items[i]);
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("[QUICK-APPLY] 反转异常: " + ex);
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
                before.Add(Fingerprint(items[i]));

            _pending = new Context { Items = items, Before = before, Target = target };
        }

        private static bool AnyChanged(Context context)
        {
            for (int i = 0; i < context.Items.Count; i++)
            {
                if (Fingerprint(context.Items[i]) != context.Before[i])
                    return true;
            }
            return false;
        }

        // 物品状态指纹：身份 + 存活 + 标识 + 全部标签及其值。
        // 标签字典无序，故按键名排序后拼接，保证同一状态得到同一字符串。
        private static string Fingerprint(GameItem item)
        {
            if (item == null)
                return "null";

            var sb = new System.Text.StringBuilder();
            sb.Append(item.Pointer).Append('|');

            GameItemElement element = item.TryCast<GameItemElement>();
            sb.Append(element != null && element.IsDestroyed() ? "dead" : "alive").Append('|');
            sb.Append(item.identifier).Append('|');

            TagSystem state = item.state;
            Il2CppSystem.Collections.Generic.Dictionary<string, TagState> tags =
                state == null ? null : state.dict;
            if (tags == null)
                return sb.ToString();

            var keys = new System.Collections.Generic.List<string>();
            foreach (var pair in tags)
                keys.Add(pair.Key);
            keys.Sort();

            for (int i = 0; i < keys.Count; i++)
            {
                TagState tag = tags[keys[i]];
                sb.Append(keys[i]).Append(':');
                if (tag == null)
                    sb.Append('?');
                else
                    sb.Append(tag.valueEnabled ? '1' : '0')
                      .Append(',').Append(tag.valueInt)
                      .Append(',').Append(tag.valueFloat)
                      .Append(',').Append(tag.valueBool ? '1' : '0');
                sb.Append(';');
            }
            return sb.ToString();
        }
    }
}
