using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProbablyMouseTweaks.Core
{
    internal sealed class BlacklistEntry
    {
        internal string Id;
        internal string Name;
    }

    // 用户自定义黑名单：identifier + 显示名，存在游戏自带的 ModHelper 数据存储里（ModData/<modId>），
    // 不直接碰 System.IO，所以清单里无需声明 files 权限。
    // 与 EquipBrush.Blacklist 里的内置条目合并生效，带此判定的工具不会进入「装备工具划刷」。
    internal static class UserBlacklist
    {
        private const string Key = "blacklist";
        private static readonly List<BlacklistEntry> Entries = new List<BlacklistEntry>();
        private static string _modId;

        internal static int Count => Entries.Count;
        internal static IReadOnlyList<BlacklistEntry> Items => Entries;
        internal static string StorePath => string.IsNullOrEmpty(_modId) ? "" : "ModData/" + _modId + " (key: " + Key + ")";

        internal static void Initialize(string modId)
        {
            _modId = modId;
            Entries.Clear();
            try
            {
                string raw = ModHelper.GetModData(modId, Key, "");
                if (string.IsNullOrEmpty(raw))
                    return;
                if (raw.IndexOf('\n') >= 0)
                {
                    foreach (string line in raw.Split('\n'))
                    {
                        string s = line.Trim();
                        if (s.Length == 0)
                            continue;
                        int tab = s.IndexOf('\t');
                        string id = tab >= 0 ? s.Substring(0, tab) : s;
                        string name = tab >= 0 ? s.Substring(tab + 1) : "";
                        AddInternal(id, name);
                    }
                }
                else
                {
                    // 兼容早期只存 identifier、用分号分隔的格式。
                    foreach (string part in raw.Split(';'))
                        AddInternal(part.Trim(), "");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ProbablyMouseTweaks] blacklist load failed: " + e.Message);
            }
        }

        internal static bool Contains(string identifier)
        {
            if (string.IsNullOrEmpty(identifier))
                return false;
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i].Id == identifier)
                    return true;
            return false;
        }

        internal static void Add(string identifier, string name)
        {
            if (string.IsNullOrEmpty(identifier))
                return;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].Id != identifier)
                    continue;
                if (!string.IsNullOrEmpty(name))
                    Entries[i].Name = name;
                Save();
                return;
            }
            Entries.Add(new BlacklistEntry { Id = identifier, Name = name ?? "" });
            Save();
        }

        internal static void Remove(string identifier)
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
                if (Entries[i].Id == identifier)
                    Entries.RemoveAt(i);
            Save();
        }

        internal static void Clear()
        {
            Entries.Clear();
            Save();
        }

        private static void AddInternal(string id, string name)
        {
            if (string.IsNullOrEmpty(id) || Contains(id))
                return;
            Entries.Add(new BlacklistEntry { Id = id, Name = name ?? "" });
        }

        private static void Save()
        {
            try
            {
                if (string.IsNullOrEmpty(_modId))
                    return;
                var parts = new List<string>(Entries.Count);
                foreach (var e in Entries)
                    parts.Add(e.Id + "\t" + (e.Name ?? ""));
                ModHelper.SetModData(_modId, Key, string.Join("\n", parts.ToArray()));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ProbablyMouseTweaks] blacklist save failed: " + e.Message);
            }
        }
    }
}
