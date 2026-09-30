using System;
using MelonLoader;

[assembly: MelonInfo(typeof(JacksonPerks.Core.Core), "JacksonPerks", "1.0.0", "Jackson")]
[assembly: MelonGame]

namespace JacksonPerks.Core
{
    internal class Core : MelonMod
    {
        public override void OnInitializeMelon()
        {
            Console.WriteLine("[JACKSON-PERKS] ===== OnInitializeMelon 进入 =====");
            try
            {
                LogMsg.Out("Mod 初始化开始");
            }
            catch (Exception ex) { Console.WriteLine("[JACKSON-PERKS] LogMsg ERR: " + ex); }
            try
            {
                PatchRegistry.ApplyAll((HarmonyLib.Harmony)this.HarmonyInstance);
            }
            catch (Exception ex) { Console.WriteLine("[JACKSON-PERKS] ApplyAll ERR: " + ex); }
            try
            {
                LogMsg.Out("Mod 初始化完成");
            }
            catch (Exception ex) { Console.WriteLine("[JACKSON-PERKS] LogMsg2 ERR: " + ex); }
            Console.WriteLine("[JACKSON-PERKS] ===== OnInitializeMelon 离开 =====");
        }
    }
}

