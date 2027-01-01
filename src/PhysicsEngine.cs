using System;
using System.Collections.Generic;
using System.Windows;

namespace ZeroDepCursorCompanion
{
    // Vector particle: 0 = heart, 1 = "Zzz", 2 = lightning bolt.
    // Positions are relative to the character feet centre, clamped to the
    // 260x260 window by the renderer.
    internal sealed class Particle
    {
        public int Kind;
        public double X, Y, Vx, Vy, Life, MaxLife, Size, Rot, RotV;
    }

    // Behavior state machine + spring-damper follow + fling/bounce physics +
    // perch target calculation + interaction detection (head-pat / poke).
    // Pure logic: Program.cs feeds inputs each frame and renders the result.
    internal sealed class PhysicsEngine
    {
        public Vector Pos;          // feet position, DIP (screen coordinates)
        public Vector Vel;
        public CompanionMode Mode = CompanionMode.Follow;
        public Vector PinPos;       // pinned feet position, DIP
        public Vector PerchTarget;  // current perch feet target, DIP
        public bool HasPerchTarget;

        public string Anim = "idle"; // idle run wave scratch walk click
        public bool Mirror;          // run art faces left; mirror to face right
        public double TiltDeg;
        public double ScaleX = 1, ScaleY = 1;
        public double JumpPx;
        public string Bubble;        // speech bubble text, null = hidden
        public bool Lazy;            // low-battery lazy mood

        public readonly List<Particle> Particles = new List<Particle>();

        private readonly Random rng = new Random();
        private double animTime;
        private double sideSign = 1;
        private double tilt, tiltVel;
        private double cursorStillTime;
        private Vector lastCursor;
        private bool haveCursor;
        private double theaterTimer, theaterPause, walkPhase;
        private double jumpT = -1, squashT = -1;

        // Fling state
        private bool flinging;
        // Shy hide state
        private double hideTimer;
        private Vector hideTarget, hideReturn;
        // Head-pat / poke detection
        private double patTimer, patCooldown, zzzTimer;
        private int lastPatDir;
        private double lastPatX;
        private readonly List<double> reversalTimes = new List<double>();
        private readonly List<double> pokeTimes = new List<double>();
        // Pomodoro celebration
        private bool celebrating;
        private double celebrateBounce;

        public bool IsFlinging { get { return flinging; } }
        public bool IsCelebrating { get { return celebrating; } }
        public double AnimTime { get { return animTime; } }

        // ---- perch geometry -------------------------------------------------
        // Given the foreground window's top edge (DIP) and the work area,
        // decide where the feet sit. If the top edge is too close to the
        // screen top (e.g. maximized window), fall back to sitting on the
        // work-area bottom edge (taskbar top) instead of being clipped.
        public static Vector ComputePerchTarget(Rect windowDip, Rect workArea, double cursorX, double charSize)
        {
            double x = Clamp(cursorX, windowDip.Left + 50, windowDip.Right - 50);
            if (windowDip.Top - workArea.Top < charSize + 12)
                return new Vector(Clamp(cursorX, workArea.Left + 50, workArea.Right - 50), workArea.Bottom);
            return new Vector(x, windowDip.Top);
        }

        // ---- external events ------------------------------------------------
        public void StartFling(Vector velocity)
        {
            flinging = true;
            Vel = velocity;
            hideTimer = 0;
            celebrating = false;
            Bubble = null;
        }

        public void DropAt(Vector feet)
        {
            flinging = false;
            Pos = feet;
            PinPos = feet;
            Vel = new Vector(0, 0);
            Mode = CompanionMode.Pinned;
        }

        public void StartCelebration()
        {
            celebrating = true;
            celebrateBounce = 0;
            Bubble = "休息一下~";
        }

        public void EndCelebration()
        {
            celebrating = false;
            Bubble = null;
        }

