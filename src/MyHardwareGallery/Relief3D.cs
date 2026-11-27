using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Int32Rect = System.Windows.Int32Rect;
using Media = System.Windows.Media;
using WpfPoint = System.Windows.Point;
using WpfRect = System.Windows.Rect;
using WpfSize = System.Windows.Size;

namespace ControllerBattery
{
    // The shelf shows each device as a solid piece that turns under the hand. There is no mesh to
    // download anywhere: the maker's picture is read as a silhouette, lifted into a rounded relief
    // and closed into a body, and the graphics card draws that body from the asked angle. When the
    // maker published side shots of the same device they are lifted the same way and take over at
    // the quarter turns, so the piece carries its real sides instead of an empty edge. A file he
    // brings himself (.obj or .stl) is drawn as the mesh it is.
    //
    // All of this lives on one worker thread with its own dispatcher: the window's thread only ever
    // reads finished frames, so a turn can never stall a paint. Angles are cached in two-degree
    // steps, which makes the drag a cache walk instead of a render loop.
    internal static class Relief3D
    {
        private const int Grid = 96;
        private const double HalfThickness = 0.21;
        private const double Bucket = 2 * Math.PI / 180;
        private const int MaxSide = 768;
        private const int HomeSide = 320;

        // RenderTargetBitmap is a software rasteriser with no multi-sampling, so every frame is
        // drawn twice as wide and folded down: the silhouette edges come out smooth instead of
        // stair-stepped.
        private const int Over = 2;

        // A frame small enough to be drawn in a few milliseconds is what the hand sees while it
        // turns; the sharp frame the shelf settles on is asked for separately. Drawn without the
        // extra pass on purpose: this tier exists to keep up, the other one to look good.
        private const int Quick = 224;

        // What the shelf asks for while a piece is being turned.
        internal const int Small = Quick;

        // A brought mesh is far too costly to draw per degree while a hand turns it (a frame of a
        // detailed model costs about a sixth of a second, whatever its size). Instead its whole
        // circle is drawn once, in the background, in small steps: a drag then only picks up the
        // nearest finished frame, so the piece turns under the hand instead of after it.
        private const double TurnStep = 3 * Math.PI / 180;
        private const int TurnSide = 288;

        private sealed class Shot
        {
            public int Yaw;
            public int Pitch;
            public int Side;
            public Bitmap Art = null!;
            public Rectangle Bounds;
            public long Used;
        }

        private sealed class View
        {
            public double Angle;
            public AxisAngleRotation3D YawRot = null!;
            public AxisAngleRotation3D PitchRot = null!;
            public Viewport3D Port = null!;
            public Dictionary<(int Yaw, int Pitch, int Side), Shot> Shots =
                new Dictionary<(int, int, int), Shot>();
            public RectangleF Home;
            // A mesh he brought himself can carry a hundred thousand triangles. It still turns,
            // but every extra pixel of supersampling is paid for in full, so the sharp frame is
            // drawn at the size asked for instead of twice as wide.
            public bool Heavy;
            // The whole circle of a heavy piece, keyed by its step index. It is drawn from the
            // model's own mesh so the shelf always has a frame under the hand.
            public Dictionary<int, Shot>? Turn;
            public int TurnCount;
        }

        private sealed class Set
        {
            public long Stamp;
            public View[] Views = Array.Empty<View>();
        }

        private sealed class SettleJob
        {
            public string Key = string.Empty;
            public double Yaw;
            public double Pitch;
            public int Side;
            public Action? Paint;
        }

        // One heavy piece's circle being drawn ahead of the hand, a step at a time, between the
        // angles the hand is actually asking for.
        private sealed class TurnJob
        {
            public string Key = string.Empty;
            public View View = null!;
            public int Next;
        }

        // One queued angle per piece and tier: a drag replaces its own request instead of piling
        // a new render behind the old ones, so the worker is always drawing where the hand is now.
        private sealed class Pending
        {
            public string Key = string.Empty;
            public double Yaw;
            public double Pitch;
            public int Side;
            public Action? Paint;
            public long At;
        }

        private static readonly object _gate = new object();
        private static readonly Dictionary<string, Set> _sets = new Dictionary<string, Set>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Pending> _queue = new Dictionary<string, Pending>(StringComparer.Ordinal);
        private static readonly Dictionary<string, long> _asked = new Dictionary<string, long>(StringComparer.Ordinal);
        private static bool _draining;
        private static readonly Dictionary<string, SettleJob> _settle = new Dictionary<string, SettleJob>(StringComparer.Ordinal);
        private static readonly List<TurnJob> _turns = new List<TurnJob>();
        private static readonly Dictionary<string, double> _seen = new Dictionary<string, double>(StringComparer.Ordinal);
        private static DispatcherTimer? _idle;
        private static Thread? _thread;
        private static Dispatcher? _pump;
        private static readonly ManualResetEventSlim _started = new ManualResetEventSlim(false);

        public static void Forget(string key)
        {
            lock (_gate)
            {
                _sets.Remove(key);
                _settle.Remove(key);
                _seen.Remove(key);
                _asked.Remove(key);
                _turns.RemoveAll(job => job.Key == key);
                foreach (string slot in _queue.Where(pair => pair.Value.Key == key).Select(pair => pair.Key).ToList())
                {
                    _queue.Remove(slot);
                }
            }
        }

        // The nearest finished frame, or null while the worker has not produced one yet. Never
        // renders and never waits: the shelf draws this and asks for what is missing.
        public static Bitmap? Ready(string key, double yaw, double pitch, int side)
        {
            side = Math.Clamp(side, 48, MaxSide);
            lock (_gate)
            {
                if (!_sets.TryGetValue(key, out Set? set))
                {
                    return null;
                }

                View? view = Facing(set, yaw, out double local);
                if (view == null)
                {
                    return null;
                }

                int yb = (int)Math.Round(local / Bucket);
                int pb = (int)Math.Round(pitch / Bucket);
                for (int ring = 0; ring <= 2; ring++)
                {
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        for (int dp = -ring; dp <= ring; dp++)
                        {
                            if (Math.Max(Math.Abs(dy), Math.Abs(dp)) != ring)
                            {
                                continue;
                            }

                            if (view.Shots.TryGetValue((yb + dy, pb + dp, side), out Shot? shot))
                            {
                                shot.Used = Environment.TickCount64;
                                return shot.Art;
                            }
                        }
                    }
                }

                // Nothing exact for this angle: a heavy piece falls back to the pre-drawn circle,
                // which covers every angle a drag can reach, so it never blanks mid-turn.
                if (view.Heavy && view.Turn != null && view.TurnCount > 0 && Math.Abs(pitch) < Bucket)
                {
                    int steps = view.TurnCount;
                    int at = (int)Math.Round(local / TurnStep);
                    at = ((at % steps) + steps) % steps;
                    if (view.Turn.TryGetValue(at, out Shot? turned))
                    {
                        turned.Used = Environment.TickCount64;
                        return turned.Art;
                    }
                }
            }

