using System;
using System.Windows;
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

        public TrayIconManager(
            Action showWindowAction,
            Func<bool> isTrackingFunc,
            Action startTrackingAction,
            Action stopTrackingAction)
        {
            _showWindowAction = showWindowAction;
            _isTrackingFunc = isTrackingFunc;
            _startTrackingAction = startTrackingAction;
            _stopTrackingAction = stopTrackingAction;

            _notifyIcon = new NotifyIcon
            {
                Icon = System.Drawing.SystemIcons.Application,
                Visible = true,
                Text = "Work Time Tracker"
            };

            _notifyIcon.DoubleClick += (_, _) => _showWindowAction();

            BuildContextMenu();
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