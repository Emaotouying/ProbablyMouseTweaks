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
            ModSettings.Initialize(manifest.ID);
            _log.Log("[INIT] 初始化完成");
        }

        public void OnEnable()
        {
            Targeting.GridPlacementSearch.ResetCompatibility();
            Targeting.GridInventoryIndex.Reset();
            ModHook.OnGameLoadedInit += Targeting.GridInventoryIndex.BeginLoad;
            ModHook.OnGameLoadedLate += Targeting.GridPlacementSearch.WarmCompatibility;
            ModHook.OnGameLoadedLate += Targeting.GridInventoryIndex.EndLoad;
            // 每帧 / IMGUI 需要常驻组件（主菜单阶段创建，跨场景保留）。
            _host = new GameObject("ProbablyMouseTweaks");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _host.AddComponent<ModRuntime>();
        }

        public void OnDisable()
        {
            ModHook.OnGameLoadedLate -= Targeting.GridPlacementSearch.WarmCompatibility;
            ModHook.OnGameLoadedInit -= Targeting.GridInventoryIndex.BeginLoad;
            ModHook.OnGameLoadedLate -= Targeting.GridInventoryIndex.EndLoad;
            Targeting.GridInventoryIndex.Reset();
            UnityEngine.Object.Destroy(_host);
        }
    }

    // 每帧与 IMGUI 入口（替代 MelonMod.OnUpdate / OnGUI）。
    public class ModRuntime : MonoBehaviour
    {
        // 面板控件均使用固定 Rect，无需 Unity 为每次 GUI 事件准备自动布局。
        private void Awake() => useGUILayout = false;

        private void Update() => UI.KeyBindPanel.Tick();
        private void LateUpdate() => Targeting.GridInventoryIndex.Work(System.Diagnostics.Stopwatch.Frequency / 5000);

        private void OnGUI() => UI.KeyBindPanel.OnGUI();
    }
}
