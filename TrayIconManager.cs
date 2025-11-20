using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Application = System.Windows.Application;

namespace WorkTimeTracker
{
    public class TrayIconManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;

        private readonly Action _showWindowAction;
        private readonly Func<bool> _isTrackingFunc;
        private readonly Action _startTrackingAction;
        private readonly Action _stopTrackingAction;
        private readonly Action _unlockOverlayAction;
        private readonly Action _lockOverlayAction;

        public TrayIconManager(
            Action showWindowAction,
            Func<bool> isTrackingFunc,
            Action startTrackingAction,
            Action stopTrackingAction,
            Action unlockOverlayAction,
            Action lockOverlayAction)
        {
            _showWindowAction = showWindowAction;
            _isTrackingFunc = isTrackingFunc;
            _startTrackingAction = startTrackingAction;
            _stopTrackingAction = stopTrackingAction;
            _unlockOverlayAction = unlockOverlayAction;
            _lockOverlayAction = lockOverlayAction;

            _notifyIcon = new NotifyIcon
            {
                Icon = LoadAppIcon(),
                Visible = true,
                Text = "Work Time Tracker"
            };

            _notifyIcon.DoubleClick += (_, _) => _showWindowAction();

            BuildContextMenu();
        }

        private Icon LoadAppIcon()
        {
            try
            {
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                var iconPath = Path.Combine(baseDir, "Assets", "time-tracker.ico");

                if (File.Exists(iconPath))
                {
                    return new Icon(iconPath);
                }
            }
            catch
            {
                // ignore
            }

            return System.Drawing.SystemIcons.Application;
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenuStrip();

            var openItem = new ToolStripMenuItem("Open");
            openItem.Click += (_, _) => _showWindowAction();
            menu.Items.Add(openItem);

            var startItem = new ToolStripMenuItem("Start tracking");
            startItem.Click += (_, _) => _startTrackingAction();
            menu.Items.Add(startItem);

            var stopItem = new ToolStripMenuItem("Stop tracking");
            stopItem.Click += (_, _) => _stopTrackingAction();
            menu.Items.Add(stopItem);

            menu.Items.Add(new ToolStripSeparator());

            var unlockOverlayItem = new ToolStripMenuItem("Unlock overlay (draggable)");
            unlockOverlayItem.Click += (_, _) => _unlockOverlayAction();
            menu.Items.Add(unlockOverlayItem);

            var lockOverlayItem = new ToolStripMenuItem("Lock overlay (passthrough)");
            lockOverlayItem.Click += (_, _) => _lockOverlayAction();
            menu.Items.Add(lockOverlayItem);

            menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) =>
            {
                Application.Current.Shutdown();
            };
            menu.Items.Add(exitItem);

            _notifyIcon.ContextMenuStrip = menu;
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }
    }
}