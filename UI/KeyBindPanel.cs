using System;
using ProbablyMouseTweaks.Core;
using UnityEngine;

namespace ProbablyMouseTweaks.UI
{
    internal static class KeyBindPanel
    {
        private enum Binding { None, Panel, Trigger }
        private static readonly KeyCode[] Keys = (KeyCode[])Enum.GetValues(typeof(KeyCode));
        private static readonly Color32 Keycap = new Color32(72, 74, 77, 255);
        private static readonly Color32 Recording = new Color32(91, 93, 96, 255);
        private static readonly Color32 KeyText = new Color32(240, 240, 238, 255);
        private static string _gearId;
        private static string _panelId;
        private static CustomUIWindow _gear;
        private static CustomUIWindow _panel;
        private static Binding _capture;
        private static bool _bindingConflict;
        private static int _captureFrame;
        private static int _consumedFrame = -1;
        private static float _nextGearCheck;

        internal static void Initialize(string modId)
        {
            _gearId = ModConfigWindow.WINDOW_ID_PREFIX + modId;
            _panelId = modId + ".keybindings";
        }

        internal static bool IsBlockingInput => _panel?.IsVisible == true || BlacklistWindow.IsOpen ||
            _consumedFrame == Time.frameCount || KeyBindHelper.SuppressHotkeys;

        internal static void Tick()
        {
            if (Time.unscaledTime >= _nextGearCheck)
            {
                _nextGearCheck = Time.unscaledTime + 0.15f;
                InstallLauncher();
            }
            if (KeyBindHelper.SuppressHotkeys) return;
            if (_panel?.IsVisible != true)
            {
                if (Input.GetKeyDown(ModSettings.SettingsKey)) Open();
                return;
            }
            if (_capture != Binding.None)
            {
                if (_captureFrame != Time.frameCount && Input.anyKeyDown) CaptureKey();
                return;
            }
            if (_consumedFrame == Time.frameCount) return;
            bool editingWithMouse = ModSettings.SettingsKey == KeyCode.Mouse0 &&
                RectTransformUtility.RectangleContainsScreenPoint(_panel.Rect, Input.mousePosition);
            if (Input.GetKeyDown(KeyCode.Escape) || (!editingWithMouse && Input.GetKeyDown(ModSettings.SettingsKey)))
                Close();
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                StartCapture(Binding.Trigger);
        }

        // ModConfig has no action entry. Rebuild only this mod's content with the public UI builder.
        private static void InstallLauncher()
        {
            var manager = CustomUIManager.Instance;
            if (manager == null || _gear?.IsAlive == true) return;
            var gear = manager.GetWindow(_gearId);
            if (gear?.IsVisible != true) return;
            _gear = gear;
            CustomUIBuilder.ClearContainer(gear.ContentRoot);
            var builder = new CustomUIBuilder(manager, gear);
            builder.SetSize(400, 200).BeginColumn(8f, TextAnchor.MiddleCenter);
            builder.BeginRow(0f, TextAnchor.MiddleCenter);
            builder.AddButton(ModSettings.Text("open_settings"), () => { gear.Close(); Open(); }, "launcher");
            builder.Last.SetPreferredSize(224, 42);
            builder.End();
            builder.BeginRow(0f, TextAnchor.MiddleCenter);
            builder.AddButton(ModSettings.Text("blacklist_title"), () => { gear.Close(); BlacklistWindow.Open(); }, "blacklist_launcher");
            builder.Last.SetPreferredSize(150, 34);
            builder.End();
            builder.End();
            CustomUIBuilder.RebuildLayout(gear.ContentRoot);
        }

