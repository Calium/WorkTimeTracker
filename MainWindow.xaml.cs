using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using WorkTimeTracker.Models;
using WorkTimeTracker.Services;

namespace WorkTimeTracker
{
    public class SegmentViewModel
    {
        public DateTime Start { get; set; }

        public DateTime End { get; set; }

        public double DurationMinutes { get; set; }

        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;
    }

    public class DailySummaryViewModel
    {
        public double TotalMinutes { get; set; }

        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;
    }

    public class RangeSummaryViewModel
    {
        public double TotalMinutes { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;
    }

    public class ProjectMappingViewModel
    {
        public long Id { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string AppPattern { get; set; } = string.Empty;

        public string WindowPattern { get; set; } = string.Empty;
    }

    public partial class MainWindow : Window
    {
        private ActivityMonitor? _monitor;
        private ActivityLogger? _logger;
        private ActivityStore? _store;
        private OverlayWindow? _overlay;
        private TrayIconManager? _tray;

        private bool _isShuttingDown;

        private readonly ObservableCollection<SegmentViewModel> _segments =
            new ObservableCollection<SegmentViewModel>();

        private readonly ObservableCollection<DailySummaryViewModel> _dailySummary =
            new ObservableCollection<DailySummaryViewModel>();

        private readonly ObservableCollection<RangeSummaryViewModel> _weeklySummary =
            new ObservableCollection<RangeSummaryViewModel>();

        private readonly ObservableCollection<RangeSummaryViewModel> _monthlySummary =
            new ObservableCollection<RangeSummaryViewModel>();

        private readonly ObservableCollection<ProjectMappingViewModel> _projectMappings =
            new ObservableCollection<ProjectMappingViewModel>();

        private bool IsTracking => _monitor != null;

        public MainWindow()
        {
            InitializeComponent();

            SegmentsGrid.ItemsSource = _segments;
            SummaryGrid.ItemsSource = _dailySummary;
            WeeklyGrid.ItemsSource = _weeklySummary;
            MonthlyGrid.ItemsSource = _monthlySummary;
            ProjectMappingsGrid.ItemsSource = _projectMappings;

            _store = new ActivityStore();

            LoadExistingSegments();
            LoadProjectMappings();

            SummaryDatePicker.SelectedDate = DateTime.Today;
            RefreshDailySummary();
            RefreshRangeSummaries();

            // Tray icon
            _tray = new TrayIconManager(
                ShowFromTray,
                () => IsTracking,
                StartTracking,
                StopTracking);

            // Auto-start tracking and hide to tray
            Loaded += (_, _) =>
            {
                StartTracking();
                Hide();
            };
        }

        // -------- INITIAL LOAD --------

        private void LoadExistingSegments()
        {
            if (_store == null)
            {
                return;
            }

            var existing = _store.LoadAll();

            foreach (var s in existing.OrderByDescending(s => s.Start).Take(200))
            {
                _segments.Add(new SegmentViewModel
                {
                    Start = s.Start,
                    End = s.End,
                    DurationMinutes = Math.Round(s.Duration.TotalMinutes, 2),
                    AppId = s.AppId,
                    WindowTitle = s.WindowTitle
                });
            }
        }

        private void LoadProjectMappings()
        {
            if (_store == null)
            {
                return;
            }

            _projectMappings.Clear();

            foreach (var m in _store.GetProjectMappings())
            {
                _projectMappings.Add(new ProjectMappingViewModel
                {
                    Id = m.Id,
                    ProjectName = m.ProjectName,
                    AppPattern = m.AppPattern,
                    WindowPattern = m.WindowPattern
                });
            }
        }

        // -------- TRACKING CONTROL (used by button + tray + auto) --------

