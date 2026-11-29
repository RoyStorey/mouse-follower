using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MouseFollower
{
    internal sealed class TrayContext : ApplicationContext
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "MouseFollower";

        private readonly Settings _s;
        private readonly MirrorForm _form;
        private readonly NotifyIcon _tray;
        private readonly Icon _icon;
        private ToolStripMenuItem _pauseItem;

        public TrayContext()
        {
            _s = Settings.Load();
            _icon = CreateIcon();

            _form = new MirrorForm(_s, _icon);
            _form.Show();

            _tray = new NotifyIcon
            {
                Icon = _icon,
                Text = "Mouse Follower",
                Visible = true,
                ContextMenuStrip = BuildMenu(),
            };
            _tray.DoubleClick += (o, e) => TogglePause();

            if (_s.FirstRun)
            {
                _s.Save();
                _tray.ShowBalloonTip(8000, "Mouse Follower is running",
                    "In Discord, click Share Your Screen, then choose the \"Mouse Follower\" window. " +
                    "Settings live in this tray icon.", ToolTipIcon.Info);
            }
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();

            menu.Items.Add(new ToolStripMenuItem("Mouse Follower") { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());

            _pauseItem = new ToolStripMenuItem("Pause (freeze picture)", null, (o, e) => TogglePause());
            menu.Items.Add(_pauseItem);

            var cursor = new ToolStripMenuItem("Show mouse cursor") { Checked = _s.ShowCursor };
            cursor.Click += (o, e) => { _s.ShowCursor = !_s.ShowCursor; cursor.Checked = _s.ShowCursor; Changed(); };
            menu.Items.Add(cursor);

            menu.Items.Add(new ToolStripSeparator());

            menu.Items.Add(Choice("Resolution", new[]
            {
                ("1280 × 720", (1280, 720)),
                ("1600 × 900", (1600, 900)),
                ("1920 × 1080", (1920, 1080)),
                ("2560 × 1440", (2560, 1440)),
                ("3840 × 2160", (3840, 2160)),
            }, () => (_s.Width, _s.Height), v => { _s.Width = v.Item1; _s.Height = v.Item2; }));

            menu.Items.Add(Choice("Frame rate", new[]
            {
                ("15 fps", 15), ("30 fps", 30), ("60 fps", 60),
            }, () => _s.Fps, v => _s.Fps = v));

            menu.Items.Add(Choice("Switch delay", new[]
            {
                ("Instant", 0), ("250 ms", 250), ("500 ms", 500), ("1 second", 1000),
            }, () => _s.SwitchDelayMs, v => _s.SwitchDelayMs = v));

            var window = Choice("Window", new[]
            {
                ("Hidden off-screen (recommended)", Placement.OffScreen),
                ("Behind other windows", Placement.Behind),
                ("Visible (for testing)", Placement.Visible),
            }, () => _s.Placement, v => _s.Placement = v);
            window.DropDownItems.Add(new ToolStripSeparator());
            var taskbar = new ToolStripMenuItem("Show in taskbar") { Checked = _s.ShowInTaskbar };
            taskbar.Click += (o, e) => { _s.ShowInTaskbar = !_s.ShowInTaskbar; taskbar.Checked = _s.ShowInTaskbar; Changed(); };
            window.DropDownItems.Add(taskbar);
            menu.Items.Add(window);

            menu.Items.Add(new ToolStripSeparator());

            var startup = new ToolStripMenuItem("Start with Windows") { Checked = IsStartupEnabled() };
            startup.Click += (o, e) => { SetStartup(!IsStartupEnabled()); startup.Checked = IsStartupEnabled(); };
            menu.Items.Add(startup);

            menu.Items.Add(new ToolStripMenuItem("Exit", null, (o, e) => Exit()));
            return menu;
        }

        private ToolStripMenuItem Choice<T>(string title, (string Label, T Value)[] options, Func<T> get, Action<T> set)
        {
            var parent = new ToolStripMenuItem(title);
            foreach (var opt in options)
            {
                var item = new ToolStripMenuItem(opt.Label) { Tag = opt.Value };
                item.Click += (o, e) => { set(opt.Value); Changed(); };
                parent.DropDownItems.Add(item);
            }
            parent.DropDownOpening += (o, e) =>
            {
                T current = get();
                foreach (ToolStripItem child in parent.DropDownItems)
                    if (child is ToolStripMenuItem mi && mi.Tag is T v)
                        mi.Checked = Equals(v, current);
            };
            return parent;
        }

        private void Changed()
        {
            _form.ApplySettings(_s);
            _s.Save();
        }

        private void TogglePause()
        {
            _form.Paused = !_form.Paused;
            _pauseItem.Checked = _form.Paused;
            _tray.Text = _form.Paused ? "Mouse Follower (paused)" : "Mouse Follower";
        }

        private static bool IsStartupEnabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key?.GetValue(RunValue) is string v &&
                       v.Trim('"').Equals(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }

        private static void SetStartup(bool on)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) key.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue(RunValue, false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Couldn't change the startup setting:\n" + ex.Message, "Mouse Follower");
            }
        }

        private void Exit()
        {
            _tray.Visible = false;
            _tray.Dispose();
            _form.Shutdown();
            ExitThread();
        }

        /// <summary>Draws a little monitor-with-cursor icon so there's no binary asset to ship.</summary>
        private static Icon CreateIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var screen = new SolidBrush(Color.FromArgb(0x2B, 0x7B, 0xE4)))
                    using (var frame = new Pen(Color.White, 2f))
                    {
                        g.FillRectangle(screen, 2, 4, 28, 19);
                        g.DrawRectangle(frame, 2, 4, 28, 19);
                        g.FillRectangle(Brushes.White, 13, 23, 6, 3);
                        g.FillRectangle(Brushes.White, 9, 26, 14, 3);
                    }
                    var arrow = new[]
                    {
                        new Point(12, 7), new Point(12, 20), new Point(15, 17),
                        new Point(18, 22), new Point(20, 21), new Point(17, 16), new Point(21, 16),
                    };
                    g.FillPolygon(Brushes.White, arrow);
                    g.DrawPolygon(Pens.Black, arrow);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