        private static void Open()
        {
            var manager = CustomUIManager.Instance;
            if (manager == null) return;
            if (_panel?.IsVisible == true)
            {
                _panel.BringToFront();
                return;
            }
            var builder = manager.CreateWindow(_panelId, ModSettings.Text("panel_title"), "overlay", manager.optionUIPrefab)
                .UseMetaPrefabs().SetSize(380, 250).Center().SetCloseOnEscape(false)
                .OnClose(() => { _panel = null; _capture = Binding.None; _consumedFrame = Time.frameCount; });
            builder.BeginColumn(8f, TextAnchor.MiddleCenter);
            AddBinding(builder, "panel_binding", Binding.Panel);
            AddBinding(builder, "trigger_binding", Binding.Trigger);
            builder.BeginRow(12f, TextAnchor.MiddleCenter);
            builder.AddButton(ModSettings.Text("blacklist_title"), () => { Close(); BlacklistWindow.Open(); }, "blacklist_entry");
            builder.Last.SetPreferredSize(180, 32);
            builder.End();
            builder.AddLabel("", "hint").End();
            _panel = builder.Show();
            Refresh();
            _consumedFrame = Time.frameCount;
        }

        private static void AddBinding(CustomUIBuilder builder, string label, Binding binding)
        {
            builder.BeginRow(12f, TextAnchor.MiddleLeft).AddLabel(ModSettings.Text(label), label).AddFlexibleSpace()
                .AddButton("", () => StartCapture(binding), binding.ToString());
            builder.Last.SetPreferredSize(144, 34);
            builder.End();
        }

        internal static void RefreshLanguage(UnityEngine.Localization.Locale locale)
        {
            if (_gear?.IsAlive == true)
                _gear.Get("launcher").SetText(ModSettings.Text("open_settings"));
            if (_panel?.IsAlive != true) return;
            _panel.SetTitle(ModSettings.Text("panel_title"));
            _panel.Get("panel_binding").SetText(ModSettings.Text("panel_binding"));
            _panel.Get("trigger_binding").SetText(ModSettings.Text("trigger_binding"));
            _panel.Get("blacklist_entry").SetText(ModSettings.Text("blacklist_title"));
            Refresh();
        }

        private static void Refresh()
        {
            SetKeyLabel(Binding.Panel, ModSettings.SettingsKey);
            SetKeyLabel(Binding.Trigger, ModSettings.TriggerKey);
            string hint = _capture == Binding.None ? "edit_hint" : _bindingConflict ? "binding_conflict" : "cancel_hint";
            _panel.Get("hint").SetText(ModSettings.Text(hint));
        }

        private static void SetKeyLabel(Binding binding, KeyCode key)
        {
            bool recording = binding == _capture;
            _panel.Get(binding.ToString()).SetText(recording ? ModSettings.Text("capture_prompt") : KeyBindHelper.KeyName(key))
                .SetImageColor(recording ? Recording : Keycap).SetTextColor(KeyText);
        }

        private static void StartCapture(Binding binding)
        {
            if (_consumedFrame == Time.frameCount) return;
            _capture = binding;
            _bindingConflict = false;
            _captureFrame = Time.frameCount;
            Refresh();
        }

        private static void CaptureKey()
        {
            if (!Input.GetKeyDown(KeyCode.Escape))
            {
                KeyCode key = KeyCode.None;
                foreach (var candidate in Keys)
                {
                    if (candidate != KeyCode.None && Input.GetKeyDown(candidate))
                    {
                        key = candidate;
                        break;
                    }
                }
                if (key == KeyCode.None) return;
                if (key == (_capture == Binding.Panel ? ModSettings.TriggerKey : ModSettings.SettingsKey))
                {
                    _bindingConflict = true;
                    Refresh();
                    return;
                }
                if (_capture == Binding.Panel) ModSettings.SettingsKey = key;
                else ModSettings.TriggerKey = key;
            }
            _capture = Binding.None;
            _consumedFrame = Time.frameCount;
            Refresh();
        }

        private static void Close() => _panel?.Close();

        internal static void Disable()
        {
            Close();
            if (_gear?.IsAlive == true) _gear.Close();
            _gear = null;
        }
    }
}
