using System;
using System.ComponentModel;
using System.Reflection;
using System.Windows;
using Forms = System.Windows.Forms;

namespace RandomWall
{
    public partial class MainWindow
    {
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem trayChange;
        private bool exiting, closeAfterApply;

        internal void Restore()
        {
            if (exiting) return;
            closeAfterApply = false;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            if (tray != null) tray.Visible = false;
        }

        private void MinimizeToTray()
        {
            if (tray == null)
            {
                var menu = new Forms.ContextMenuStrip();
                menu.Items.Add("Открыть RandomWall", null, delegate { Restore(); });
                trayChange = new Forms.ToolStripMenuItem("Сменить обои");
                trayChange.Click += async delegate { await Run(Operation.Automatic); };
                menu.Items.Add(trayChange);
                menu.Items.Add(new Forms.ToolStripSeparator());
                menu.Items.Add("Выход", null, delegate { exiting = true; Close(); });
                tray = new Forms.NotifyIcon
                {
                    Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
                    Text = "RandomWall — смена обоев",
                    ContextMenuStrip = menu
                };
                tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e)
                {
                    if (e.Button == Forms.MouseButtons.Left) Restore();
                };
                tray.BalloonTipClicked += delegate { Restore(); };
                RefreshControls();
            }
            tray.Visible = true;
            Hide();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!exiting && RunInTray)
            {
                e.Cancel = true;
                MinimizeToTray();
            }
            else if (!exiting && committing && !closeAfterApply)
            {
                // Let an in-flight manual change finish before shutting down.
                // A second close still works if a network share is unresponsive.
                closeAfterApply = true;
                e.Cancel = true;
            }
            base.OnClosing(e);
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (!exiting && RunInTray && WindowState == WindowState.Minimized)
                MinimizeToTray();
        }

        protected override void OnClosed(EventArgs e)
        {
            exiting = true;
            timer.Stop();
            if (working != null) working.Cancel();
            if (counting != null) counting.Cancel();
            if (hotkey != null) hotkey.Dispose();
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Icon.Dispose();
                tray.Dispose();
            }
            base.OnClosed(e);
        }
    }
}