        public void SpawnHearts(int count, double charSize, bool pink)
        {
            for (int i = 0; i < count; i++)
            {
                Particles.Add(new Particle
                {
                    Kind = 0,
                    X = (rng.NextDouble() - 0.5) * charSize * 0.7,
                    Y = -charSize * 0.72 + (rng.NextDouble() - 0.5) * 14,
                    Vx = (rng.NextDouble() - 0.5) * 46,
                    Vy = -(34 + rng.NextDouble() * 46),
                    Life = 0.9 + rng.NextDouble() * 0.5,
                    MaxLife = 1.2,
                    Size = 0.55 + rng.NextDouble() * 0.7,
                    Rot = (rng.NextDouble() - 0.5) * 40,
                    RotV = (rng.NextDouble() - 0.5) * 70
                });
            }
        }

        public void SpawnBolt(double charSize)
        {
            Particles.Add(new Particle
            {
                Kind = 2,
                X = charSize * 0.28,
                Y = -charSize * 1.02,
                Vx = 0, Vy = -16,
                Life = 1.1, MaxLife = 1.1,
                Size = 1.0, Rot = 0, RotV = 0
            });
        }

        // Returns true when a poke burst (>=5 clicks in 1.5 s) triggers shy-hide.
        public bool RegisterPoke(double now, Rect workArea)
        {
            pokeTimes.Add(now);
            for (int i = pokeTimes.Count - 1; i >= 0; i--)
                if (now - pokeTimes[i] > 1.5) pokeTimes.RemoveAt(i);
            if (pokeTimes.Count < 5 || hideTimer > 0) return false;
            pokeTimes.Clear();
            hideReturn = Pos;
            double toLeft = Pos.X - workArea.Left;
            double toRight = workArea.Right - Pos.X;
            // Peek from the nearest edge, only half the body visible.
            hideTarget = toLeft < toRight
                ? new Vector(workArea.Left + 18, Pos.Y)
                : new Vector(workArea.Right - 18, Pos.Y);
            hideTimer = 3.0;
            return true;
        }

