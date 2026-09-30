using System;
using HarmonyLib;
using MelonLoader;

[assembly: MelonInfo(typeof(ProbablyMouseTweaks.Core.Core), "ProbablyMouseTweaks", "1.1.0", "Jackson")]
[assembly: MelonGame]

namespace ProbablyMouseTweaks.Core
{
    internal class Core : MelonMod
    {
        public override void OnInitializeMelon()
        {
            try
            {
                PatchRegistry.RegisterAll();
                HarmonyLib.Harmony.CreateAndPatchAll(typeof(Core).Assembly);
            }
            catch (Exception ex)
            {
                LogMsg.Out("Initialization error: " + ex);
            }
        }

        public override void OnLateUpdate() => RightClickVanillaDrop.Registration.LateUpdate();

        public override void OnSceneWasLoaded(int buildIndex, string sceneName) =>
            RightClickVanillaDrop.Registration.Reset();

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName) =>
            RightClickVanillaDrop.Registration.Reset();

        public override void OnDeinitializeMelon() => RightClickVanillaDrop.Registration.Reset();
    }
}