            return null;
        }

        // Where the body stood inside the square when that view faced the glass. The shelf stands
        // the piece on its deck by this, so a turn never makes it float or sink.
        public static Rectangle Home(string key, double yaw, int side)
        {
            side = Math.Clamp(side, 48, MaxSide);
            lock (_gate)
            {
                if (!_sets.TryGetValue(key, out Set? set))
                {
                    return Rectangle.Empty;
                }

                View? view = Facing(set, yaw, out _);
                if (view == null || view.Home.Width <= 0 || view.Home.Height <= 0)
                {
                    return Rectangle.Empty;
                }

                return Rectangle.Round(new RectangleF(
                    view.Home.X * side, view.Home.Y * side, view.Home.Width * side, view.Home.Height * side));
            }
        }

        // Asks the worker for the frame at this angle. The answer arrives through repaint, on the
        // worker's own time; a bucket that is already cached or already on its way costs nothing.
        // The small tier is what a turning hand sees, so its neighbours are drawn ahead of it; the
        // sharp frame is only asked for once the hand has been still for a moment.
        public static void Want(string key, double yaw, double pitch, int side, Action? repaint, int settle = 0)
        {
            side = Math.Clamp(side, 48, MaxSide);
            settle = Math.Clamp(settle, 0, MaxSide);
            bool fresh = false;
            if (settle > side)
            {
                lock (_gate)
                {
                    fresh = !_settle.TryGetValue(key, out SettleJob? old)
                        || Math.Abs(old.Yaw - yaw) > 1e-6
                        || Math.Abs(old.Pitch - pitch) > 1e-6
                        || old.Side != settle;
                    _settle[key] = new SettleJob { Key = key, Yaw = yaw, Pitch = pitch, Side = settle, Paint = repaint };
                }
            }

            Request(key, yaw, pitch, side, repaint);

            if (side <= Quick)
            {
                double dir = 0;
                bool still;
                long now = Environment.TickCount64;
                lock (_gate)
                {
                    if (_seen.TryGetValue(key, out double last))
                    {
                        dir = Wrap(yaw - last) >= 0 ? 1 : -1;
                    }

                    _seen[key] = yaw;
                    still = !_asked.TryGetValue(key, out long asked) || now - asked > 150;
                    _asked[key] = now;
                }

                // The neighbours are drawn ahead of the hand only once the hand has paused: while
                // it is moving, they would only take the worker away from the angle he is on.
                if (still && dir != 0)
                {
                    Request(key, yaw + dir * Bucket, pitch, side, null);
                    Request(key, yaw + dir * 2 * Bucket, pitch, side, null);
                }
            }

            if (fresh)
            {
                PostWatch();
            }
        }

        // The sharp frame for where the hand left a piece. It is only worth asking once a turning
        // frame is already on the glass: the turn circle is drawn ahead of time, so nothing else
        // is requested while the hand is moving.
        public static void WantSettle(string key, double yaw, double pitch, int side, Action? repaint)
        {
            side = Math.Clamp(side, 48, MaxSide);
            bool fresh;
            lock (_gate)
            {
                fresh = !_settle.TryGetValue(key, out SettleJob? old)
                    || Math.Abs(old.Yaw - yaw) > 1e-6
                    || Math.Abs(old.Pitch - pitch) > 1e-6
                    || old.Side != side;
                _settle[key] = new SettleJob { Key = key, Yaw = yaw, Pitch = pitch, Side = side, Paint = repaint };
            }

            if (fresh)
            {
                PostWatch();
            }
        }

        private static void Request(string key, double yaw, double pitch, int side, Action? repaint)
        {
            string slot;
            lock (_gate)
            {
                string angle;
                if (_sets.TryGetValue(key, out Set? set))
                {
                    View? view = Facing(set, yaw, out double local);
                    if (view == null)
                    {
                        angle = "build";
                    }
                    else
                    {
                        int yb = (int)Math.Round(local / Bucket);
                        int pb = (int)Math.Round(pitch / Bucket);
                        if (view.Shots.ContainsKey((yb, pb, side)))
                        {
                            return;
                        }

                        angle = view.Angle.ToString("F3", CultureInfo.InvariantCulture);
                    }
                }
                else
                {
                    angle = "build";
                }

                slot = string.Join("|", key, side.ToString(CultureInfo.InvariantCulture), angle);
                if (_queue.TryGetValue(slot, out Pending? waiting))
                {
                    // The hand has moved on: this request takes the place of the one that has not
                    // started yet instead of waiting behind it.
                    waiting.Yaw = yaw;
                    waiting.Pitch = pitch;
                    waiting.Paint = repaint ?? waiting.Paint;
                    waiting.At = Environment.TickCount64;
                    return;
                }

                _queue[slot] = new Pending
                {
                    Key = key,
                    Yaw = yaw,
                    Pitch = pitch,
                    Side = side,
                    Paint = repaint,
                    At = Environment.TickCount64,
                };
            }

            Kick();
        }

        // Makes sure the worker is draining, whether the new work is a hand's angle or the next
        // step of a heavy piece's circle.
        private static void Kick()
        {
            bool start = false;
            lock (_gate)
            {
                if (!_draining)
                {
                    _draining = true;
                    start = true;
                }
            }

            if (!start)
            {
                return;
            }

            try
            {
                Ensure();
                _pump!.BeginInvoke(new Action(Drain), DispatcherPriority.Background);
            }
            catch
            {
                lock (_gate)
                {
                    _draining = false;
                    _queue.Clear();
                }
            }
        }

