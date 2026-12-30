#nullable enable
using System;
using System.Runtime.InteropServices;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Fast, zero-dependency GPU vendor detection using Win32 EnumDisplayDevicesW,
    /// replacing WMI (System.Management + System.CodeDom).
    /// </summary>
    public static class GpuDetector
    {
        private static readonly Lazy<bool> CachedHasNvidiaGpu = new(DetectNvidiaGpu);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICEW
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevicesW(
            string? lpDevice,
            uint iDevNum,
            ref DISPLAY_DEVICEW lpDisplayDevice,
            uint dwFlags);

        public static bool HasNvidiaGpu() => CachedHasNvidiaGpu.Value;

        private static bool DetectNvidiaGpu()
        {
            if (!OperatingSystem.IsWindows()) return false;

            try
            {
                var size = Marshal.SizeOf<DISPLAY_DEVICEW>();
                var device = new DISPLAY_DEVICEW { cb = size };
                for (uint index = 0; EnumDisplayDevicesW(null, index, ref device, 0); index++)
                {
                    if ((device.DeviceID?.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase) == true) ||
                        (device.DeviceString?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) == true))
                    {
                        return true;
                    }

                    device = new DISPLAY_DEVICEW { cb = size };
                }
            }
            catch
            {
                // Ignore display enumeration errors and report false.
            }

            return false;
        }
    }
}
