namespace UltraPlusModManager.Services
{
    public interface ISettingNameOverrideService
    {
        string GetDisplayName(string settingKey);
        void Reload();
    }
}