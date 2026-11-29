using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using static MouseFollower.Native;

namespace MouseFollower
{
    /// <summary>
    /// The window Discord shares. A background thread copies whichever monitor
    /// the mouse is on into it, scaled (letterboxed) to a fixed output size.
    /// </summary>
    internal sealed class MirrorForm : Form
    {
        public const string WindowTitle = "Mouse Follower";

        // Read by the render thread.
        private volatile IntPtr _hwnd;
        private volatile int _outW = 1920, _outH = 1080, _frameMs = 33, _delayMs = 250;
        private volatile bool _showCursor = true, _paused, _running = true;

        // UI thread only.
        private bool _showInTaskbar = true;
        private Placement _placement = Placement.OffScreen;
        private bool _allowClose;
        private readonly System.Windows.Forms.Timer _keeper;
        private readonly Thread _thread;

        public MirrorForm(Settings s, Icon icon)
        {
            Text = WindowTitle;
            Icon = icon;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true; // real taskbar visibility is controlled through extended styles
            BackColor = Color.Black;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);

            ApplySettings(s, initial: true);

            _keeper = new System.Windows.Forms.Timer { Interval = 500 };
            _keeper.Tick += (o, e) => KeepPlaced();
            _keeper.Start();

            _thread = new Thread(RenderLoop) { IsBackground = true, Name = "MouseFollower.Render" };
            _thread.Start();
        }

        public bool Paused
        {
            get => _paused;
            set => _paused = value;
        }

        public void ApplySettings(Settings s, bool initial = false)
        {
            _outW = s.Width;
            _outH = s.Height;
            _frameMs = Math.Max(1, 1000 / s.Fps);
            _delayMs = s.SwitchDelayMs;
            _showCursor = s.ShowCursor;

            bool stylesChanged = s.ShowInTaskbar != _showInTaskbar || s.Placement != _placement;
            _showInTaskbar = s.ShowInTaskbar;
            _placement = s.Placement;

            if (!initial && stylesChanged && IsHandleCreated) ApplyStyles();
            KeepPlaced();
        }

