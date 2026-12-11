using Microsoft.Xna.Framework;
using Razorwing.Framework.IO.Stores;
using Razorwing.Framework.Logging;
using Razorwing.Framework.Platform;

namespace Terraria.HighFPS
{
    public static class Entry
    {
        internal static DesktopStorage Storage { get; set; }
        internal static ResourceStore<byte[]> Store { get; set; }

        public static void Initialise()
        {
            Logger.Log("Initializing Terraria.HighFPS...");
            Main.OnTickForInternalCodeOnly += Update;
            Main.OnPreDraw += OnPreDraw;
            IngameOptionsHook.EnsureInstalled();
            Main.versionNumber = "Terraria.HighFPS v1.0.0\n" + Main.versionNumber;

            HighFPSController.InitializeConfig();
            Logger.Log("Terraria.HighFPS initialization finished.");
        }

        private static void OnPreDraw(GameTime gameTime)
        {
            IngameOptionsHook.EnsureInstalled();
        }

        private static void Update()
        {
            HighFPSController.Update();
        }
    }
}