        private void StartTracking()
        {
            if (IsTracking)
            {
                return;
            }

            if (!double.TryParse(IdleMinutesTextBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture,
                    out var minutes) ||
                minutes <= 0)
            {
                minutes = 5; // fallback
                IdleMinutesTextBox.Text = "5";
            }

            var idleThreshold = TimeSpan.FromMinutes(minutes);

            _store ??= new ActivityStore();

            _monitor?.Dispose();
            _monitor = new ActivityMonitor(idleThreshold);
            _monitor.ActivityStateChanged += Monitor_ActivityStateChanged;

            _logger = new ActivityLogger(_store);
            _logger.SegmentClosed += OnSegmentClosed;

            _overlay?.Close();
            _overlay = new OverlayWindow();
            _overlay.Show();

            _monitor.Start();

            Dispatcher.Invoke(() =>
            {
                StartButton.IsEnabled = false;
                StopButton.IsEnabled = true;
                CurrentStatusText.Text = "Status: Running";
            });
        }

        private void StopTracking()
        {
            if (_monitor != null)
            {
                _monitor.ActivityStateChanged -= Monitor_ActivityStateChanged;
                _monitor.Stop();
                _monitor.Dispose();
                _monitor = null;
            }

            if (_logger != null)
            {
                _logger.SegmentClosed -= OnSegmentClosed;
                _logger.Shutdown();
                _logger = null;
            }

            if (_overlay != null)
            {
                _overlay.Close();
                _overlay = null;
            }

            Dispatcher.Invoke(() =>
            {
                StartButton.IsEnabled = true;
                StopButton.IsEnabled = false;
                CurrentStatusText.Text = "Status: Stopped";
            });

            RefreshDailySummary();
            RefreshRangeSummaries();
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            StartTracking();
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            StopTracking();
        }

        // -------- TRAY / WINDOW BEHAVIOR --------

        private void ShowFromTray()
        {
            Dispatcher.Invoke(() =>
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
            });
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_isShuttingDown)
            {
                // Hide instead of closing – keep tray app running
                e.Cancel = true;
                Hide();
                return;
            }

            // Actual shutdown path
            StopTracking();

            _tray?.Dispose();
            _tray = null;

            base.OnClosing(e);
        }

        // Called by tray "Exit" menu via Application.Shutdown()
        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);

