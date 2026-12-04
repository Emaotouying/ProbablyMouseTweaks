using System;
using System.Collections.Generic;
using ProbablyMouseTweaks.Machine;

namespace ProbablyMouseTweaks.Targeting
{
    // 只保存调用前的值，调用后就地逐项比较。保留原先「物品、再机器内容」的顺序。
    internal sealed class ItemSnapshot : IDisposable
    {
        [ThreadStatic] private static Stack<ItemSnapshot> _available;
        private readonly List<Entry> _items = new List<Entry>();
        private readonly List<TagValue> _tags = new List<TagValue>();

        private ItemSnapshot() { }

        private static ItemSnapshot Rent()
        {
            _available ??= new Stack<ItemSnapshot>();
            return _available.Count == 0 ? new ItemSnapshot() : _available.Pop();
        }

        internal static ItemSnapshot Capture(GameItem item)
        {
            var snapshot = Rent();
            var parents = new ParentLookup();
            snapshot.Capture(item, ref parents);
            return snapshot;
        }

        internal static ItemSnapshot Capture(List<GameItem> items)
        {
            var snapshot = Rent();
            var parents = new ParentLookup();
            foreach (GameItem item in items)
                snapshot.Capture(item, ref parents);
            return snapshot;
        }

        // 借出期间独占，回调重入会使用另一个快照。归还时清除物品和标签引用。
        public void Dispose()
        {
            _items.Clear();
            _tags.Clear();
            _available.Push(this);
        }

        private void Capture(GameItem item, ref ParentLookup parents)
        {
            _items.Add(new Entry(item, ref parents, _tags));
            if (MachineItemProvider.IsMachine(item))
            {
                using var contents = MachineItemProvider.GetContainedItems(item);
                foreach (GameItem inner in contents.Items)
                    _items.Add(new Entry(inner, ref parents, _tags));
            }
        }

        internal bool HasChanged(GameItem item)
        {
            var parents = new ParentLookup();
            int index = 0;
            return Compare(item, ref index, ref parents) || index != _items.Count;
        }

        internal bool HasChanged(List<GameItem> items)
        {
            var parents = new ParentLookup();
            int index = 0;
            foreach (GameItem item in items)
                if (Compare(item, ref index, ref parents))
                    return true;
            return index != _items.Count;
        }

        private bool Compare(GameItem item, ref int index, ref ParentLookup parents)
        {
            if (index == _items.Count || _items[index++].HasChanged(item, ref parents, _tags))
                return true;

            if (MachineItemProvider.IsMachine(item))
            {
                using var contents = MachineItemProvider.GetContainedItems(item);
                foreach (GameItem inner in contents.Items)
                    if (index == _items.Count || _items[index++].HasChanged(inner, ref parents, _tags))
                        return true;
            }
            return false;
        }

        // 同一库存的相邻物品共享一次父级查找。每次采集或比较都从空缓存开始。
        private struct ParentLookup
        {
            private GameInventory _inventory;
            private GameItem _owner;

            internal GameItem Find(GameInventory inventory)
            {
                if (_inventory != inventory)
                {
                    _inventory = inventory;
                    _owner = inventory?.GetParentItem();
                }
                return _owner;
            }
        }

        private readonly struct Entry
        {
            private readonly GameItem _item;
            private readonly string _identifier;
            private readonly bool _destroyed;
            private readonly GameInventory _inventory;
            private readonly GameItem _owner;
            private readonly int _tagStart;
            private readonly int _tagCount;

            internal Entry(GameItem item, ref ParentLookup parents, List<TagValue> values)
            {
                _item = item;
                _identifier = item?.identifier;
                _destroyed = item is GameItemElement element && element.IsDestroyed();
                _inventory = item?.parentInventory;
                _owner = parents.Find(_inventory);
                var tags = item?.state?.dict;
                _tagStart = values.Count;
                _tagCount = tags?.Count ?? 0;
                if (tags != null)
                    foreach (var pair in tags)
                        values.Add(new TagValue(pair.Key, pair.Value));
            }

            internal bool HasChanged(GameItem item, ref ParentLookup parents, List<TagValue> values)
            {
                if (_item != item || _identifier != item?.identifier ||
                    _destroyed != (item is GameItemElement element && element.IsDestroyed()) ||
                    _inventory != item?.parentInventory || _owner != parents.Find(_inventory))
                    return true;

                var tags = item?.state?.dict;
                if (_tagCount != (tags?.Count ?? 0))
                    return true;
                if (_tagCount == 0)
                    return false;

                int index = _tagStart;
                foreach (var pair in tags)
                {
                    var old = values[index++];
                    TagState current = pair.Value;
                    if (old.Key != pair.Key && !tags.TryGetValue(old.Key, out current))
                        return true;
                    if (old.HasChanged(current))
                        return true;
                }
                return false;
            }
        }

        private readonly struct TagValue
        {
            internal readonly string Key;
            private readonly bool _present;
            private readonly bool _enabled;
            private readonly bool _bool;
            private readonly int _int;
            private readonly int _floatBits;

            internal TagValue(string key, TagState tag)
            {
                Key = key;
                _present = tag != null;
                _enabled = tag?.valueEnabled ?? false;
                _bool = tag?.valueBool ?? false;
                _int = tag?.valueInt ?? 0;
                _floatBits = BitConverter.SingleToInt32Bits(tag?.valueFloat ?? 0f);
            }

            internal bool HasChanged(TagState tag)
            {
                if (tag == null)
                    return _present;
                if (!_present || _enabled != tag.valueEnabled || _bool != tag.valueBool ||
                    _floatBits != BitConverter.SingleToInt32Bits(tag.valueFloat))
                    return true;
                return Key == "CURRENT_PART_WATER"
                    ? Math.Abs((long)(uint)_int - (uint)tag.valueInt) > 10
                    : _int != tag.valueInt;
            }
        }
    }
}
