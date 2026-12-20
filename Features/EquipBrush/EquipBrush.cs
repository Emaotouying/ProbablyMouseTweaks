using System.Collections.Generic;
using ProbablyMouseTweaks.Core;
using ProbablyMouseTweaks.Targeting;
using UnityEngine;

namespace ProbablyMouseTweaks.Features
{
    // 装备工具路线：装备工具时按住左键，对光标下的目标逐个施加交互。
    internal static class EquipBrush
    {
        private static readonly System.Action<ItemSelectHandler, GameItem> ShowEquipCursor =
            (System.Action<ItemSelectHandler, GameItem>)HarmonyLib.AccessTools.DeclaredMethod(typeof(ItemSelectHandler), "ShowEquipCursor")
                .CreateDelegate(typeof(System.Action<ItemSelectHandler, GameItem>));

        private static bool _started;   // 本轮左键按住是否已开始

        // 不走工具刷的工具（人工维护）：identifier 或 tag 命中任意一项即跳过，交回原版处理。
        // 这些工具都是"点一次开界面"型，按住连续施加会让界面反复打开。
        private static readonly Dictionary<string, string> Blacklist = new Dictionary<string, string>
        {
            { "labeler", "标签打印机" },
            { "labeler_blue", "蓝色标签打印机（改自定义名称）" },
            { "magnifier", "放大镜" },
            { "aquascan", "水质扫描仪" },
            { "metal_scanner", "金属扫描仪" },
            { "gene_scanner", "基因扫描仪" },
            { "chem_scanner", "化学扫描仪" },
            { "aug_scanner", "增强扫描仪" },
            { "xray_scanner", "X 光扫描仪" },
        };

        // 每帧调用（挂在 ItemSelectHandler.OnEventUpdate 上）。
        internal static void OnFrame(ItemSelectHandler handler, GameItem lastItem)
        {
            if (!IsBrushHeld())
            {
                if (_started)
                    Reset();
                return;
            }

            if (_started && (lastItem == null || ItemStateTracker.IsFlagged(lastItem)))
                return;

            GameItem tool = handler.GetEquippedItem();
            if (tool == null)
                return;

            // 黑名单里的工具不走工具刷。
            if (IsBlacklisted(tool))
                return;

            _started = true;

            GameItem target = lastItem;
            if (target == null)
                return;

            // UI 门禁：光标下最上层不是目标时挡（防 lastItem 冻结导致的误施加）。
            if (ItemStateTracker.IsFlagged(target) || ShouldBlock(target))
                return;

            ApplyTool(handler, tool, target);
        }

        private static void ApplyTool(ItemSelectHandler handler, GameItem tool, GameItem target)
        {
            if (InteractionLayer.TryApply(tool, target, out _) && handler.GetEquippedItem() == tool &&
                tool.IsTag(WaterHelper.LIQUID_CONTAINER_DROPPER_TAG))
                ShowEquipCursor(handler, tool);
        }

        // 左键按下时调用（挂在 ItemSelectHandler.OnEventPress 的 Prefix）：
        // 拦截原生的"使用一次工具"，改由按住期间逐帧处理。
        // 没装备工具、按的不是左键（如右键 = 取消装备）、或工具在黑名单里时放行，交回游戏。
        internal static bool SuppressNativePress(ItemSelectHandler handler)
        {
            if (!Input.GetMouseButtonDown(0))
                return true;

            GameItem tool = handler.GetEquippedItem();
            if (tool == null)
                return true;

            return IsBlacklisted(tool);
        }

        // 工具是否在黑名单里。
        private static bool IsBlacklisted(GameItem item)
        {
            string id = item.identifier;
            if (id != null && (Blacklist.ContainsKey(id) || UserBlacklist.Contains(id)))
                return true;

            foreach (string key in Blacklist.Keys)
            {
                if (item.IsTag(key))
                    return true;
            }

            return false;
        }

        // 左键是否按住。
        private static bool IsBrushHeld() => Input.GetMouseButton(0);

        // UI 门禁：光标下最上层不是目标 → 挡（UI 遮挡 / 空白处 / 别的元素）。
        private static bool ShouldBlock(GameItem target)
        {
            GameItem hit = RaycastItem(target);
            return hit == null || hit != target;
        }

        // 光标下最上层的物品（与游戏 OnEventUpdate 同一函数）；泛型实例化失败时返回 fallback（放行，保工具刷可用）。
        private static GameItem RaycastItem(GameItem fallback)
        {
            try
            {
                return RenderHandler.RaycastElement<GameItemElement>((Vector2)Input.mousePosition);
            }
            catch
            {
                return fallback;
            }
        }

        // 本轮结束时清理 flag。
        private static void Reset()
        {
            _started = false;
            ItemStateTracker.ClearFlags();
        }
    }
}
