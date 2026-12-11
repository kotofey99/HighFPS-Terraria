using System;
using System.IO;
using System.Text;
using Terraria.Enums;

namespace Terraria.HighFPS
{
    /// <summary>
    /// Reads and persists FPS limit and V-Sync settings in Fpsconfig.ini next to Terraria.HighFPS.exe,
    /// and applies frame-rate parameters without resetting the DirectX graphics device.
    /// </summary>
    internal static class HighFPSController
    {
        public static int TargetFps { get; private set; } = 60;
        public static bool VSyncEnabled { get; private set; } = true;

        private static readonly int[] FpsPresets = { 60, 90, 120, 144, 165, 240, 0 };
        private static int lastAppliedFps = 60;

        public static string ConfigFilePath =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fpsconfig.ini");

        public static void InitializeConfig()
        {
            LoadFromIni();
            lastAppliedFps = TargetFps;
            ApplyFpsSettings();
            Console.WriteLine($"[HighFPS][Config] Fpsconfig.ini loaded: TargetFPS={(TargetFps <= 0 ? "Max" : TargetFps.ToString())}, VSync={VSyncEnabled}");
        }

        private static void LoadFromIni()
        {
            string path = ConfigFilePath;
            TargetFps = 60;
            VSyncEnabled = true;

            if (!File.Exists(path))
            {
                SaveToIni();
                Console.WriteLine($"[HighFPS][Config] Created default config at: {path}");
                return;
            }

            try
            {
                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                        continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                        continue;

                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();

                    if (key.Equals("TargetFPS", StringComparison.OrdinalIgnoreCase))
                    {
                        if (value.Equals("Max", StringComparison.OrdinalIgnoreCase) ||
                            value.Equals("Макс", StringComparison.OrdinalIgnoreCase))
                        {
                            TargetFps = 0;
                        }
                        else if (int.TryParse(value, out int parsedFps) && Array.IndexOf(FpsPresets, parsedFps) >= 0)
                        {
                            TargetFps = parsedFps;
                        }
                    }
                    else if (key.Equals("VSync", StringComparison.OrdinalIgnoreCase))
                    {
                        if (bool.TryParse(value, out bool parsedVsync))
                        {
                            VSyncEnabled = parsedVsync;
                        }
                        else if (value == "1")
                        {
                            VSyncEnabled = true;
                        }
                        else if (value == "0")
                        {
                            VSyncEnabled = false;
                        }
                    }
                }

                if (TargetFps != 60 && VSyncEnabled)
                {
                    VSyncEnabled = false;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HighFPS][Config] Failed to read Fpsconfig.ini: {ex.Message}");
            }
        }

        private static void SaveToIni()
        {
            try
            {
                string content =
                    $"TargetFPS={TargetFps}{Environment.NewLine}" +
                    $"VSync={(VSyncEnabled ? "true" : "false")}{Environment.NewLine}";
                File.WriteAllText(ConfigFilePath, content, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HighFPS][Config] Failed to write Fpsconfig.ini: {ex.Message}");
            }
        }

        public static void CycleTargetFps(bool forward)
        {
            int idx = Array.IndexOf(FpsPresets, TargetFps);
            if (idx < 0)
                idx = 0;

            idx = forward
                ? (idx + 1) % FpsPresets.Length
                : (idx - 1 + FpsPresets.Length) % FpsPresets.Length;

            SetTargetFps(FpsPresets[idx]);
        }

        public static void ToggleVSync()
        {
            VSyncEnabled = !VSyncEnabled;
            ApplyFpsSettings();
            SaveToIni();
            Console.WriteLine($"[HighFPS][FPS] V-Sync: {(VSyncEnabled ? "On" : "Off")} | FrameSkip={Main.FrameSkipMode} | FixedStep={Main.instance?.IsFixedTimeStep}");
        }

        public static void SetTargetFps(int fps)
        {
            if (TargetFps == fps && lastAppliedFps == fps)
                return;

            TargetFps = fps;
            lastAppliedFps = fps;

            if (fps != 60)
            {
                VSyncEnabled = false;
            }

            ApplyFpsSettings();
            SaveToIni();

            string label = fps <= 0 ? "Max (uncapped)" : $"{fps} FPS";
            Console.WriteLine($"[HighFPS][FPS] TargetFPS={label} | VSync={VSyncEnabled} | FrameSkip={Main.FrameSkipMode} | FixedStep={Main.instance?.IsFixedTimeStep}");
        }

        public static void ApplyFpsSettings()
        {
            if (Main.instance == null)
                return;

            if (TargetFps == 60 && VSyncEnabled)
            {
                Main.FrameSkipMode = FrameSkipMode.On;
                Main.instance.IsFixedTimeStep = true;
                Main.instance.TargetElapsedTime = TimeSpan.FromTicks(166667);
            }
            else
            {
                // Keep SynchronizeWithVerticalRetrace untouched at runtime so Main.SetDisplayMode
                // does not invoke GraphicsDeviceManager.ApplyChanges() and dispose RenderTarget2D.
                Main.FrameSkipMode = FrameSkipMode.Off;
                Main.instance.IsFixedTimeStep = false;
                Main.instance.InactiveSleepTime = TimeSpan.Zero;
            }
        }

        public static void Update()
        {
            IngameOptionsHook.EnsureInstalled();
        }
    }
}
