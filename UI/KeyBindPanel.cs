using System;
using ProbablyMouseTweaks.Core;
using UnityEngine;

namespace ProbablyMouseTweaks.UI
{
    // 游戏内键位设置界面（IMGUI）。
    //
    // 交互流程：
    //   按 Home 呼出 / 收起面板
    //   → 点「设置触发键」→ 画面变暗并居中提示 → 按任意键盘键或鼠标键完成设置
    //
    // ⚠️ 两个关键实现选择（都是踩坑后改的）：
    //   1) 按钮点击**不依赖 GUI.Button 的返回值**，而是自己用 Input.GetMouseButtonDown(0)
    //      + 矩形命中检测。GUI.Button 的控件 ID 由内容哈希决定，可能与其它 Mod 的 IMGUI 控件
    //      撞 ID 导致点击被路由走（表现为"点了没反应"）。自己检测完全绕开该机制。
    //   2) 全屏淡化不用 GUI.DrawTexture（本游戏 IL2CPP 构建已将其裁剪，调用会抛
    //      NotSupportedException: Method unstripping failed），改用带背景的 Label + GUI.color。
    internal static class KeyBindPanel
    {
        // 进入捕获后先忽略这么长时间，避开"点按钮"那一下的鼠标事件被当成按键。
        private const float CaptureDelaySeconds = 0.15f;

        // 异常最多打几条日志，避免 IMGUI 每帧刷屏。
        private const int MaxErrorLogs = 3;

        private const float PanelWidth = 380f;
        private const float PanelHeight = 128f;
        private const float PanelTop = 60f;   // 放在屏幕上方，避开游戏操作区
        private const float ButtonGap = 10f;
        private const float ButtonHeight = 32f;

        private static readonly KeyCode[] AllKeys = (KeyCode[])Enum.GetValues(typeof(KeyCode));

        private static GUIStyle _dimStyle;
        private static GUIStyle _centerStyle;
        private static GUIStyle _titleStyle;
        private static GUIStyle _infoStyle;
        private static int _errorLogs;

        private static bool _visible;
        private static bool _capturing;
        private static float _captureNotBefore;

        // 界面显示中或正在等待按键 —— 供右键逻辑判断，避免设置过程中误触发功能。
        internal static bool IsBlockingInput
        {
            get { return _visible || _capturing; }
        }

        internal static void Tick()
        {
            if (_capturing)
            {
                CaptureTick();
                return;
            }

            if (_visible)
            {
                // 键盘路径
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Close();
                    return;
                }
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                {
                    StartCapture();
                    return;
                }

                // 鼠标路径：自行命中检测，不经 GUI.Button
                MouseTick();
            }

            if (Input.GetKeyDown(ModSettings.SettingsKey))
                _visible = !_visible;
        }

        // 捕获期间：按什么键（键盘或鼠标）都会成为要绑定的触发键。
        private static void CaptureTick()
        {
            if (Time.unscaledTime < _captureNotBefore)
                return;

            if (!TryCapture(out KeyCode captured))
                return;

            ModSettings.TriggerKey = captured;
            _capturing = false;
        }

        // 鼠标点击检测。注意 Input.mousePosition 的原点在左下、GUI 坐标原点在左上，Y 需要翻转。
        private static void MouseTick()
        {
            if (!Input.GetMouseButtonDown(0))
                return;

            Vector3 mouse = Input.mousePosition;
            var guiPoint = new Vector2(mouse.x, Screen.height - mouse.y);

            if (CloseButtonRect().Contains(guiPoint))
            {
                Close();
                return;
            }
            if (SettingsButtonRect().Contains(guiPoint))
                StartCapture();
        }

        private static void StartCapture()
        {
            _capturing = true;
            _captureNotBefore = Time.unscaledTime + CaptureDelaySeconds;
        }

        private static void Close()
        {
            _visible = false;
            _capturing = false;
        }

        // 捕获「任意键盘键或鼠标键」。返回 false 表示本帧没有有效按键。
        private static bool TryCapture(out KeyCode captured)
        {
            for (int i = 0; i <= 6; i++)
            {
                if (Input.GetMouseButtonDown(i))
                {
                    captured = KeyCode.Mouse0 + i;
                    return true;
                }
            }

            for (int i = 0; i < AllKeys.Length; i++)
            {
                KeyCode key = AllKeys[i];
                if (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6)
                    continue;
                if (Input.GetKeyDown(key))
                {
                    captured = key;
                    return true;
                }
            }

            captured = KeyCode.None;
            return false;
        }

        // ---------------------------------------------------------------- 布局

        private static Rect PanelRect() =>
            new Rect((Screen.width - PanelWidth) / 2f, PanelTop, PanelWidth, PanelHeight);

        private static float ButtonWidth() => (PanelWidth - 48f - ButtonGap) / 2f;

        private static Rect SettingsButtonRect()
        {
            Rect panel = PanelRect();
            return new Rect(panel.x + 24f, panel.y + 80f, ButtonWidth(), ButtonHeight);
        }

        private static Rect CloseButtonRect()
        {
            Rect panel = PanelRect();
            return new Rect(panel.x + 24f + ButtonWidth() + ButtonGap, panel.y + 80f,
                ButtonWidth(), ButtonHeight);
        }

        // ---------------------------------------------------------------- 绘制

        internal static void OnGUI()
        {
            if (!_visible && !_capturing)
                return;

            try
            {
                EnsureResources();

                GUI.depth = -1000; // 数值越小越靠上层

                if (_capturing)
                    DrawCaptureOverlay();
                else
                    DrawPanel();
            }
            catch (Exception ex)
            {
                if (_errorLogs++ >= MaxErrorLogs)
                    return;
                Debug.Log("[ProbablyMouseTweaks][UI] 绘制异常(" + _errorLogs + "): " + ex);
            }
        }

        private static void DrawPanel()
        {
            Rect panel = PanelRect();
            GUI.Box(panel, string.Empty);

            GUI.Label(new Rect(panel.x + 24f, panel.y + 16f, PanelWidth - 48f, 26f),
                "ProbablyMouseTweaks 键位设置", _titleStyle);

            GUI.Label(new Rect(panel.x + 24f, panel.y + 46f, PanelWidth - 48f, 22f),
                "当前触发键：" + ModSettings.TriggerKey, _infoStyle);

            // 只用 GUI.Button 画外观；点击由 Tick() 里的命中检测负责，不取返回值。
            GUI.Button(SettingsButtonRect(), "设置触发键");
            GUI.Button(CloseButtonRect(), "关闭本面板");
        }

        private static void DrawCaptureOverlay()
        {
            // 用「皮肤自带的 box 纹理 + GUI.color 相乘着色」实现全屏淡化：
            //   浅色纹理 × (0,0,0,0.72) = 纯黑、72% 不透明。
            Color previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.Label(new Rect(0f, 0f, Screen.width, Screen.height), string.Empty, _dimStyle);
            GUI.color = previous;

            GUI.Label(new Rect(0f, Screen.height / 2f - 24f, Screen.width, 48f),
                "按下按键或者鼠标键设置触发键位", _centerStyle);
        }

        // ---------------------------------------------------------------- 资源

        private static void EnsureResources()
        {
            if (_centerStyle != null)
                return;

            _dimStyle = new GUIStyle(GUI.skin.box);

            _centerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 24,
                fontStyle = FontStyle.Bold,
            };
            _centerStyle.normal.textColor = Color.white;

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
            };

            _infoStyle = new GUIStyle(GUI.skin.label) { fontSize = 15 };
        }
    }
}
