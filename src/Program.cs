using System;
using System.Threading;
using System.Windows.Forms;

namespace MouseFollower
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            using (var mutex = new Mutex(true, @"Local\MouseFollower.SingleInstance", out bool first))
            {
                if (!first)
                {
                    MessageBox.Show("Mouse Follower is already running. Look for its icon in the system tray.",
                        "Mouse Follower", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
                GC.KeepAlive(mutex);
            }
        }
    }
}
