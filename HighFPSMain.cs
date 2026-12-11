using System;
using System.Diagnostics;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria.GameInput;

namespace Terraria.HighFPS
{
    /// <summary>
    /// Subclasses Terraria.Main to decouple rendering FPS from the fixed 60 TPS simulation loop.
    /// </summary>
    internal class HighFPSMain : Main
    {
        private const double FixedTickSeconds = 1.0 / 60.0;

        private readonly Stopwatch tickClock = Stopwatch.StartNew();
        private double lastClockSeconds;
        private double updateAccumulator;

        private readonly Stopwatch framePaceClock = Stopwatch.StartNew();
        private long nextFrameTicks;

        protected override void Update(GameTime gameTime)
        {
            double now = tickClock.Elapsed.TotalSeconds;
            double dt = now - lastClockSeconds;
            lastClockSeconds = now;
            if (dt < 0.0) dt = 0.0;
            if (dt > 0.05) dt = 0.05;

            if (showSplash || (HighFPSController.TargetFps == 60 && HighFPSController.VSyncEnabled))
            {
                updateAccumulator = 0.0;
                base.Update(gameTime);
                return;
            }

            updateAccumulator += dt;
            if (updateAccumulator >= FixedTickSeconds)
            {
                int steps = 0;
                while (updateAccumulator >= FixedTickSeconds && steps < 3)
                {
                    updateAccumulator -= FixedTickSeconds;
                    GameTime fixedTime = new GameTime(
                        gameTime.TotalGameTime,
                        TimeSpan.FromSeconds(FixedTickSeconds),
                        false);
                    base.Update(fixedTime);
                    steps++;
                }

                if (updateAccumulator > FixedTickSeconds)
                {
                    updateAccumulator = FixedTickSeconds;
                }

                FrameSkipMode = Enums.FrameSkipMode.Off;
                IsFixedTimeStep = false;
            }
            else if (IsActive)
            {
                // Render-only frame between 60 TPS simulation ticks: keep cursor coordinates responsive.
                MouseState latest = Mouse.GetState();
                MouseState current = PlayerInput.MouseInfo;
                PlayerInput.MouseInfo = new MouseState(
                    latest.X,
                    latest.Y,
                    current.ScrollWheelValue,
                    current.LeftButton,
                    current.MiddleButton,
                    current.RightButton,
                    current.XButton1,
                    current.XButton2);
                PlayerInput.MouseX = latest.X;
                PlayerInput.MouseY = latest.Y;
                PlayerInput.UpdateMainMouse();
                PlayerInput.CacheMousePositionForZoom();
            }
        }

        protected override void EndDraw()
        {
            base.EndDraw();

            int target = HighFPSController.TargetFps;
            if (target > 60 || (target == 60 && !HighFPSController.VSyncEnabled))
            {
                long frameTicks = Stopwatch.Frequency / target;
                long now = framePaceClock.ElapsedTicks;

                if (nextFrameTicks == 0 || now > nextFrameTicks + frameTicks * 2)
                {
                    nextFrameTicks = now + frameTicks;
                    return;
                }

                // Pure Stopwatch + SpinWait pacing avoids Windows ~15.6 ms Thread.Sleep jitter.
                while (framePaceClock.ElapsedTicks < nextFrameTicks)
                {
                    Thread.SpinWait(1);
                }

                nextFrameTicks += frameTicks;
            }
            else
            {
                nextFrameTicks = 0;
            }
        }
    }
}
