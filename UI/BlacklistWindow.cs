using ProbablyMouseTweaks.Core;
using UnityEngine;

namespace ProbablyMouseTweaks.UI
{
    // 独立黑名单窗口：顶部固定高度的列表（图标 + 游戏内名称 + 右侧移除），
    // 底部固定一排「添加 / 清空 / 关闭」。列表区高度恒定，增减条目不会让按钮位移。
    internal static class BlacklistWindow
    {
        private const float ListHeight = 232f;

        private static string _id;
        private static CustomUIWindow _window;
        private static int _consumedFrame = -1;

        internal static bool IsOpen => _window?.IsVisible == true;

        internal static void Initialize(string modId)
        {
            _id = modId + ".blacklist";
        }

        internal static void Open()
        {
            var manager = CustomUIManager.Instance;
            if (manager == null) return;
            Close();
            var items = UserBlacklist.Items;
            var builder = manager.CreateWindow(_id, ModSettings.Text("blacklist_title"), "overlay", manager.optionUIPrefab)
                .UseMetaPrefabs().SetSize(420, 348).Center().SetCloseOnEscape(true)
                .OnClose(() => { _window = null; _consumedFrame = Time.frameCount; });

            builder.BeginColumn(6f, TextAnchor.MiddleCenter);

            // 列表区高度固定，空列表也占住这块位置，底部按钮因此不会上下跳。
            builder.BeginScroll(ListHeight);
            if (items.Count == 0)
            {
                builder.AddLabel(ModSettings.Text("blacklist_empty"), "empty");
            }
            else
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var entry = items[i];
                    string removeId = entry.Id;
                    builder.BeginRow(6f, TextAnchor.MiddleLeft);
                    builder.AddLabel(string.IsNullOrEmpty(entry.Name) ? entry.Id : entry.Name, "name" + i);
                    builder.AddFlexibleSpace();
                    builder.AddButton(ModSettings.Text("blacklist_remove"), () => RemoveEntry(removeId), "rm" + i);
                    builder.Last.SetPreferredSize(64f, 28f);
                    builder.End();
                }
            }
            builder.End();

            builder.AddSpace(6f);
            builder.AddFlexibleSpace();

            builder.BeginRow(10f, TextAnchor.MiddleCenter);
            builder.AddButton(ModSettings.Text("blacklist_pick"), BeginPick, "pick");
            builder.Last.SetPreferredSize(96f, 32f);
            builder.AddButton(ModSettings.Text("blacklist_clear"), ClearAll, "clear");
            builder.Last.SetPreferredSize(84f, 32f);
            builder.AddButton(ModSettings.Text("blacklist_close"), Close, "closelist");
            builder.Last.SetPreferredSize(84f, 32f);
            builder.End();

            _window = builder.Show();
            _consumedFrame = Time.frameCount;
        }

        internal static void Close()
        {
            if (_window?.IsAlive == true)
                _window.Close();
            _window = null;
        }

        private static void Reopen()
        {
            Close();
            Open();
        }

        private static void RemoveEntry(string id)
        {
            if (_consumedFrame == Time.frameCount) return;
            UserBlacklist.Remove(id);
            Reopen();
        }

        // 收起窗口进入拾取，下一次左键点到的物品会被加入名单，然后自动回到这个窗口。
        private static void BeginPick()
        {
            if (_consumedFrame == Time.frameCount) return;
            Close();
            ToolPicker.Begin();
            _consumedFrame = Time.frameCount;
        }

        private static void ClearAll()
        {
            if (_consumedFrame == Time.frameCount) return;
            UserBlacklist.Clear();
            Reopen();
        }
    }
}
