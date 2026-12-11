using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.Localization;
using Terraria.UI.Gamepad;

namespace Terraria.HighFPS
{
    /// <summary>
    /// Hooks IngameOptions.DrawRightSide, Main.DrawMenu, and Main.DrawVersionNumber
    /// to render "Лимит FPS" and "V-Sync" natively inside both Video Settings screens.
    /// </summary>
    internal static unsafe class IngameOptionsHook
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr lpAddress, UIntPtr dwSize, uint flNewProtect, out uint lpflOldProtect);

        private const uint PAGE_EXECUTE_READWRITE = 0x40;

        private struct DetourPatch
        {
            public byte* TargetPtr;
            public byte SavedOp;
            public int SavedRel;
            public int HookRel;
            public Delegate PinnedDelegate;

            public void Write()
            {
                TargetPtr[0] = 0xE9;
                *(int*)(TargetPtr + 1) = HookRel;
            }

            public void Restore()
            {
                TargetPtr[0] = SavedOp;
                *(int*)(TargetPtr + 1) = SavedRel;
            }
        }

        private delegate bool DrawRightSideDelegate(
            SpriteBatch sb, string txt, int i,
            Vector2 anchor, Vector2 offset,
            float scale, float colorScale, Color over);

        private delegate void DrawMenuDelegate(Main self, GameTime gameTime);
        private delegate void DrawVersionNumberDelegate(Color menuColor, float upBump);
        private delegate void StaticVoidDelegate();

        private static bool installed;
        private static DetourPatch drawRightSidePatch;
        private static DetourPatch drawMenuPatch;
        private static DetourPatch drawVersionPatch;
        private static DetourPatch updateCloudsPatch;
        private static DetourPatch updateStarsPatch;
        private static Action<Main, GameTime> origDrawMenu;
        private static Action<Color, float> origDrawVersionNumber;
        private static Action<LocalizedText, string> setLocalizedTextValue;

        private const double MenuFixedStep = 1.0 / 60.0;
        private static readonly Stopwatch menuClock = Stopwatch.StartNew();
        private static double lastMenuClockSeconds;
        private static double menuAnimAccumulator;
        private static bool allowMenuAnimTick = true;

        private static string savedBackMenuText;
        private static int mainMenuHoverIndex = -1;
        private static int prevMainMenuHoverIndex = -1;
        private static readonly float[] mainMenuScale = { 0f, 0f, 0f };

        public static void EnsureInstalled()
        {
            if (installed)
                return;

            try
            {
                var drsOrig = typeof(IngameOptions).GetMethod("DrawRightSide");
                var drsHook = typeof(IngameOptionsHook).GetMethod(
                    nameof(HookedDrawRightSide),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

                var dmOrig = typeof(Main).GetMethod(
                    "DrawMenu",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var dmHook = typeof(IngameOptionsHook).GetMethod(
                    nameof(HookedDrawMenu),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

                var dvnOrig = typeof(Main).GetMethod(
                    "DrawVersionNumber",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var dvnHook = typeof(IngameOptionsHook).GetMethod(
                    nameof(HookedDrawVersionNumber),
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

                if (drsOrig == null || drsHook == null || dmOrig == null || dmHook == null || dvnOrig == null || dvnHook == null)
                {
                    Console.WriteLine("[HighFPS][VideoMenu] Не найдены целевые методы для хуков");
                    return;
                }

                origDrawMenu = (Action<Main, GameTime>)Delegate.CreateDelegate(typeof(Action<Main, GameTime>), dmOrig);
                origDrawVersionNumber = (Action<Color, float>)Delegate.CreateDelegate(typeof(Action<Color, float>), dvnOrig);

                var setValMethod = typeof(LocalizedText).GetMethod(
                    "SetValue",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (setValMethod != null)
                {
                    setLocalizedTextValue = (Action<LocalizedText, string>)Delegate.CreateDelegate(typeof(Action<LocalizedText, string>), setValMethod);
                }

                drawRightSidePatch = InstallDetour<DrawRightSideDelegate>(drsOrig, drsHook, HookedDrawRightSide);
                drawMenuPatch = InstallDetour<DrawMenuDelegate>(dmOrig, dmHook, HookedDrawMenu);
                drawVersionPatch = InstallDetour<DrawVersionNumberDelegate>(dvnOrig, dvnHook, HookedDrawVersionNumber);

                var ucOrig = typeof(Cloud).GetMethod("UpdateClouds", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var ucHook = typeof(IngameOptionsHook).GetMethod(nameof(HookedUpdateClouds), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (ucOrig != null && ucHook != null)
                {
                    updateCloudsPatch = InstallDetour<StaticVoidDelegate>(ucOrig, ucHook, HookedUpdateClouds);
                }

                var usOrig = typeof(Star).GetMethod("UpdateStars", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var usHook = typeof(IngameOptionsHook).GetMethod(nameof(HookedUpdateStars), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                if (usOrig != null && usHook != null)
                {
                    updateStarsPatch = InstallDetour<StaticVoidDelegate>(usOrig, usHook, HookedUpdateStars);
                }

                installed = true;
                Console.WriteLine("[HighFPS][VideoMenu] Хуки для меню Видео (Главное меню + IngameOptions) установлены");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HighFPS][VideoMenu] Ошибка установки хуков: {ex}");
            }
        }

        private static DetourPatch InstallDetour<TDel>(
            System.Reflection.MethodInfo origMethod,
            System.Reflection.MethodInfo hookMethod,
            TDel pinned) where TDel : Delegate
        {
            RuntimeHelpers.PrepareMethod(origMethod.MethodHandle);
            RuntimeHelpers.PrepareMethod(hookMethod.MethodHandle);

            IntPtr origAddr = origMethod.MethodHandle.GetFunctionPointer();
            IntPtr hookAddr = hookMethod.MethodHandle.GetFunctionPointer();

            if (!VirtualProtect(origAddr, (UIntPtr)16, PAGE_EXECUTE_READWRITE, out _))
            {
                throw new InvalidOperationException($"VirtualProtect failed: {Marshal.GetLastWin32Error()}");
            }

            byte* ptr = (byte*)origAddr;
            var patch = new DetourPatch
            {
                TargetPtr = ptr,
                SavedOp = ptr[0],
                SavedRel = *(int*)(ptr + 1),
                HookRel = (int)((long)hookAddr - (long)origAddr - 5),
                PinnedDelegate = pinned
            };
            patch.Write();
            return patch;
        }

        private static bool HookedDrawRightSide(
            SpriteBatch sb, string txt, int i,
            Vector2 anchor, Vector2 offset,
            float scale, float colorScale, Color over)
        {
            drawRightSidePatch.Restore();
            bool result;
            try
            {
                Vector2 adjAnchor = anchor;
                Vector2 adjOffset = offset;

                // Gently tighten rows >= 4 in Video Settings so 2 new rows fit cleanly without moving Parallax
                if (IngameOptions.category == 2 && i >= 4)
                {
                    adjAnchor = new Vector2(anchor.X, anchor.Y + 8f);
                    adjOffset = new Vector2(offset.X, offset.Y - 2.2f);
                }

                result = IngameOptions.DrawRightSide(sb, txt, i, adjAnchor, adjOffset, scale, colorScale, over);

                if (IngameOptions.category == 2)
                {
                    string flashyOn = Language.GetTextValue("UI.FlashyEffectsWorldOn");
                    string flashyOff = Language.GetTextValue("UI.FlashyEffectsWorldOff");

                    if (txt == flashyOn || txt == flashyOff)
                    {
                        DrawIngameFpsRow(sb, i + 1, adjAnchor, adjOffset);
                        DrawIngameVSyncRow(sb, i + 2, adjAnchor, adjOffset);
                    }
                }
            }
            finally
            {
                drawRightSidePatch.Write();
            }
            return result;
        }

        private static void DrawIngameFpsRow(SpriteBatch sb, int fpsIndex, Vector2 anchor, Vector2 offset)
        {
            if (fpsIndex < 0 || fpsIndex >= IngameOptions.rightScale.Length)
                return;

            if (IngameOptions.rightScale[fpsIndex] < 0.8f)
                IngameOptions.rightScale[fpsIndex] = 1f;

            bool isHoveringPrev = IngameOptions.rightHover == fpsIndex;
            if (isHoveringPrev)
                IngameOptions.rightScale[fpsIndex] = Math.Min(1.1f, IngameOptions.rightScale[fpsIndex] + 0.02f);
            else
                IngameOptions.rightScale[fpsIndex] = Math.Max(1f, IngameOptions.rightScale[fpsIndex] - 0.02f);

            string fpsVal = HighFPSController.TargetFps <= 0 ? "Макс" : HighFPSController.TargetFps.ToString();
            string label = $"Лимит FPS: {fpsVal}";
            Color highlight = isHoveringPrev ? Color.Gold : default(Color);

            if (IngameOptions.DrawRightSide(
                sb, label, fpsIndex, anchor, offset,
                IngameOptions.rightScale[fpsIndex],
                isHoveringPrev ? 1f : 0.75f,
                highlight))
            {
                IngameOptions.rightHover = fpsIndex;
                if (IngameOptions.rightLock == -1)
                {
                    if (Main.mouseLeft && Main.mouseLeftRelease)
                    {
                        SoundEngine.PlaySound(12);
                        HighFPSController.CycleTargetFps(forward: true);
                    }
                    else if (Main.mouseRight && Main.mouseRightRelease)
                    {
                        SoundEngine.PlaySound(12);
                        HighFPSController.CycleTargetFps(forward: false);
                    }
                }
            }
        }

        private static void DrawIngameVSyncRow(SpriteBatch sb, int vsyncIndex, Vector2 anchor, Vector2 offset)
        {
            if (vsyncIndex < 0 || vsyncIndex >= IngameOptions.rightScale.Length)
                return;

            if (IngameOptions.rightScale[vsyncIndex] < 0.8f)
                IngameOptions.rightScale[vsyncIndex] = 1f;

            bool isHoveringPrev = IngameOptions.rightHover == vsyncIndex;
            if (isHoveringPrev)
                IngameOptions.rightScale[vsyncIndex] = Math.Min(1.1f, IngameOptions.rightScale[vsyncIndex] + 0.02f);
            else
                IngameOptions.rightScale[vsyncIndex] = Math.Max(1f, IngameOptions.rightScale[vsyncIndex] - 0.02f);

            string stateText = HighFPSController.VSyncEnabled ? "Вкл." : "Выкл.";
            string label = $"V-Sync: {stateText}";
            Color highlight = isHoveringPrev ? Color.Gold : default(Color);

            if (IngameOptions.DrawRightSide(
                sb, label, vsyncIndex, anchor, offset,
                IngameOptions.rightScale[vsyncIndex],
                isHoveringPrev ? 1f : 0.75f,
                highlight))
            {
                IngameOptions.rightHover = vsyncIndex;
                if (IngameOptions.rightLock == -1)
                {
                    if ((Main.mouseLeft && Main.mouseLeftRelease) || (Main.mouseRight && Main.mouseRightRelease))
                    {
                        SoundEngine.PlaySound(12);
                        HighFPSController.ToggleVSync();
                    }
                }
            }
        }

        private static void HookedUpdateClouds()
        {
            if (Main.gameMenu && !allowMenuAnimTick)
                return;

            updateCloudsPatch.Restore();
            try
            {
                Cloud.UpdateClouds();
            }
            finally
            {
                updateCloudsPatch.Write();
            }
        }

        private static void HookedUpdateStars()
        {
            if (Main.gameMenu && !allowMenuAnimTick)
                return;

            updateStarsPatch.Restore();
            try
            {
                Star.UpdateStars();
            }
            finally
            {
                updateStarsPatch.Write();
            }
        }

        private static void HookedDrawMenu(Main self, GameTime gameTime)
        {
            drawMenuPatch.Restore();
            bool suppressedBack = false;
            try
            {
                double now = menuClock.Elapsed.TotalSeconds;
                double dt = now - lastMenuClockSeconds;
                lastMenuClockSeconds = now;
                if (dt < 0.0) dt = 0.0;
                if (dt > 0.1) dt = 0.1;

                if (HighFPSController.TargetFps == 60 && HighFPSController.VSyncEnabled)
                {
                    menuAnimAccumulator = 0.0;
                    allowMenuAnimTick = true;
                }
                else
                {
                    menuAnimAccumulator += dt;
                    if (menuAnimAccumulator >= MenuFixedStep)
                    {
                        allowMenuAnimTick = true;
                        while (menuAnimAccumulator >= MenuFixedStep)
                        {
                            menuAnimAccumulator -= MenuFixedStep;
                        }
                    }
                    else
                    {
                        allowMenuAnimTick = false;
                    }

                    // DrawMenu unconditionally adds MenuXMovement (4f) to Main.screenPosition.X every frame.
                    // Pre-adjust so total background scroll stays exactly 4f * 60 px/sec with zero jitter!
                    float smoothStep = (float)(4.0 * dt * 60.0);
                    Main.screenPosition.X += smoothStep - 4f;
                }

                if (Main.menuMode == 1111 && Lang.menu != null && Lang.menu.Length > 5 && Lang.menu[5] != null && setLocalizedTextValue != null)
                {
                    savedBackMenuText = Lang.menu[5].Value;
                    setLocalizedTextValue(Lang.menu[5], string.Empty);
                    suppressedBack = true;
                }

                origDrawMenu(self, gameTime);
            }
            finally
            {
                if (suppressedBack && Lang.menu != null && Lang.menu.Length > 5 && Lang.menu[5] != null && setLocalizedTextValue != null)
                {
                    setLocalizedTextValue(Lang.menu[5], savedBackMenuText ?? "Back");
                }
                drawMenuPatch.Write();
            }
        }

        private static void HookedDrawVersionNumber(Color menuColor, float upBump)
        {
            drawVersionPatch.Restore();
            try
            {
                origDrawVersionNumber(menuColor, upBump);

                if (Main.menuMode == 1111)
                {
                    if (!string.IsNullOrEmpty(savedBackMenuText) && Lang.menu != null && Lang.menu.Length > 5 && Lang.menu[5] != null && setLocalizedTextValue != null)
                    {
                        setLocalizedTextValue(Lang.menu[5], savedBackMenuText);
                    }
                    DrawMainMenuVideoExtras(menuColor);
                }
                else
                {
                    mainMenuHoverIndex = -1;
                    prevMainMenuHoverIndex = -1;
                }
            }
            finally
            {
                drawVersionPatch.Write();
            }
        }

        private static void DrawMainMenuVideoExtras(Color menuColor)
        {
            var positions = GamepadMainMenuHandler.MenuItemPositions;
            if (positions == null || positions.Count < 10)
                return;

            // Row 9 is "Эффекты". Vanilla row 10 ("Назад") has its text suppressed so MeasureString("") == 0
            // collapses positions[10].Y; anchor directly below positions[9] using vanilla stepY (~30px).
            float centerX = positions[9].X;
            float stepY = positions[9].Y - positions[8].Y;
            if (stepY < 24f || stepY > 40f)
                stepY = 30f;

            float baseY = positions[9].Y + stepY;

            string fpsVal = HighFPSController.TargetFps <= 0 ? "Макс" : HighFPSController.TargetFps.ToString();
            string fpsLabel = $"Лимит FPS: {fpsVal}";
            string vsyncLabel = $"V-Sync: {(HighFPSController.VSyncEnabled ? "Вкл." : "Выкл.")}";
            string backLabel = !string.IsNullOrEmpty(savedBackMenuText) ? savedBackMenuText : "Назад";

            string[] labels = { fpsLabel, vsyncLabel, backLabel };
            float[] baseScales = { 0.48f, 0.48f, 0.80f };
            float[] hoverAddMax = { 0.12f, 0.12f, 0.20f };
            float[] yCoords =
            {
                baseY,
                baseY + stepY,
                baseY + stepY + 50f
            };

            DynamicSpriteFont font = FontAssets.DeathText.Value;
            mainMenuHoverIndex = -1;

            for (int idx = 0; idx < 3; idx++)
            {
                if (mainMenuHoverIndex == -1 && prevMainMenuHoverIndex == idx)
                {
                    mainMenuScale[idx] = Math.Min(hoverAddMax[idx], mainMenuScale[idx] + 0.02f);
                }
                else
                {
                    mainMenuScale[idx] = Math.Max(0f, mainMenuScale[idx] - 0.02f);
                }

                float scale = baseScales[idx] + mainMenuScale[idx];
                Vector2 textSize = font.MeasureString(labels[idx]);
                Vector2 origin = textSize * 0.5f;
                Vector2 pos = new Vector2(centerX, yCoords[idx]);

                // Hitbox check in scaled UI coordinates (Main.mouseX / Main.mouseY)
                float halfW = textSize.X * scale * 0.5f;
                float halfH = textSize.Y * scale * 0.5f;
                bool hovered = Main.mouseX >= pos.X - halfW && Main.mouseX <= pos.X + halfW
                            && Main.mouseY >= pos.Y - halfH && Main.mouseY <= pos.Y + halfH;

                if (hovered)
                {
                    mainMenuHoverIndex = idx;
                }

                // Match vanilla Main.DrawMenu text colors: gray normally, bright white/mouseTextColor on hover
                byte alpha = menuColor.A;
                Color drawColor = hovered
                    ? new Color(Main.mouseTextColor, Main.mouseTextColor, Main.mouseTextColor, alpha)
                    : new Color(120, 120, 120, alpha);
                Color shadowColor = new Color(0, 0, 0, alpha);

                Main.spriteBatch.DrawString(font, labels[idx], pos + new Vector2(2f, 2f), shadowColor, 0f, origin, scale, SpriteEffects.None, 0f);
                Main.spriteBatch.DrawString(font, labels[idx], pos, drawColor, 0f, origin, scale, SpriteEffects.None, 0f);

                if (hovered)
                {
                    if (Main.mouseLeft && Main.mouseLeftRelease)
                    {
                        if (idx == 0)
                        {
                            SoundEngine.PlaySound(12);
                            HighFPSController.CycleTargetFps(forward: true);
                        }
                        else if (idx == 1)
                        {
                            SoundEngine.PlaySound(12);
                            HighFPSController.ToggleVSync();
                        }
                        else if (idx == 2)
                        {
                            SoundEngine.PlaySound(11);
                            Main.SaveSettings();
                            Main.menuMode = 11;
                        }
                    }
                    else if (Main.mouseRight && Main.mouseRightRelease)
                    {
                        if (idx == 0)
                        {
                            SoundEngine.PlaySound(12);
                            HighFPSController.CycleTargetFps(forward: false);
                        }
                        else if (idx == 1)
                        {
                            SoundEngine.PlaySound(12);
                            HighFPSController.ToggleVSync();
                        }
                    }
                }
            }

            if (mainMenuHoverIndex != -1 && mainMenuHoverIndex != prevMainMenuHoverIndex)
            {
                SoundEngine.PlaySound(12);
            }
            prevMainMenuHoverIndex = mainMenuHoverIndex;
        }
    }
}
