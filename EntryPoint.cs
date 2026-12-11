using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Razorwing.Framework.IO.Stores;
using Razorwing.Framework.Logging;
using Terraria.HighFPS.Razorwing.Overrides;

namespace Terraria.HighFPS
{
    internal class EntryPoint
    {
        private static void Main(string[] args)
        {
            try
            {
                try
                {
                    Console.Title = "Terraria.HighFPS";
                }
                catch
                {
                }

                Logger.GameIdentifier = "Terraria";
                Logger.VersionIdentifier = "1.4.6.1";
                Logger.Log("Loading store...");
                Entry.Storage = new ModStorage(@"HighFPS");
                Entry.Store = new ResourceStore<byte[]>(new StorageBackedResourceStore(Entry.Storage));

                Logger.Storage = Entry.Storage;
                Logger.Level = LogLevel.Debug;

                Logger.Log("Start pre loading assemblies..");
                AppDomain.CurrentDomain.AssemblyResolve += LoaderDelegate;

                // Force load Newtonsoft.Json to memory
                Logger.Log("Force loading Newtonsoft.Json...");
                string text = Array.Find(typeof(Program).Assembly.GetManifestResourceNames(),
                    element => element.EndsWith("Newtonsoft.Json.dll"));
                Assembly result;
                using (Stream manifestResourceStream = typeof(Program).Assembly.GetManifestResourceStream(text))
                {
                    byte[] array = new byte[manifestResourceStream.Length];
                    manifestResourceStream.Read(array, 0, array.Length);
                    result = AppDomain.CurrentDomain.Load(array);
                }

                string s = (string)Reflect.InvokeS(result, "Newtonsoft.Json.JsonConvert",
                    "SerializeObject", new object[]
                    {
                        new List<string> { "Terraria.HighFPS", "v1.0.0" }
                    });
                Console.WriteLine(s);
                Logger.Log("Done! Registering initializer...");

                Program.LaunchParameters = Utils.ParseArguements(args);
                Program.SavePath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "My Games",
                    "Terraria");

                Terraria.Main.OnEngineLoad += Entry.Initialise;

                Logger.Log("Running game...");
                TerrariaM.WindowsLaunch.MainW(args);
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                Console.ReadKey();
            }
        }

        private static Assembly LoaderDelegate(object sender, ResolveEventArgs sargs)
        {
            string resourceName = new AssemblyName(sargs.Name).Name + ".dll";
            string resourcePath = Array.Find(
                typeof(Program).Assembly.GetManifestResourceNames(),
                element => element.EndsWith(resourceName));

            if (resourcePath == null)
                return null;

            using (Stream manifestResourceStream = typeof(Program).Assembly.GetManifestResourceStream(resourcePath))
            {
                byte[] array = new byte[manifestResourceStream.Length];
                manifestResourceStream.Read(array, 0, array.Length);
                Assembly loaded = Assembly.Load(array);
                Logger.Log($"Loaded {loaded.FullName}");
                return loaded;
            }
        }
    }
}
