using MelonLoader;

namespace ProbablyMouseTweaks.Core
{
    internal static class LogMsg
    {
        public static void Out(string message)
        {
            MelonLogger.Msg("[ProbablyMouseTweaks] " + message);
        }
    }
}
