namespace UltraPlusModManager.Models
{
    public class GameAddon
    {
        public string Name { get; set; }
        public string FileName { get; set; }
        public string Description { get; set; }
        public bool IsInstalled { get; set; }
        public string InstalledVersion { get; set; }
    }
}