            System.Windows.Application.Current.Exit += (_, _) =>
            {
                _isShuttingDown = true;
            };
        }

        // -------- MONITOR / LOGGER EVENTS --------

        private void Monitor_ActivityStateChanged(object? sender, ActivityStateChangedEventArgs e)
        {
            _logger?.HandleStateChanged(e.IsIdle, e.AppId, e.WindowTitle);

            Dispatcher.Invoke(() =>
            {
                var status = e.IsIdle ? "Idle" : "Active";
                CurrentStatusText.Text = $"Status: {status}";

                _overlay?.UpdateStatus(e.IsIdle, e.AppId, e.WindowTitle);
            });
        }

        private void OnSegmentClosed(ActivitySegment segment)
        {
            Dispatcher.Invoke(() =>
            {
                _segments.Insert(0, new SegmentViewModel
                {
                    Start = segment.Start,
                    End = segment.End,
                    DurationMinutes = Math.Round(segment.Duration.TotalMinutes, 2),
                    AppId = segment.AppId,
                    WindowTitle = segment.WindowTitle
                });

                while (_segments.Count > 500)
                {
                    _segments.RemoveAt(_segments.Count - 1);
                }

                RefreshDailySummary();
                RefreshRangeSummaries();
            });
        }

        // -------- DAILY / WEEKLY / MONTHLY SUMMARIES --------

        private void RefreshDailySummary()
        {
            if (_store == null)
            {
                return;
            }

            if (SummaryDatePicker.SelectedDate == null)
            {
                return;
            }

            var day = SummaryDatePicker.SelectedDate.Value.Date;

            _dailySummary.Clear();

            var summary = _store.GetDailySummary(day);

            foreach (var item in summary)
            {
                _dailySummary.Add(new DailySummaryViewModel
                {
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = Math.Round(item.Duration.TotalMinutes, 2)
                });
            }
        }

        private void RefreshRangeSummaries()
        {
            if (_store == null)
            {
                return;
            }

            if (SummaryDatePicker.SelectedDate == null)
            {
                return;
            }

            var day = SummaryDatePicker.SelectedDate.Value.Date;

            // Week (using Monday as start)
            int diff = (7 + (int)day.DayOfWeek - (int)DayOfWeek.Monday) % 7;
            var weekStart = day.AddDays(-diff);
            var weekEnd = weekStart.AddDays(7);

            // Month
            var monthStart = new DateTime(day.Year, day.Month, 1);
            var monthEnd = monthStart.AddMonths(1);

            // Weekly
            _weeklySummary.Clear();
            var weeklyData = _store.GetRangeSummary(weekStart, weekEnd);

            foreach (var item in weeklyData)
            {
                _weeklySummary.Add(new RangeSummaryViewModel
                {
                    ProjectName = item.ProjectName,
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = Math.Round(item.Duration.TotalMinutes, 2)
                });
            }

            WeeklyPlot.Model = BuildBarChartModel("Weekly usage (minutes)", _weeklySummary);

            // Monthly
            _monthlySummary.Clear();
            var monthlyData = _store.GetRangeSummary(monthStart, monthEnd);

            foreach (var item in monthlyData)
            {
                _monthlySummary.Add(new RangeSummaryViewModel
                {
                    ProjectName = item.ProjectName,
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = Math.Round(item.Duration.TotalMinutes, 2)
                });
            }

            MonthlyPlot.Model = BuildBarChartModel("Monthly usage (minutes)", _monthlySummary);
        }

        private PlotModel BuildBarChartModel(string title, ObservableCollection<RangeSummaryViewModel> data)
        {
            var model = new PlotModel { Title = title };

            var catAxis = new CategoryAxis { Position = AxisPosition.Left };
            var valueAxis = new LinearAxis
            {
                Position = AxisPosition.Bottom,
                Title = "Minutes",
                Minimum = 0
            };

            var series = new BarSeries { IsStacked = false };

            var topItems = data.Take(10).ToList();

            foreach (var item in topItems)
            {
                var label = string.IsNullOrWhiteSpace(item.ProjectName) || item.ProjectName == "Unassigned"
                    ? item.AppId
                    : item.ProjectName;

                catAxis.Labels.Add(label);
                series.Items.Add(new BarItem(item.TotalMinutes));
            }

            model.Axes.Add(catAxis);
            model.Axes.Add(valueAxis);
            model.Series.Add(series);

            return model;
        }

        private void SummaryDatePicker_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
        {
            RefreshDailySummary();
            RefreshRangeSummaries();
        }

        // -------- PROJECT MAPPING UI --------

        private void AddMappingButton_Click(object sender, RoutedEventArgs e)
        {
            if (_store == null)
            {
                return;
            }

            var name = ProjectNameTextBox.Text.Trim();
            var appPattern = ProjectAppPatternTextBox.Text.Trim();
            var windowPattern = ProjectWindowPatternTextBox.Text.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                System.Windows.MessageBox.Show("Project name is required.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var mapping = new ProjectMapping
            {
                ProjectName = name,
                AppPattern = appPattern,
                WindowPattern = windowPattern
            };

            mapping = _store.AddProjectMapping(mapping);

            _projectMappings.Add(new ProjectMappingViewModel
            {
                Id = mapping.Id,
                ProjectName = mapping.ProjectName,
                AppPattern = mapping.AppPattern,
                WindowPattern = mapping.WindowPattern
            });

            ProjectNameTextBox.Text = string.Empty;
            ProjectAppPatternTextBox.Text = string.Empty;
            ProjectWindowPatternTextBox.Text = string.Empty;

            RefreshRangeSummaries();
        }

        private void DeleteMappingButton_Click(object sender, RoutedEventArgs e)
        {
            if (_store == null)
            {
                return;
            }

            if (ProjectMappingsGrid.SelectedItem is not ProjectMappingViewModel vm)
            {
                System.Windows.MessageBox.Show("Select a mapping to delete.", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            _store.DeleteProjectMapping(vm.Id);
            _projectMappings.Remove(vm);

            RefreshRangeSummaries();
        }
    }
}
