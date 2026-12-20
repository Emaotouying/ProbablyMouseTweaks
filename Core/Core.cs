using UnityEngine;

namespace ProbablyMouseTweaks.Core
{
    // 官方 mod 入口（Mono 版）。Init / OnEnable / OnDisable 在主菜单阶段运行。
    public class ModEntry : IMod
    {
        private ModLog _log;
        private GameObject _host;

        public void Init(ModManifest manifest)
        {
            _log = new ModLog(manifest);
            UI.KeyBindPanel.Initialize(manifest.ID);
            UI.BlacklistWindow.Initialize(manifest.ID);
            ModSettings.Initialize(manifest.ID);
            UserBlacklist.Initialize(manifest.ID);
            _log.Log("[INIT] 初始化完成");
        }

        public void OnEnable()
        {
            UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged += UI.KeyBindPanel.RefreshLanguage;
            Targeting.GridPlacementSearch.ResetCompatibility();
            Targeting.GridInventoryIndex.Reset();
            ModHook.OnGameLoadedInit += Targeting.GridInventoryIndex.BeginLoad;
            ModHook.OnGameLoadedLate += Targeting.GridPlacementSearch.WarmCompatibility;
            ModHook.OnGameLoadedLate += Targeting.GridInventoryIndex.EndLoad;
            // 输入与网格缓存使用跨场景的常驻组件。
            _host = new GameObject("ProbablyMouseTweaks");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _host.AddComponent<ModRuntime>();
        }

        public void OnDisable()
        {
            UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocaleChanged -= UI.KeyBindPanel.RefreshLanguage;
            UI.KeyBindPanel.Disable();
            ModHook.OnGameLoadedLate -= Targeting.GridPlacementSearch.WarmCompatibility;
            ModHook.OnGameLoadedInit -= Targeting.GridInventoryIndex.BeginLoad;
            ModHook.OnGameLoadedLate -= Targeting.GridInventoryIndex.EndLoad;
            Targeting.GridInventoryIndex.Reset();
            UnityEngine.Object.Destroy(_host);
        }
    }

    // 每帧处理输入和网格缓存。
    public class ModRuntime : MonoBehaviour
    {
        private void Update()
        {
            UI.KeyBindPanel.Tick();
            ToolPicker.Tick();
        }
        private void LateUpdate() => Targeting.GridInventoryIndex.Work(System.Diagnostics.Stopwatch.Frequency / 5000);
    }
}