        // Draws queued angles until there is nothing left to draw. The oldest waiting piece goes
        // first so a busy drag cannot starve the other pieces; a heavy piece's turn circle is only
        // drawn in the gaps, so the hand's own angle always wins.
        private static void Drain()
        {
            while (true)
            {
                Pending? job = null;
                TurnJob? turn = null;
                lock (_gate)
                {
                    if (_queue.Count > 0)
                    {
                        string? oldest = null;
                        long at = long.MaxValue;
                        foreach (var pair in _queue)
                        {
                            if (pair.Value.At < at)
                            {
                                at = pair.Value.At;
                                oldest = pair.Key;
                            }
                        }

                        if (oldest != null)
                        {
                            job = _queue[oldest];
                            _queue.Remove(oldest);
                        }
                    }
                    else if (!TakeTurn(out turn))
                    {
                        _draining = false;
                        return;
                    }
                }

                if (job != null)
                {
                    try
                    {
                        Render(job.Key, job.Yaw, job.Pitch, job.Side);
                    }
                    catch
                    {
                        // A renderer that refuses one angle must not take the shelf down with it.
                    }

                    try
                    {
                        job.Paint?.Invoke();
                    }
                    catch
                    {
                        // The shelf may be gone; its request dies with it.
                    }

                    continue;
                }

                if (turn != null)
                {
                    try
                    {
                        StepTurn(turn);
                    }
                    catch
                    {
                        // One refused step is skipped; the rest of the circle is still worth drawing.
                    }
                }
            }
        }

        // The next step of the nearest unfinished heavy circle, if there is one. Callers hold the gate.
        private static bool TakeTurn(out TurnJob job)
        {
            job = null!;
            for (int i = 0; i < _turns.Count; i++)
            {
                TurnJob turn = _turns[i];
                if (turn.Next >= turn.View.TurnCount)
                {
                    _turns.RemoveAt(i);
                    i--;
                    continue;
                }

                job = turn;
                return true;
            }

            return false;
        }

        // Draws one step of a heavy piece's circle and files it where the shelf looks for a
        // turning frame.
        private static void StepTurn(TurnJob turn)
        {
            int at;
            lock (_gate)
            {
                at = turn.Next++;
            }

            if (at >= turn.View.TurnCount || turn.View.Turn == null)
            {
                return;
            }

            Shot shot = RenderTurnShot(turn.View, at, TurnSide);
            lock (_gate)
            {
                turn.View.Turn[at] = shot;
            }
        }

        // Plans the circle the first time a heavy piece is asked for: one frame per small step,
        // drawn between the angles the hand asks for.
        private static void PlanTurn(string key, View view)
        {
            lock (_gate)
            {
                if (view.Turn != null)
                {
                    return;
                }

                view.TurnCount = (int)Math.Round(2 * Math.PI / TurnStep);
                view.Turn = new Dictionary<int, Shot>(view.TurnCount);
                _turns.Add(new TurnJob
                {
                    Key = key,
                    View = view,
                });
            }

            Kick();
        }

        private static void PostWatch()
        {
            try
            {
                Ensure();
                _pump!.BeginInvoke(new Action(Watch), DispatcherPriority.Background);
            }
            catch
            {
                // The worker is gone with the window.
            }
        }

        private static void Watch()
        {
            if (_pump == null)
            {
                return;
            }

            if (_idle == null)
            {
                _idle = new DispatcherTimer(DispatcherPriority.Background, _pump)
                {
                    Interval = TimeSpan.FromMilliseconds(420),
                };
                _idle.Tick += (_, _) => Settle();
            }

            _idle.Stop();
            _idle.Start();
        }

        // The hand has stopped: every piece that asked for a sharp frame gets it now, one at a
        // time, and each finished frame repaints the shelf.
        private static void Settle()
        {
            _idle?.Stop();
            var jobs = new List<SettleJob>();
            lock (_gate)
            {
                jobs.AddRange(_settle.Values);
                _settle.Clear();
            }

            foreach (SettleJob job in jobs)
            {
                try
                {
                    Render(job.Key, job.Yaw, job.Pitch, job.Side);
                }
                catch
                {
                    // One refused sharpening does not cancel the others.
                }

                try
                {
                    job.Paint?.Invoke();
                }
                catch
                {
                    // The shelf may be gone; its request dies with it.
                }
            }
        }

        // The shelf's probe and the harness read one angle at a time through this. It goes through
        // the same worker so a frame is built exactly once and lands in the same cache.
        public static Bitmap? Frame(string key, double yaw, double pitch, int side)
        {
            side = Math.Clamp(side, 48, MaxSide);
            try
            {
                Ensure();
                using var done = new ManualResetEventSlim(false);
                _pump!.Invoke(new Action(() =>
                {
                    try
                    {
                        Render(key, yaw, pitch, side);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        done.Set();
                    }
                }));
                done.Wait(6000);
            }
            catch
            {
                return null;
            }

            return Ready(key, yaw, pitch, side);
        }

        // Where the body actually landed inside the rendered square, so the shelf can stand it on
        // the deck rather than on empty air.
        public static Rectangle Bounds(Bitmap frame)
        {
            BitmapData data = frame.LockBits(
                new Rectangle(0, 0, frame.Width, frame.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new int[frame.Width];
                int top = -1;
                int bottom = -1;
                int left = int.MaxValue;
                int right = -1;
                for (int y = 0; y < frame.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, frame.Width);
                    for (int x = 0; x < frame.Width; x++)
                    {
                        // A marketing shot often bakes a soft shadow under the device; its faint
                        // tail would lift the piece off the deck, so the outline is measured at a
                        // firm alpha rather than at the first visible hint.
                        if (((row[x] >> 24) & 255) < 32)
                        {
                            continue;
                        }

                        if (top < 0)
                        {
                            top = y;
                        }

                        bottom = y;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }
                }

                return top < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            }
            finally
            {
                frame.UnlockBits(data);
            }
        }

        // Whether a user file parses into something drawable. Import is refused here rather than
        // stored and shown as an empty plank later.
        public static bool CanRead(string file) => ReadMesh(file) != null;

        private static void Ensure()
        {
            if (_thread != null)
            {
                return;
            }

            lock (_gate)
            {
                if (_thread != null)
                {
                    return;
                }

                _thread = new Thread(() =>
                {
                    _pump = Dispatcher.CurrentDispatcher;
                    _started.Set();
                    Dispatcher.Run();
                })
                {
                    IsBackground = true,
                    Name = "ControllerBattery.Relief3D",
                };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
                _started.Wait(4000);
            }
        }

