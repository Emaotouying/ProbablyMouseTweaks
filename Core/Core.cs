using System;
using MelonLoader;

[assembly: MelonInfo(typeof(JacksonPerks.Core.Core), "JacksonPerks", "1.1.0", "Jackson")]
[assembly: MelonGame]

namespace JacksonPerks.Core
{
    internal class Core : MelonMod
    {
        public override void OnInitializeMelon()
        {
            try
            {
                PatchRegistry.RegisterAll();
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
