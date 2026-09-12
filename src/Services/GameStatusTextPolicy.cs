namespace UltraPlusModManager.Services
{
    public static class GameStatusTextPolicy
    {
        public static string GetStatusText(
            bool isRunning,
            bool hasActiveExtensions,
            bool isUltraPlusMissing,
            bool hasLogReadError = false)
        {
            if (!isRunning) return "Not Running";
            if (hasLogReadError) return "Running - Unable to read UE4SS log";
            if (hasActiveExtensions) return "Running - U+ Extensions Active";
            if (isUltraPlusMissing) return "Running - U+ not detected";
            return "Running";
        }

        public static string GetStatusColor(
            bool isRunning,
            bool isUltraPlusMissing,
            bool hasLogReadError = false)
        {
            if (!isRunning) return "#808080";
            if (isUltraPlusMissing || hasLogReadError) return "#FFA500";
            return "#00AA00";
        }
    }
}