        public void Shutdown()
        {
            _running = false;
            _keeper.Stop();
            _thread.Join(2000);
            _allowClose = true;
            Close();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= WS_SYSMENU; // looks like a normal app to window pickers
                cp.ExStyle = ComputeExStyle(cp.ExStyle);
                return cp;
            }
        }

        private int ComputeExStyle(int ex)
        {
            // No WS_EX_NOACTIVATE: Discord's picker (like Alt+Tab) skips windows that have it.
            ex &= ~WS_EX_NOACTIVATE;
            ex = _showInTaskbar ? ex | WS_EX_APPWINDOW : ex & ~WS_EX_APPWINDOW;
            if (_placement == Placement.Behind)
                ex |= WS_EX_LAYERED | WS_EX_TRANSPARENT; // click-through
            else
                ex &= ~(WS_EX_LAYERED | WS_EX_TRANSPARENT);
            return ex;
        }

        private void ApplyStyles()
        {
            IntPtr h = Handle;
            int ex = ComputeExStyle(GetWindowLong(h, GWL_EXSTYLE));
            // Hiding and re-showing is what makes the taskbar notice the change.
            ShowWindow(h, SW_HIDE);
            SetWindowLong(h, GWL_EXSTYLE, ex);
            if ((ex & WS_EX_LAYERED) != 0) SetLayeredWindowAttributes(h, 0, 255, LWA_ALPHA);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            ShowWindow(h, SW_SHOWNOACTIVATE);
        }

        private void KeepPlaced()
        {
            if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;

            Point loc;
            if (_placement == Placement.OffScreen)
            {
                var vs = SystemInformation.VirtualScreen;
                loc = new Point(vs.Right + 100, vs.Top);
            }
            else
            {
                loc = Screen.PrimaryScreen.Bounds.Location;
            }

            if (Location != loc) Location = loc;
            var size = new Size(_outW, _outH);
            if (ClientSize != size) ClientSize = size;

            if (_placement == Placement.Behind && IsHandleCreated)
                SetWindowPos(Handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_placement == Placement.Behind) SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA);
            _hwnd = Handle;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _hwnd = IntPtr.Zero;
            base.OnHandleDestroyed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Only the tray "Exit" closes this window.
            if (!_allowClose) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        // ---------------- render thread ----------------

        private struct CursorShape { public int HotX, HotY, W, H; }
        private readonly Dictionary<IntPtr, CursorShape> _cursorCache = new Dictionary<IntPtr, CursorShape>();

        private void RenderLoop()
        {
            timeBeginPeriod(1);
            var clock = Stopwatch.StartNew();
            IntPtr memDC = IntPtr.Zero, memBmp = IntPtr.Zero, oldBmp = IntPtr.Zero;
            int bmpW = 0, bmpH = 0;
            bool haveFrame = false;
            IntPtr current = IntPtr.Zero, pending = IntPtr.Zero;
            long pendingSince = 0;

            try
            {
                while (_running)
                {
                    long frameStart = clock.ElapsedMilliseconds;
                    int w = _outW, h = _outH;

                    IntPtr screenDC = GetDC(IntPtr.Zero);
                    try
                    {
                        if (memDC == IntPtr.Zero || w != bmpW || h != bmpH)
                        {
                            if (memDC != IntPtr.Zero)
                            {
                                SelectObject(memDC, oldBmp);
                                DeleteObject(memBmp);
                                DeleteDC(memDC);
                            }
                            memDC = CreateCompatibleDC(screenDC);
                            memBmp = CreateCompatibleBitmap(screenDC, w, h);
                            oldBmp = SelectObject(memDC, memBmp);
                            SetStretchBltMode(memDC, HALFTONE);
                            SetBrushOrgEx(memDC, 0, 0, IntPtr.Zero);
                            PatBlt(memDC, 0, 0, w, h, BLACKNESS);
                            bmpW = w; bmpH = h;
                            haveFrame = false;
                        }

                        if (!_paused || !haveFrame)
                        {
                            GetCursorPos(out var pt);
                            IntPtr under = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);

                            // Debounced switch so brushing past a screen edge doesn't flicker.
                            if (current == IntPtr.Zero) current = under;
                            if (under != current)
                            {
                                if (under != pending) { pending = under; pendingSince = frameStart; }
                                if (frameStart - pendingSince >= _delayMs) { current = under; pending = IntPtr.Zero; }
                            }
                            else
                            {
                                pending = IntPtr.Zero;
                            }

                            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                            if (!GetMonitorInfo(current, ref mi))
                            {
                                current = under; // monitor was unplugged
                                GetMonitorInfo(current, ref mi);
                            }

                            var r = mi.rcMonitor;
                            int mw = r.Right - r.Left, mh = r.Bottom - r.Top;
                            if (mw > 0 && mh > 0)
                            {
                                double scale = Math.Min((double)w / mw, (double)h / mh);
                                int dw = (int)Math.Round(mw * scale), dh = (int)Math.Round(mh * scale);
                                int dx = (w - dw) / 2, dy = (h - dh) / 2;

                                if (dw != w || dh != h) PatBlt(memDC, 0, 0, w, h, BLACKNESS);

                                if (dw == mw && dh == mh)
                                    BitBlt(memDC, dx, dy, dw, dh, screenDC, r.Left, r.Top, SRCCOPY);
                                else
                                    StretchBlt(memDC, dx, dy, dw, dh, screenDC, r.Left, r.Top, mw, mh, SRCCOPY);

                                if (_showCursor) DrawCursor(memDC, r, scale, dx, dy);
                                haveFrame = true;
                            }
                        }
                    }
                    finally
                    {
                        ReleaseDC(IntPtr.Zero, screenDC);
                    }

                    // Never GetDC(0) here: that would paint onto the real desktop.
                    IntPtr hwnd = _hwnd;
                    if (hwnd != IntPtr.Zero)
                    {
                        IntPtr winDC = GetDC(hwnd);
                        if (winDC != IntPtr.Zero)
                        {
                            BitBlt(winDC, 0, 0, w, h, memDC, 0, 0, SRCCOPY);
                            ReleaseDC(hwnd, winDC);
                        }
                    }

                    long spent = clock.ElapsedMilliseconds - frameStart;
                    int wait = (int)(_frameMs - spent);
                    Thread.Sleep(wait > 0 ? wait : 1);
                }
            }
            finally
            {
                if (memDC != IntPtr.Zero)
                {
                    SelectObject(memDC, oldBmp);
                    DeleteObject(memBmp);
                    DeleteDC(memDC);
                }
                timeEndPeriod(1);
            }
        }

        private void DrawCursor(IntPtr dc, RECT mon, double scale, int dx, int dy)
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
            if (!GetCursorInfo(ref ci) || (ci.flags & CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;

            var p = ci.ptScreenPos;
            if (p.X < mon.Left || p.X >= mon.Right || p.Y < mon.Top || p.Y >= mon.Bottom) return;

            if (!_cursorCache.TryGetValue(ci.hCursor, out var shape))
            {
                if (!TryMeasureCursor(ci.hCursor, out shape)) return;
                if (_cursorCache.Count > 64) _cursorCache.Clear();
                _cursorCache[ci.hCursor] = shape;
            }

            int x = dx + (int)Math.Round((p.X - mon.Left - shape.HotX) * scale);
            int y = dy + (int)Math.Round((p.Y - mon.Top - shape.HotY) * scale);
            int cw = Math.Max(1, (int)Math.Round(shape.W * scale));
            int chh = Math.Max(1, (int)Math.Round(shape.H * scale));
            DrawIconEx(dc, x, y, ci.hCursor, cw, chh, 0, IntPtr.Zero, DI_NORMAL);
        }

        private static bool TryMeasureCursor(IntPtr hCursor, out CursorShape shape)
        {
            shape = default;
            if (!GetIconInfo(hCursor, out var ii)) return false;
            try
            {
                if (GetObject(ii.hbmMask, Marshal.SizeOf(typeof(BITMAP)), out var bm) == 0) return false;
                shape.HotX = ii.xHotspot;
                shape.HotY = ii.yHotspot;
                shape.W = bm.bmWidth;
                // Monochrome cursors stack AND and XOR masks in one double-height bitmap.
                shape.H = ii.hbmColor == IntPtr.Zero ? bm.bmHeight / 2 : bm.bmHeight;
                return shape.W > 0 && shape.H > 0;
            }
            finally
            {
                if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
            }
        }
    }
}
