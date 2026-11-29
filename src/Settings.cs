using System;
using System.IO;

namespace MouseFollower
{
    internal enum Placement
    {
        /// <summary>Parked just past the right edge of the desktop. Invisible, still capturable.</summary>
        OffScreen,
        /// <summary>On the primary monitor, pinned behind every other window, click-through.</summary>
        Behind,
        /// <summary>A normal window on the primary monitor (for checking it works).</summary>
        Visible,
    }

    internal sealed class Settings
    {
        public int Width = 1920;
        public int Height = 1080;
        public int Fps = 30;
        public int SwitchDelayMs = 250;
        public bool ShowCursor = true;
        public bool ShowInTaskbar = true;
        public Placement Placement = Placement.OffScreen;

        public bool FirstRun;

        private static string Dir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MouseFollower");

        private static string FilePath => Path.Combine(Dir, "settings.ini");

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath))
                {
                    s.FirstRun = true;
                    return s;
                }

                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    int i = raw.IndexOf('=');
                    if (i <= 0) continue;
                    string k = raw.Substring(0, i).Trim();
                    string v = raw.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "Width": int.TryParse(v, out s.Width); break;
                        case "Height": int.TryParse(v, out s.Height); break;
                        case "Fps": int.TryParse(v, out s.Fps); break;
                        case "SwitchDelayMs": int.TryParse(v, out s.SwitchDelayMs); break;
                        case "ShowCursor": bool.TryParse(v, out s.ShowCursor); break;
                        case "ShowInTaskbar": bool.TryParse(v, out s.ShowInTaskbar); break;
                        case "Placement":
                            if (Enum.TryParse(v, true, out Placement p)) s.Placement = p;
                            break;
                    }
                }
            }
            catch
            {
                // Bad or unreadable file: fall back to defaults.
            }

            if (s.Width < 320 || s.Width > 7680 || s.Height < 240 || s.Height > 4320) { s.Width = 1920; s.Height = 1080; }
            if (s.Fps < 5 || s.Fps > 144) s.Fps = 30;
            if (s.SwitchDelayMs < 0 || s.SwitchDelayMs > 5000) s.SwitchDelayMs = 250;
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new[]
                {
                    "Width=" + Width,
                    "Height=" + Height,
                    "Fps=" + Fps,
                    "SwitchDelayMs=" + SwitchDelayMs,
                    "ShowCursor=" + ShowCursor,
                    "ShowInTaskbar=" + ShowInTaskbar,
                    "Placement=" + Placement,
                });
            }
            catch
            {
                // Not fatal; settings just won't persist.
            }
        }
    }
}
