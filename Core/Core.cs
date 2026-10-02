using System;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(ProbablyMouseTweaks.Core.Core), "ProbablyMouseTweaks", "1.1.0", "ZhiGeBaiShui")]
[assembly: MelonGame]

namespace ProbablyMouseTweaks.Core
{
    internal class Core : MelonMod
    {
        public override void OnInitializeMelon()
        {
            try
            {
                ModConfig.Initialize();
                PatchRegistry.RegisterAll();
                HarmonyLib.Harmony.CreateAndPatchAll(typeof(Core).Assembly);
                LogMsg.Out("[INIT] 初始化完成");
            }
            catch (Exception ex)
            {
                LogMsg.Out("Initialization error: " + ex);
            }
        }

        // 逐帧处理键位设置界面的输入（Home 呼出、按键捕获）。
        public override void OnUpdate() => UI.KeyBindPanel.Tick();

        // 键盘触发键的轮询检测。
        // 游戏只为 keyListeners 里的按键派发 OnEventPress，键盘键不在其中，
        // 故这里在帧末（晚于游戏自身的处理）补一次检测。
        public override void OnLateUpdate() => RightClickVanillaDrop.RightClickVanillaDrop.Poll();

        // 键位设置界面的绘制。异常兜底在 KeyBindPanel 内部，这里不重复处理。
        public override void OnGUI() => UI.KeyBindPanel.OnGUI();

        public override void OnSceneWasLoaded(int buildIndex, string sceneName) =>
            RightClickVanillaDrop.Registration.Reset();

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName) =>
            RightClickVanillaDrop.Registration.Reset();

        public override void OnDeinitializeMelon() => RightClickVanillaDrop.Registration.Reset();
    }
}
