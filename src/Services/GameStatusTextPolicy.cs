namespace UltraPlusModManager.Services
{
    public static class GameStatusTextPolicy
    {
        public static string GetStatusText(
            bool isRunning,
            bool hasActiveExtensions,
            bool isUltraPlusMissing)
        {
            if (!isRunning) return "Not Running";
            if (hasActiveExtensions) return "Running - U+ Extensions Active";
            if (isUltraPlusMissing) return "Running - U+ not detected";
            return "Running";
        }

        public static string GetStatusColor(
            bool isRunning,
            bool isUltraPlusMissing)
        {
            if (!isRunning) return "#808080";
            if (isUltraPlusMissing) return "#FFA500";
            return "#00AA00";
        }
    }
}