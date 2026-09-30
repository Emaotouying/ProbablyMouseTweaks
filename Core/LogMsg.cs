using MelonLoader;

namespace JacksonPerks.Core
{
    internal static class LogMsg
    {
        public static void Out(string message)
        {
            MelonLogger.Msg("[JacksonPerks] " + message);
        }
    }
}