        // ---- main step ------------------------------------------------------
        // clickEdge: left button pressed this frame anywhere.
        // dragging: Alt-drag in progress (Program owns Pos then).
        public void Step(double dt, Vector cursor, bool clickEdge, bool dragging,
                         double charSize, Rect workArea, Rect virtualScreen)
        {
            animTime += dt;
            double cursorSpeed = haveCursor && dt > 0 ? (cursor - lastCursor).Length / dt : 0;
            if (haveCursor && (cursor - lastCursor).Length > 1.5) cursorStillTime = 0;
            else cursorStillTime += dt;
            lastCursor = cursor; haveCursor = true;

            if (patCooldown > 0) patCooldown -= dt;
            if (patTimer > 0) patTimer -= dt;

            Vector target;
            bool theater = false;

            if (dragging)
            {
                Vel = new Vector(0, 0);
                Anim = "click";
            }
            else if (flinging)
            {
                StepFling(dt, charSize, workArea);
                Anim = Vel.Y < -60 ? "wave" : "click"; // panicked flailing
            }
            else if (celebrating)
            {
                celebrateBounce += dt;
                target = new Vector(workArea.Left + workArea.Width / 2,
                                    workArea.Top + workArea.Height * 0.62);
                SpringTo(target, dt, 60, 0.55);
                Anim = "wave";
            }
            else if (hideTimer > 0)
            {
                hideTimer -= dt;
                target = hideTimer > 0.55 ? hideTarget : hideReturn;
                SpringTo(target, dt, 160, 0.8);
                Anim = (target - Pos).Length > 24 ? "run" : "idle";
                if (hideTimer <= 0) { Pos = hideReturn; PinPos = hideReturn; }
            }
            else if (Mode == CompanionMode.Follow)
            {
                double margin = charSize * 1.1;
                if (cursor.X > virtualScreen.Right - margin) sideSign = -1;
                else if (cursor.X < virtualScreen.Left + margin) sideSign = 1;
                target = cursor + new Vector(sideSign * (charSize * 0.55 + 18), charSize * 0.55);
                theater = cursorStillTime > 2.5 && (target - Pos).Length < 26;
                if (theater && Anim == "walk")
                {
                    walkPhase += dt;
                    target.X += Math.Sin(walkPhase * 1.6) * 34;
                }
                SpringTo(target, dt, 95, 0.72);
                UpdateTheater(dt, cursorSpeed, (target - Pos).Length, theater);
            }
            else // Pinned or Perch: stay put, gaze follows the cursor
            {
                target = Mode == CompanionMode.Perch && HasPerchTarget ? PerchTarget : PinPos;
                SpringTo(target, dt, 140, 0.85);
                theater = cursorStillTime > 2.5;
                if (Math.Abs(cursor.X - Pos.X) > 30) Mirror = cursor.X > Pos.X;
                UpdateTheater(dt, 0, 0, theater);
                if (Anim == "walk") Anim = "idle"; // no wandering while pinned
                DetectHeadPat(dt, cursor, charSize);
            }

            // Facing from horizontal velocity while moving.
            if (Vel.X > 40) Mirror = true;
            else if (Vel.X < -40) Mirror = false;

            // Tilt spring.
            double tiltTarget = Clamp(Vel.X * 0.016, -10, 10);
            double tk = 140, tc = 2 * 0.55 * Math.Sqrt(tk);
            tiltVel += ((tiltTarget - tilt) * tk - tiltVel * tc) * dt;
            tilt += tiltVel * dt;
            TiltDeg = tilt;

            // Click hop (follow mode keeps the v1 playful hop).
            if (clickEdge && jumpT < 0 && !dragging && !flinging && Mode == CompanionMode.Follow)
            {
                jumpT = 0;
                SpawnHearts(10, charSize, true);
            }

            double jumpPx = 0, scaleX = 1, scaleY = 1;
            if (jumpT >= 0)
            {
                jumpT += dt;
                double t = jumpT / 0.45;
                if (t >= 1) { jumpT = -1; squashT = 0; }
                else jumpPx = 4 * 26 * t * (1 - t);
                Anim = "click";
            }
            if (squashT >= 0)
            {
                squashT += dt;
                double t = squashT / 0.22;
                if (t >= 1) squashT = -1;
                else
                {
                    double sq = Math.Sin(t * Math.PI) * 0.09 * (1 - t);
                    scaleY = 1 - sq; scaleX = 1 + sq * 0.8;
                }
            }
            if (celebrating)
                jumpPx += Math.Abs(Math.Sin(celebrateBounce * 7)) * 22;
            if (patTimer > 0)
                Anim = "wave"; // happy eyes + hearts while being petted

            // Breathing / run bob / lazy sway.
            if (Anim == "idle" || Anim == "wave" || Anim == "scratch")
            {
                double period = Lazy ? 4.2 : 2.4;
                double br = 1 + 0.02 * Math.Sin(animTime * Math.PI * 2 / period);
                scaleY *= br; scaleX *= 1 - (br - 1) * 0.6;
            }
            else if (Anim == "run" || Anim == "walk")
            {
                jumpPx += Math.Abs(Math.Sin(animTime * 11)) * 2.5;
            }
            JumpPx = jumpPx;
            ScaleX = scaleX; ScaleY = scaleY;

            // Low-battery "Zzz" drift.
            if (Lazy && !flinging && !celebrating)
            {
                zzzTimer -= dt;
                if (zzzTimer <= 0)
                {
                    zzzTimer = 1.6;
                    Particles.Add(new Particle
                    {
                        Kind = 1,
                        X = charSize * 0.3, Y = -charSize * 0.95,
                        Vx = 10, Vy = -22,
                        Life = 2.0, MaxLife = 2.0,
                        Size = 0.8, Rot = 0, RotV = 0
                    });
                }
            }

            StepParticles(dt);
        }

        private void SpringTo(Vector target, double dt, double k, double zeta)
        {
            double c = 2 * zeta * Math.Sqrt(k);
            int steps = Math.Max(1, (int)Math.Ceiling(dt / (1.0 / 240.0)));
            double h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector acc = (target - Pos) * k - Vel * c;
                Vel += acc * h;
                Pos += Vel * h;
            }
        }

