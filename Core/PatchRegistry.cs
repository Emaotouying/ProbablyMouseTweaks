using JacksonPerks.RightClickVanillaDrop;

namespace JacksonPerks.Core
{
    internal static class PatchRegistry
    {
        public static void RegisterAll()
        {
            Registration.Register();
        }
    }
}