        private static void Render(string key, double yaw, double pitch, int side)
        {
            long stamp = Stamp(key);
            Set? set;
            lock (_gate)
            {
                _sets.TryGetValue(key, out set);
            }

            if (set == null || set.Stamp != stamp)
            {
                Set? made = Build(key, stamp);
                lock (_gate)
                {
                    if (made == null)
                    {
                        _sets.Remove(key);
                    }
                    else
                    {
                        _sets[key] = made;
                    }
                }

                set = made;
            }

            if (set == null)
            {
                return;
            }

            View? view;
            double local;
            lock (_gate)
            {
                view = Facing(set, yaw, out local);
            }

            if (view == null)
            {
                return;
            }

            if (view.Heavy)
            {
                PlanTurn(key, view);
            }

            int yb = (int)Math.Round(local / Bucket);
            int pb = (int)Math.Round(pitch / Bucket);
            lock (_gate)
            {
                if (view.Shots.ContainsKey((yb, pb, side)))
                {
                    return;
                }
            }

            Shot shot = RenderShot(view, yb, pb, side);
            lock (_gate)
            {
                if (!view.Shots.ContainsKey((yb, pb, side)))
                {
                    view.Shots[(yb, pb, side)] = shot;
                    Trim(view);
                }
            }
        }

        // The view that holds this angle: every photograph can also be trusted behind itself, so a
        // second copy of the same piece faces the opposite quarter. The picture's own back covers
        // the flip exactly as before when no better photograph exists.
        private static View? Facing(Set set, double yaw, out double local)
        {
            View? best = null;
            double bestD = double.MaxValue;
            local = 0;
            foreach (View view in set.Views)
            {
                // A mesh has its own back, so it is never served by the mirrored copy a photograph
                // borrows: turning past the quarter shows the real back of the piece.
                if (view.Heavy)
                {
                    double own = Math.Abs(Wrap(yaw - view.Angle));
                    if (own < bestD)
                    {
                        bestD = own;
                        best = view;
                        local = Wrap(yaw - view.Angle);
                    }

                    continue;
                }

                for (int mirror = 0; mirror < 2; mirror++)
                {
                    double anchor = view.Angle + mirror * Math.PI;
                    double d = Math.Abs(Wrap(yaw - anchor));
                    if (d < bestD)
                    {
                        bestD = d;
                        best = view;
                        local = Wrap(yaw - view.Angle);
                    }
                }
            }

            return best;
        }

        private static double Wrap(double angle)
        {
            while (angle > Math.PI)
            {
                angle -= 2 * Math.PI;
            }

            while (angle < -Math.PI)
            {
                angle += 2 * Math.PI;
            }

            return angle;
        }

        private static long Stamp(string key)
        {
            long stamp = 17;
            try
            {
                var files = new List<string>();
                if (UserModel.Cached(key) is string model)
                {
                    files.Add(model);
                }

                if (UserPicture.Cached(key) is string picture)
                {
                    files.Add(picture);
                }

                foreach (string view in UserPicture.Views(key))
                {
                    files.Add(view);
                }

                foreach (string file in files)
                {
                    var info = new FileInfo(file);
                    stamp = stamp * 31 + (info.Length ^ info.LastWriteTimeUtc.Ticks);
                }
            }
            catch
            {
                return 0;
            }

            return stamp;
        }

        private static Set? Build(string key, long stamp)
        {
            if (UserModel.Cached(key) is string modelFile)
            {
                MeshGeometry3D? mesh = ReadMesh(modelFile);
                if (mesh == null)
                {
                    return null;
                }

                View? only = MakeModelView(mesh);
                return only == null ? null : new Set { Stamp = stamp, Views = new[] { only } };
            }

            using Bitmap? main = Cutout.Get(key);
            if (main == null)
            {
                return null;
            }

            var made = new List<View>();
            if (MakePictureView(main, 0) is View front)
            {
                made.Add(front);
            }

            // A maker's other photographs of the same device are kept only when the silhouette's
            // own proportions say the camera moved. Another colourway or a second crop of the same
            // angle has the same proportions and would only lie about the side of the piece.
            double mainAspect = main.Width / (double)main.Height;
            var sides = new List<(double Off, Bitmap Cut)>();
            for (int i = 1; i <= 3; i++)
            {
                Bitmap? cut = Cutout.Get(key, i);
                if (cut == null)
                {
                    continue;
                }

                double aspect = cut.Width / (double)cut.Height;
                double off = Math.Abs(Math.Log(aspect / mainAspect));
                if (off < 0.20)
                {
                    cut.Dispose();
                    continue;
                }

                sides.Add((off, cut));
            }

            sides.Sort((a, b) => b.Off.CompareTo(a.Off));
            for (int i = 0; i < sides.Count && i < 2; i++)
            {
                using Bitmap cut = sides[i].Cut;
                double angle = i == 0 ? Math.PI / 2 : -Math.PI / 2;
                if (MakePictureView(cut, angle) is View view)
                {
                    made.Add(view);
                }
            }

            return made.Count == 0 ? null : new Set { Stamp = stamp, Views = made.ToArray() };
        }

        private static View? MakePictureView(Bitmap cut, double angle)
        {
            MeshGeometry3D? mesh = Lift(cut, out double spanX, out double spanY);
            if (mesh == null)
            {
                return null;
            }

            var material = new MaterialGroup();
            Media.ImageBrush? brush = Brush(cut, 1.0);
            if (brush != null)
            {
                material.Children.Add(new DiffuseMaterial(brush));
                Media.ImageBrush? lift = Brush(cut, 0.18);
                if (lift != null)
                {
                    material.Children.Add(new EmissiveMaterial(lift));
                }
            }
            else
            {
                material.Children.Add(new DiffuseMaterial(new Media.SolidColorBrush(Media.Color.FromRgb(206, 199, 184))));
            }

            material.Children.Add(new SpecularMaterial(new Media.SolidColorBrush(Media.Color.FromArgb(96, 255, 255, 255)), 34));
            return MakeView(mesh, material, spanX, spanY, angle);
        }

