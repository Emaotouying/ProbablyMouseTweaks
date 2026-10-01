using System;
using Il2Cpp;
using Il2CppInterop.Runtime.Runtime;
using Il2CppSystem.Collections.Generic;

namespace ProbablyMouseTweaks.MultiSelect
{
    // 框选（多选）结果的正式读取能力。
    //
    // 已验证（2026-09-30 实测日志）：
    //   ItemMultiSelectHandler.current  →  Pointer + 0x50  →  Il2CppObjectPool.Get<List<GameItemElement>>
    //   可稳定读出框选中的所有物品，元素为 GameItemElement（: GameItem），可直接当 GameItem 使用。
    //
    // 说明：selectedItems 是游戏内的私有字段且没有公开 getter，因此这里通过字段偏移直读指针。
    //       偏移值来自反编译声明 [FieldOffset(Offset = "0x50")]，已实测确认与当前游戏版本一致。
    internal static class MultiSelectProvider
    {
        // ItemMultiSelectHandler.selectedItems 的字段偏移
        private const int SelectedItemsOffset = 0x50;

        // 当前是否存在框选（未框选时 HasSelection 为 false）。
        internal static bool HasSelection()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            return handler != null && handler.HasSelection;
        }

        // 取当前框选中的所有物品。
        // 返回的是游戏原生 List 的托管包装，直接引用游戏对象，**不要缓存**，用完即弃。
        // 无框选 / 单例不存在 / 指针为空时返回 null。
        internal static List<GameItemElement> GetSelectedItems()
        {
            ItemMultiSelectHandler handler = ItemMultiSelectHandler.current;
            if (handler == null)
                return null;

            IntPtr listPtr = ReadSelectedItemsPtr(handler);
            if (listPtr == IntPtr.Zero)
                return null;

            return Il2CppObjectPool.Get<List<GameItemElement>>(listPtr);
        }

        // 物品是否仍然存活（未销毁）。批量操作前应过滤，避免碰到已销毁对象。
        internal static bool IsAlive(GameItemElement item) =>
            item != null && !item.IsDestroyed();

        // 安全取用：在 GetSelectedItems() 基础上过滤掉已销毁 / 空的元素。
        // 注意返回值是 .NET 托管 List（与游戏对象解耦的独立容器），可安全遍历。
        internal static System.Collections.Generic.List<GameItemElement> GetAliveSelectedItems()
        {
            List<GameItemElement> raw = GetSelectedItems();
            if (raw == null)
                return null;

            var alive = new System.Collections.Generic.List<GameItemElement>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                GameItemElement item = raw[i];
                if (IsAlive(item))
                    alive.Add(item);
            }
            return alive;
        }

        // 直读字段偏移拿 selectedItems 的原生指针。
        private static unsafe IntPtr ReadSelectedItemsPtr(ItemMultiSelectHandler handler)
        {
            byte* basePtr = (byte*)handler.Pointer.ToPointer();
            return *(IntPtr*)(basePtr + SelectedItemsOffset);
        }
    }
}