        private void StepFling(double dt, double charSize, Rect workArea)
        {
            const double gravity = 1600;      // DIP/s^2
            const double restitution = 0.65;  // bounce energy kept
            int steps = Math.Max(1, (int)Math.Ceiling(dt / (1.0 / 240.0)));
            double h = dt / steps;
            double minX = workArea.Left + 30, maxX = workArea.Right - 30;
            double minY = workArea.Top + charSize, maxY = workArea.Bottom;
            for (int i = 0; i < steps; i++)
            {
                Vel.Y += gravity * h;
                double drag = Math.Exp(-0.35 * h); // air resistance
                Vel.X *= drag;
                Pos += Vel * h;
                if (Pos.X < minX) { Pos.X = minX; Vel.X = Math.Abs(Vel.X) * restitution; }
                if (Pos.X > maxX) { Pos.X = maxX; Vel.X = -Math.Abs(Vel.X) * restitution; }
                if (Pos.Y < minY) { Pos.Y = minY; Vel.Y = Math.Abs(Vel.Y) * restitution; }
                if (Pos.Y > maxY)
                {
                    Pos.Y = maxY;
                    Vel.Y = -Math.Abs(Vel.Y) * restitution;
                    Vel.X *= 0.78; // ground friction
                    if (Math.Abs(Vel.Y) < 90) Vel.Y = 0;
                }
            }
            // Settled on the ground: pin at the landing spot.
            if (Pos.Y >= maxY - 0.5 && Vel.Length < 60)
            {
                flinging = false;
                Vel = new Vector(0, 0);
                PinPos = Pos;
                Mode = CompanionMode.Pinned;
            }
        }

        private void DetectHeadPat(double dt, Vector cursor, double charSize)
        {
            // Cursor sweeping back and forth over the upper body:
            // >=3 horizontal direction reversals within 1.2 s = head pat.
            bool overHead = Math.Abs(cursor.X - Pos.X) < charSize * 0.55
                && cursor.Y < Pos.Y - charSize * 0.45
                && cursor.Y > Pos.Y - charSize * 1.25;
            if (!overHead) { lastPatDir = 0; return; }
            double dx = cursor.X - lastPatX;
            lastPatX = cursor.X;
            if (Math.Abs(dx) < 2.5) return;
            int dir = dx > 0 ? 1 : -1;
            if (lastPatDir != 0 && dir != lastPatDir)
            {
                reversalTimes.Add(animTime);
                for (int i = reversalTimes.Count - 1; i >= 0; i--)
                    if (animTime - reversalTimes[i] > 1.2) reversalTimes.RemoveAt(i);
                if (reversalTimes.Count >= 3 && patCooldown <= 0)
                {
                    reversalTimes.Clear();
                    patTimer = 1.2;
                    patCooldown = 2.5;
                    SpawnHearts(7, charSize, true);
                }
            }
            lastPatDir = dir;
        }

        private void UpdateTheater(double dt, double cursorSpeed, double dist, bool theater)
        {
            if (jumpT >= 0) { Anim = "click"; return; }
            if (!theater)
            {
                theaterTimer = 0; theaterPause = 0;
                Anim = (dist > 20 || cursorSpeed > 60) ? "run" : "idle";
                return;
            }
            if (theaterTimer > 0)
            {
                theaterTimer -= dt;
                if (theaterTimer <= 0) { Anim = "idle"; theaterPause = 1.5 + rng.NextDouble() * 1.5; }
                return;
            }
            if (theaterPause > 0) { theaterPause -= dt; Anim = "idle"; return; }
            string[] acts = Lazy
                ? new string[] { "idle", "idle", "scratch" }
                : new string[] { "idle", "walk", "wave", "scratch" };
            Anim = acts[rng.Next(acts.Length)];
            walkPhase = 0;
            theaterTimer = Anim == "walk" ? 3.2 : 2.2;
        }

        private void StepParticles(double dt)
        {
            for (int i = Particles.Count - 1; i >= 0; i--)
            {
                Particle p = Particles[i];
                p.Life -= dt;
                if (p.Life <= 0) { Particles.RemoveAt(i); continue; }
                if (p.Kind == 0) p.Vy -= 26 * dt; // hearts float up, decelerating
                p.X += p.Vx * dt + (p.Kind == 0 ? Math.Sin((animTime + i) * 6) * 9 * dt : 0);
                p.Y += p.Vy * dt;
                p.Rot += p.RotV * dt;
                // Constrain every effect inside the 260x260 window
                // (feet at centre-x, 80% height: x in [-128,128], y in [-206,50]).
                p.X = Clamp(p.X, -124, 124);
                p.Y = Clamp(p.Y, -200, 46);
            }
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (hi < lo) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