        // A mesh he brought himself has no texture of its own, so it is shown as a lit print of the
        // same warm stone the shelf uses for a device without a picture: neutral enough that the
        // shape, not a guessed colour, is what the shelf shows.
        private static View? MakeModelView(MeshGeometry3D mesh)
        {
            // A brought mesh has no picture of its own, so it is shown as a matte clay print. The
            // lights are toned down for it: the picture views are lit to sit bright behind a photo,
            // and that same key light would burn a bare surface to paper white.
            var body = Media.Color.FromRgb(198, 190, 176);
            var material = new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new Media.SolidColorBrush(body)));
            material.Children.Add(new SpecularMaterial(new Media.SolidColorBrush(Media.Color.FromArgb(52, 255, 252, 246)), 22));
            material.Children.Add(new EmissiveMaterial(new Media.SolidColorBrush(Media.Color.FromArgb(18, body.R, body.G, body.B))));

            double halfX = 0;
            double halfY = 0;
            foreach (Point3D point in mesh.Positions)
            {
                halfX = Math.Max(halfX, Math.Abs(point.X));
                halfY = Math.Max(halfY, Math.Abs(point.Y));
            }

            View fine = MakeView(mesh, material, halfX <= 0 ? 1 : halfX, halfY <= 0 ? 1 : halfY, 0, heavy: true);
            return fine;
        }

        private static View MakeView(MeshGeometry3D mesh, MaterialGroup material, double spanX, double spanY, double angle, bool heavy = false)
        {
            var yaw = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
            var pitch = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
            var group = new Transform3DGroup();
            group.Children.Add(new RotateTransform3D(pitch));
            group.Children.Add(new RotateTransform3D(yaw));

            // The flat ring the mesh keeps just past the outline shares the piece's picture on both
            // faces, so where the picture is clear the ring stays clear instead of showing as a
            // dark plate around the body.
            var body = new GeometryModel3D(mesh, material)
            {
                BackMaterial = material,
                Transform = group,
            };

            var scene = new Model3DGroup();
            if (heavy)
            {
                scene.Children.Add(new AmbientLight(Media.Color.FromRgb(64, 66, 72)));
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(150, 143, 128), new Vector3D(-0.45, -0.65, -1)));
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(52, 58, 68), new Vector3D(0.7, 0.15, -0.7)));
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(64, 72, 86), new Vector3D(0.35, 0.25, 0.9)));
            }
            else
            {
                scene.Children.Add(new AmbientLight(Media.Color.FromRgb(96, 98, 106)));
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(255, 246, 232), new Vector3D(-0.45, -0.65, -1)));
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(96, 104, 118), new Vector3D(0.7, 0.15, -0.7)));
                // A cool rim from behind the case: it rides the rounded edge, so the silhouette reads
                // as a turned surface rather than a cut edge even when the piece faces the glass.
                scene.Children.Add(new DirectionalLight(Media.Color.FromRgb(122, 134, 158), new Vector3D(0.35, 0.25, 0.9)));
            }

            scene.Children.Add(body);

            // The camera pulls back just enough for the whole piece at any turn, so a keyboard and
            // a mouse stand the same distance from the glass.
            double reach = 1.18 * Math.Max(spanX, spanY);
            double distance = reach / Math.Tan(36 * Math.PI / 360.0);
            var camera = new PerspectiveCamera(new Point3D(0, 0.06, distance), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 36);
            var port = new Viewport3D { Camera = camera };
            port.Children.Add(new ModelVisual3D { Content = scene });

            var view = new View { Angle = angle, YawRot = yaw, PitchRot = pitch, Port = port, Heavy = heavy };

            // The home frame is measured once, facing the glass, and remembered as fractions of the
            // square so the shelf can fit the piece at any render size.
            Shot home = RenderShot(view, 0, 0, HomeSide);
            Rectangle bounds = home.Bounds;
            if (bounds.Width > 0 && bounds.Height > 0)
            {
                view.Home = new RectangleF(
                    bounds.X / (float)HomeSide, bounds.Y / (float)HomeSide,
                    bounds.Width / (float)HomeSide, bounds.Height / (float)HomeSide);
            }

            view.Shots[(0, 0, HomeSide)] = home;
            return view;
        }

        private static Shot RenderShot(View view, int yawBucket, int pitchBucket, int side) =>
            RenderAt(view, yawBucket * Bucket, pitchBucket * Bucket, side, yawBucket, pitchBucket);

        // One step of a heavy piece's turn circle, at the step's own angle.
        private static Shot RenderTurnShot(View view, int index, int side) =>
            RenderAt(view, index * TurnStep, 0, side, index, 0);

        private static Shot RenderAt(View view, double yaw, double pitch, int side, int yawBucket, int pitchBucket)
        {
            view.YawRot.Angle = yaw * 180.0 / Math.PI;
            view.PitchRot.Angle = pitch * 180.0 / Math.PI;
            int over = view.Heavy ? 1 : Over;
            int wide = side <= Quick ? side : Math.Min(side * over, MaxSide * over);
            if (Math.Abs(view.Port.Width - wide) > 0.5)
            {
                view.Port.Width = wide;
                view.Port.Height = wide;
            }

            // A view that has never been through a layout pass has no size, and an unsized view
            // renders nothing at all.
            view.Port.Measure(new WpfSize(wide, wide));
            view.Port.Arrange(new WpfRect(0, 0, wide, wide));
            view.Port.UpdateLayout();

            var render = new RenderTargetBitmap(wide, wide, 96, 96, Media.PixelFormats.Pbgra32);
            render.Render(view.Port);


            using var big = new Bitmap(wide, wide, PixelFormat.Format32bppPArgb);
            BitmapData pixels = big.LockBits(new Rectangle(0, 0, wide, wide), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                render.CopyPixels(Int32Rect.Empty, pixels.Scan0, pixels.Stride * wide, pixels.Stride);
            }
            finally
            {
                big.UnlockBits(pixels);
            }

            var output = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (var fold = Graphics.FromImage(output))
            {
                fold.CompositingMode = CompositingMode.SourceCopy;
                fold.CompositingQuality = CompositingQuality.HighQuality;
                fold.InterpolationMode = InterpolationMode.HighQualityBicubic;
                fold.PixelOffsetMode = PixelOffsetMode.HighQuality;
                fold.SmoothingMode = SmoothingMode.HighQuality;
                fold.DrawImage(big, new Rectangle(0, 0, side, side), new Rectangle(0, 0, wide, wide), GraphicsUnit.Pixel);
            }

            return new Shot
            {
                Yaw = yawBucket,
                Pitch = pitchBucket,
                Side = side,
                Art = output,
                Bounds = Bounds(output),
                Used = Environment.TickCount64,
            };
        }

        // The small tier is a turntable and is kept wide; the sharp frames are one per resting
        // angle, so only the newest handful are worth the memory they take.
        private static void Trim(View view)
        {
            foreach (var tier in view.Shots.GroupBy(p => p.Value.Side).ToList())
            {
                // A drag only ever looks back a few degrees, so a couple of dozen turning frames
                // is plenty; the sharp tier is one frame per resting angle.
                int keep = tier.Key <= Quick ? 48 : 6;
                if (tier.Count() <= keep)
                {
                    continue;
                }

                foreach (var pair in tier.OrderBy(p => p.Value.Used).Take(tier.Count() - keep).ToList())
                {
                    view.Shots.Remove(pair.Key);
                }
            }
        }

        private static Media.ImageBrush? Brush(Bitmap cut, double opacity)
        {
            try
            {
                using var stream = new MemoryStream();
                cut.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return new Media.ImageBrush(image) { Stretch = Media.Stretch.Fill, Opacity = opacity };
            }
            catch
            {
                return null;
            }
        }

        // The picture's own outline becomes the piece: its edge is kept, its inside is raised into
        // a smooth relief, and the whole thing is closed by a mirrored back so a turn shows a body
        // rather than the back of a sheet of paper.
        private static MeshGeometry3D? Lift(Bitmap cut, out double spanX, out double spanY)
        {
            spanX = 1;
            spanY = 1;
            int w = cut.Width;
            int h = cut.Height;
            if (w < 8 || h < 8)
            {
                return null;
            }

            var pixels = new int[w * h];
            using (var flat = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(flat))
                {
                    g.DrawImage(cut, 0, 0, w, h);
                }

                BitmapData data = flat.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                }
                finally
                {
                    flat.UnlockBits(data);
                }
            }

            int cells = Grid + 1;
            var inside = new bool[cells * cells];
            for (int iy = 0; iy < cells; iy++)
            {
                int sy = Math.Min(h - 1, iy * h / Grid);
                for (int ix = 0; ix < cells; ix++)
                {
                    int sx = Math.Min(w - 1, ix * w / Grid);
                    inside[iy * cells + ix] = ((pixels[sy * w + sx] >> 24) & 255) >= 128;
                }
            }

            // Distance from the outline, as two passes of a chamfer: the inside of the outline
            // rises smoothly to a flat face and its edge rounds off.
            var dist = new double[cells * cells];
            for (int i = 0; i < dist.Length; i++)
            {
                dist[i] = inside[i] ? 1e9 : 0;
            }

            for (int iy = 0; iy < cells; iy++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int at = iy * cells + ix;
                    if (dist[at] == 0)
                    {
                        continue;
                    }

                    if (ix > 0) dist[at] = Math.Min(dist[at], dist[at - 1] + 1);
                    if (iy > 0)
                    {
                        dist[at] = Math.Min(dist[at], dist[at - cells] + 1);
                        if (ix > 0) dist[at] = Math.Min(dist[at], dist[at - cells - 1] + 1.414);
                        if (ix < cells - 1) dist[at] = Math.Min(dist[at], dist[at - cells + 1] + 1.414);
                    }
                }
            }

            for (int iy = cells - 1; iy >= 0; iy--)
            {
                for (int ix = cells - 1; ix >= 0; ix--)
                {
                    int at = iy * cells + ix;
                    if (dist[at] == 0)
                    {
                        continue;
                    }

                    if (ix < cells - 1) dist[at] = Math.Min(dist[at], dist[at + 1] + 1);
                    if (iy < cells - 1)
                    {
                        dist[at] = Math.Min(dist[at], dist[at + cells] + 1);
                        if (ix < cells - 1) dist[at] = Math.Min(dist[at], dist[at + cells + 1] + 1.414);
                        if (ix > 0) dist[at] = Math.Min(dist[at], dist[at + cells - 1] + 1.414);
                    }
                }
            }

            // The chamfer counts whole cells, so the slope would come out in terraces; one soft
            // 3x3 pass over the field makes the rounded edge read as a curve instead of layers.
            var softened = new double[dist.Length];
            for (int iy = 0; iy < cells; iy++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int at = iy * cells + ix;
                    if (!inside[at])
                    {
                        continue;
                    }

                    double sum = 0;
                    int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int y = iy + dy;
                        if (y < 0 || y >= cells)
                        {
                            continue;
                        }

                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int x = ix + dx;
                            if (x < 0 || x >= cells)
                            {
                                continue;
                            }

                            sum += dist[y * cells + x];
                            n++;
                        }
                    }

                    softened[at] = sum / n;
                }
            }

            dist = softened;

            double falloff = Math.Max(3.0, Grid * 0.085);
            spanX = w / (double)Math.Max(w, h);
            spanY = h / (double)Math.Max(w, h);

            // A plate of even thickness still looks pasted on when it turns, so the body is carved
            // by the shape itself: where the silhouette is wide the hand expects a grip, where it
            // is narrow a neck. Wide flat things are the exception in the other direction; a
            // keyboard that turned into a loaf would read worse than a card.
            double ratio = spanX / Math.Max(1e-3, spanY);
            double slab = Math.Clamp(1.4 / ratio, 0.28, 1.0);
            double crown = Math.Max(6.0, Grid * 0.55);
            var mesh = new MeshGeometry3D();
            var front = new int[cells * cells];
            var back = new int[cells * cells];
            var height = new double[cells * cells];
            for (int iy = 0; iy < cells; iy++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int at = iy * cells + ix;
                    if (!inside[at])
                    {
                        continue;
                    }

                    double rim = Smooth(Math.Min(1, dist[at] / falloff));
                    double swell = Smooth(Math.Min(1, dist[at] / crown));
                    height[at] = rim * HalfThickness * slab * (0.55 + 0.55 * swell);
                }
            }

            // The chamfer still counts in whole cells, and a stepped slope reads as ribbing once
            // the piece is turned far enough for the light to rake across it. The field itself is
            // blurred until those steps are gone.
            for (int pass = 0; pass < 6; pass++)
            {
                var dull = new double[height.Length];
                for (int iy = 0; iy < cells; iy++)
                {
                    for (int ix = 0; ix < cells; ix++)
                    {
                        int at = iy * cells + ix;
                        if (!inside[at])
                        {
                            continue;
                        }

                        double sum = 0;
                        int n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int y = iy + dy;
                            if (y < 0 || y >= cells)
                            {
                                continue;
                            }

                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int x = ix + dx;
                                if (x < 0 || x >= cells)
                                {
                                    continue;
                                }

                                sum += height[y * cells + x];
                                n++;
                            }
                        }

                        dull[at] = sum / n;
                    }
                }

                height = dull;
            }

            // The face is a dome, so each corner is given the slope of the height field beside it.
            // Without this WPF shades every triangle flat and the rounded edge comes out corrugated.
            double stepX = 2 * spanX / Grid;
            double stepY = 2 * spanY / Grid;
            var normals = new Vector3D[cells * cells];
            for (int iy = 0; iy < cells; iy++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int at = iy * cells + ix;
                    double left = height[iy * cells + Math.Max(0, ix - 1)];
                    double right = height[iy * cells + Math.Min(cells - 1, ix + 1)];
                    double above = height[Math.Max(0, iy - 1) * cells + ix];
                    double below = height[Math.Min(cells - 1, iy + 1) * cells + ix];
                    var n = new Vector3D(-(right - left) / stepX, (below - above) / stepY, 1);
                    n.Normalize();
                    normals[at] = n;
                }
            }

            for (int iy = 0; iy < cells; iy++)
            {
                for (int ix = 0; ix < cells; ix++)
                {
                    int at = iy * cells + ix;
                    double rise = height[at];
                    Vector3D n = normals[at];
                    front[at] = mesh.Positions.Count;
                    mesh.Positions.Add(new Point3D(
                        (ix / (double)Grid * 2 - 1) * spanX,
                        (1 - iy / (double)Grid * 2) * spanY,
                        rise));
                    mesh.Normals.Add(n);
                    mesh.TextureCoordinates.Add(new WpfPoint(ix / (double)Grid, iy / (double)Grid));
                    back[at] = mesh.Positions.Count;
                    mesh.Positions.Add(new Point3D(
                        (ix / (double)Grid * 2 - 1) * spanX,
                        (1 - iy / (double)Grid * 2) * spanY,
                        -rise));
                    mesh.Normals.Add(new Vector3D(n.X, n.Y, -n.Z));
                    mesh.TextureCoordinates.Add(new WpfPoint(ix / (double)Grid, iy / (double)Grid));
                }
            }

            bool Solid(int ix, int iy) => inside[iy * cells + ix];

            for (int iy = 0; iy < Grid; iy++)
            {
                for (int ix = 0; ix < Grid; ix++)
                {
                    if (!Solid(ix, iy) && !Solid(ix + 1, iy) && !Solid(ix, iy + 1) && !Solid(ix + 1, iy + 1))
                    {
                        continue;
                    }

                    int a = iy * cells + ix;
                    int b = a + 1;
                    int c = a + cells;
                    int d = c + 1;

                    mesh.TriangleIndices.Add(front[a]);
                    mesh.TriangleIndices.Add(front[c]);
                    mesh.TriangleIndices.Add(front[b]);
                    mesh.TriangleIndices.Add(front[b]);
                    mesh.TriangleIndices.Add(front[c]);
                    mesh.TriangleIndices.Add(front[d]);

                    mesh.TriangleIndices.Add(back[a]);
                    mesh.TriangleIndices.Add(back[b]);
                    mesh.TriangleIndices.Add(back[c]);
                    mesh.TriangleIndices.Add(back[b]);
                    mesh.TriangleIndices.Add(back[d]);
                    mesh.TriangleIndices.Add(back[c]);
                }
            }

            // The face and its mirrored back otherwise meet only in a line, and a steep turn looks
            // through the space between them. A wall on every outline segment makes the body solid.
            double wallX = spanX;
            double wallY = spanY;
            for (int iy = 0; iy < Grid; iy++)
            {
                for (int ix = 0; ix < Grid; ix++)
                {
                    int a = iy * cells + ix;
                    int r = a + 1;
                    int d = a + cells;
                    if (inside[a] != inside[r])
                    {
                        Wall(inside[a] ? a : r, inside[a] ? r : a);
                    }

                    if (inside[a] != inside[d])
                    {
                        Wall(inside[a] ? a : d, inside[a] ? d : a);
                    }
                }
            }

            void Wall(int a, int b)
            {
                int ax = a % cells;
                int ay = a / cells;
                int bx = b % cells;
                int by = b / cells;
                var edge = new Vector3D(bx - ax, ay - by, 0);
                edge.Normalize();

                Point3D pa = new((ax / (double)Grid * 2 - 1) * wallX, (1 - ay / (double)Grid * 2) * wallY, height[a]);
                Point3D pb = new((bx / (double)Grid * 2 - 1) * wallX, (1 - by / (double)Grid * 2) * wallY, height[b]);
                var uv = new WpfPoint(ax / (double)Grid, ay / (double)Grid);

                int fa = mesh.Positions.Count;
                mesh.Positions.Add(pa);
                mesh.Positions.Add(new Point3D(pa.X, pa.Y, -height[a]));
                mesh.Positions.Add(pb);
                mesh.Positions.Add(new Point3D(pb.X, pb.Y, -height[b]));
                for (int k = 0; k < 4; k++)
                {
                    mesh.Normals.Add(edge);
                    mesh.TextureCoordinates.Add(uv);
                }

                mesh.TriangleIndices.Add(fa);
                mesh.TriangleIndices.Add(fa + 1);
                mesh.TriangleIndices.Add(fa + 3);
                mesh.TriangleIndices.Add(fa);
                mesh.TriangleIndices.Add(fa + 3);
                mesh.TriangleIndices.Add(fa + 2);
            }

            if (mesh.TriangleIndices.Count == 0)
            {
                return null;
            }

            return mesh;
        }

        private static double Smooth(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }

        // A file he brought: Wavefront .obj read for its own vertex list and faces (polygons are
        // fanned), and .stl read in either of its two spellings. Positions are centred and scaled
        // so the piece stands the same size as every other on the shelf.
        private static MeshGeometry3D? ReadMesh(string file)
        {
            try
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".obj")
                {
                    return ReadObj(file);
                }

                if (ext == ".stl")
                {
                    return ReadStl(file);
                }
            }
            catch
            {
            }

            return null;
        }

        private const int MaxVertices = 3_000_000;
        private const int MaxTriangles = 3_000_000;

        private static MeshGeometry3D? ReadObj(string file)
        {
            var points = new List<Point3D>();
            var faces = new List<int>();
            foreach (string line in File.ReadLines(file))
            {
                if (line.Length < 2)
                {
                    continue;
                }

                if (line[0] == 'v' && char.IsWhiteSpace(line[1]))
                {
                    string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4
                        || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                        || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                        || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    {
                        continue;
                    }

                    if (points.Count >= MaxVertices)
                    {
                        break;
                    }

                    points.Add(new Point3D(x, y, z));
                }
                else if (line[0] == 'f' && char.IsWhiteSpace(line[1]))
                {
                    string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4)
                    {
                        continue;
                    }

                    var corner = new int[parts.Length - 1];
                    bool ok = true;
                    for (int i = 1; i < parts.Length; i++)
                    {
                        string head = parts[i].Split('/')[0];
                        if (!int.TryParse(head, NumberStyles.Integer, CultureInfo.InvariantCulture, out int at))
                        {
                            ok = false;
                            break;
                        }

                        corner[i - 1] = at < 0 ? points.Count + at : at - 1;
                        if (corner[i - 1] < 0 || corner[i - 1] >= points.Count)
                        {
                            ok = false;
                            break;
                        }
                    }

                    if (!ok)
                    {
                        continue;
                    }

                    for (int i = 1; i < corner.Length - 1; i++)
                    {
                        if (faces.Count >= MaxTriangles * 3)
                        {
                            break;
                        }

                        faces.Add(corner[0]);
                        faces.Add(corner[i]);
                        faces.Add(corner[i + 1]);
                    }
                }
            }

            return Pack(points, faces);
        }

        private static MeshGeometry3D? ReadStl(string file)
        {
            byte[] bytes = File.ReadAllBytes(file);
            var points = new List<Point3D>();
            var faces = new List<int>();

            bool binary = bytes.Length > 84
                && 84 + 50L * BitConverter.ToUInt32(bytes, 80) == bytes.Length;
            if (binary)
            {
                uint count = Math.Min(BitConverter.ToUInt32(bytes, 80), MaxTriangles);
                int at = 84;
                for (int i = 0; i < count && at + 50 <= bytes.Length; i++, at += 50)
                {
                    for (int v = 1; v <= 3; v++)
                    {
                        faces.Add(points.Count);
                        points.Add(new Point3D(
                            BitConverter.ToSingle(bytes, at + v * 12),
                            BitConverter.ToSingle(bytes, at + v * 12 + 4),
                            BitConverter.ToSingle(bytes, at + v * 12 + 8)));
                    }
                }
            }
            else
            {
                foreach (string line in File.ReadLines(file))
                {
                    string text = line.Trim();
                    if (!text.StartsWith("vertex ", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string[] parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4
                        || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
                        || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
                        || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    {
                        continue;
                    }

                    if (points.Count >= MaxVertices)
                    {
                        break;
                    }

                    faces.Add(points.Count);
                    points.Add(new Point3D(x, y, z));
                }
            }

            return Pack(points, faces);
        }

        private static MeshGeometry3D? Pack(List<Point3D> points, List<int> faces)
        {
            if (points.Count < 3 || faces.Count < 3)
            {
                return null;
            }

            var low = new Point3D(double.MaxValue, double.MaxValue, double.MaxValue);
            var high = new Point3D(double.MinValue, double.MinValue, double.MinValue);
            foreach (Point3D point in points)
            {
                low = new Point3D(Math.Min(low.X, point.X), Math.Min(low.Y, point.Y), Math.Min(low.Z, point.Z));
                high = new Point3D(Math.Max(high.X, point.X), Math.Max(high.Y, point.Y), Math.Max(high.Z, point.Z));
            }

            double cx = (low.X + high.X) / 2;
            double cy = (low.Y + high.Y) / 2;
            double cz = (low.Z + high.Z) / 2;
            double size = Math.Max(high.X - low.X, Math.Max(high.Y - low.Y, high.Z - low.Z));
            if (size <= 0 || double.IsNaN(size) || double.IsInfinity(size))
            {
                return null;
            }

            double k = 2.0 / size;
            var placed = new Point3D[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                placed[i] = new Point3D((points[i].X - cx) * k, (points[i].Y - cy) * k, (points[i].Z - cz) * k);
            }

            // A print-quality model can carry far more triangles than a shelf piece can turn:
            // a million-triangle scan would take a second per angle. The vertices are gathered
            // into a fine grid and the triangles that collapse to a line or a point are dropped;
            // at this resolution that only removes detail finer than a fraction of a millimetre
            // on the real part, and it halves the work per frame.
            return faces.Count / 3 > 90_000 ? Weld(placed, faces, 160) : Assemble(placed, faces);
        }

        // Gathers vertices into a grid of this many cells and drops the triangles that collapse to
        // a line or a point.
        private static MeshGeometry3D? Weld(Point3D[] placed, List<int> faces, int cells)
        {
            var map = new Dictionary<(int X, int Y, int Z), int>(placed.Length);
            var merged = new List<Point3D>(placed.Length / 2);
            var remap = new int[placed.Length];
            for (int i = 0; i < placed.Length; i++)
            {
                Point3D point = placed[i];
                var cell = (
                    (int)Math.Round(point.X * cells / 2),
                    (int)Math.Round(point.Y * cells / 2),
                    (int)Math.Round(point.Z * cells / 2));
                if (!map.TryGetValue(cell, out int at))
                {
                    at = merged.Count;
                    map[cell] = at;
                    merged.Add(new Point3D(cell.Item1 * 2.0 / cells, cell.Item2 * 2.0 / cells, cell.Item3 * 2.0 / cells));
                }

                remap[i] = at;
            }

            var kept = new List<int>(faces.Count);
            for (int i = 0; i + 2 < faces.Count; i += 3)
            {
                int a = remap[faces[i]];
                int b = remap[faces[i + 1]];
                int c = remap[faces[i + 2]];
                if (a == b || b == c || a == c)
                {
                    continue;
                }

                kept.Add(a);
                kept.Add(b);
                kept.Add(c);
            }

            return Assemble(merged.ToArray(), kept);
        }

        private static MeshGeometry3D? Assemble(Point3D[] placed, List<int> tris)
        {
            if (placed.Length < 3 || tris.Count < 3)
            {
                return null;
            }

            var mesh = new MeshGeometry3D();
            foreach (Point3D point in placed)
            {
                mesh.Positions.Add(point);
            }

            foreach (int face in tris)
            {
                mesh.TriangleIndices.Add(face);
            }

            // WPF needs a normal per vertex to shade anything: without them a bare surface reads as
            // one flat white cut-out. Each triangle's normal is added to its corners, which shades
            // a shared-vertex mesh smoothly and a facet-per-triangle STL flat, as each should be.
            var normals = new Vector3D[placed.Length];
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                Point3D p0 = placed[tris[i]];
                Point3D p1 = placed[tris[i + 1]];
                Point3D p2 = placed[tris[i + 2]];
                var face = Vector3D.CrossProduct(new Vector3D(p1.X - p0.X, p1.Y - p0.Y, p1.Z - p0.Z), new Vector3D(p2.X - p0.X, p2.Y - p0.Y, p2.Z - p0.Z));
                normals[tris[i]] += face;
                normals[tris[i + 1]] += face;
                normals[tris[i + 2]] += face;
            }

            foreach (Vector3D normal in normals)
            {
                Vector3D unit = normal;
                if (unit.LengthSquared > 0)
                {
                    unit.Normalize();
                }
                else
                {
                    unit = new Vector3D(0, 0, 1);
                }

                mesh.Normals.Add(unit);
            }

            return mesh;
        }
    }
}
