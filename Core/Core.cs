using System;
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
                // 必须写全名 HarmonyLib.Harmony —— MelonMod 基类上有个同名的 Harmony 实例属性
                // （已标记 Obsolete）会把类型名遮住，简写成 Harmony. 会被解析成那个属性。
                HarmonyLib.Harmony.CreateAndPatchAll(typeof(Core).Assembly);
                MelonLogger.Msg("[INIT] 初始化完成");
            }
            catch (Exception ex)
            {
                MelonLogger.Msg("初始化失败: " + ex);
            }
        }

        // 逐帧处理：键位设置界面的输入（Home 呼出、按键捕获）+ 工具刷（按住左键移动连续作用）。
        public override void OnUpdate()
        {
            UI.KeyBindPanel.Tick();
            Targeting.ToolBrush.Tick();
        }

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
