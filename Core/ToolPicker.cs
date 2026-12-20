using UnityEngine;


namespace ProbablyMouseTweaks.Core
{
    // 拾取模式：在黑名单窗口里点「拾取」后收起窗口，下一次左键点到的物品会被加入黑名单。
    internal static class ToolPicker
    {
        internal static bool Active { get; private set; }
        internal static string LastResult { get; private set; }
        private static int _beginFrame = -1;

        internal static void Begin()
        {
            Active = true;
            LastResult = null;
            _beginFrame = Time.frameCount;
        }

        internal static void Cancel()
        {
            Active = false;
        }

        internal static void Tick()
        {
            if (!Active)
                return;
            // 开窗口那一下的鼠标点击不算拾取，等下一帧再接管。
            if (Time.frameCount == _beginFrame)
                return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                Cancel();
                UI.BlacklistWindow.Open();
                return;
            }
            if (!Input.GetMouseButtonDown(0))
                return;
            GameItemElement element = ElementUnderCursor();
            if (element == null)
            {
                // 点到空地：退出拾取并把列表叫回来，避免玩家不知道还停在拾取状态。
                LastResult = "未找到物品";
                Cancel();
                UI.BlacklistWindow.Open();
                return;
            }
            GameItem item = element;
            string id = item != null ? item.identifier : null;
            if (string.IsNullOrEmpty(id))
            {
                Cancel();
                UI.BlacklistWindow.Open();
                return;
            }
            UserBlacklist.Add(id, item.name);
            LastResult = id;
            Active = false;
            UI.BlacklistWindow.Open();
        }

        private static GameItemElement ElementUnderCursor()
        {
            try
            {
                return RenderHandler.RaycastElement<GameItemElement>((Vector2)Input.mousePosition);
            }
            catch
            {
                return null;
            }
        }
    }
}

