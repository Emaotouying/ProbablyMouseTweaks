using ProbablyMouseTweaks.RightClickVanillaDrop;

namespace ProbablyMouseTweaks.Core
{
    internal static class PatchRegistry
    {
        public static void RegisterAll()
        {
            Registration.Register();
        }
    }
}
