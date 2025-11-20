using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using Microsoft.Win32;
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

        public string DurationFormatted { get; set; } = string.Empty;

        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;
    }

    public class DailySummaryViewModel
    {
        public double TotalMinutes { get; set; }

        public string TotalFormatted { get; set; } = string.Empty;

        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;
    }

    public class RangeSummaryViewModel
    {
        public double TotalMinutes { get; set; }

        public string TotalFormatted { get; set; } = string.Empty;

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

    public class AppFilterViewModel : INotifyPropertyChanged
    {
        private bool _isVisible = true;

        public string AppId { get; set; } = string.Empty;

        public bool IsVisible
        {
            get => _isVisible;
            set
            {
                if (_isVisible == value)
                {
                    return;
                }

                _isVisible = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class ReportAppViewModel : INotifyPropertyChanged
    {
        private bool _isSelected = true;

        public string AppId { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class DailyReportRowViewModel
    {
        public DateTime Date { get; set; }

        public string AppId { get; set; } = string.Empty;

        public double TotalMinutes { get; set; }

        public string TotalFormatted { get; set; } = string.Empty;
    }


    public partial class MainWindow : Window, INotifyPropertyChanged
    {
        private ActivityMonitor? _monitor;
        private ActivityLogger? _logger;
        private ActivityStore? _store;
        private OverlayWindow? _overlay;
        private TrayIconManager? _tray;

        private bool _isShuttingDown;

        private PlotModel? _weeklyPlotModel;
        private PlotModel? _monthlyPlotModel;

        private bool _isAggregateGraphs;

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

        private readonly ObservableCollection<AppFilterViewModel> _appFilters =
            new ObservableCollection<AppFilterViewModel>();

        private readonly ObservableCollection<ReportAppViewModel> _reportApps =
            new ObservableCollection<ReportAppViewModel>();

        private readonly ObservableCollection<DailyReportRowViewModel> _reportRows =
            new ObservableCollection<DailyReportRowViewModel>();

        public ObservableCollection<ReportAppViewModel> ReportApps => _reportApps;

        public ObservableCollection<DailyReportRowViewModel> ReportRows => _reportRows;


        private bool IsTracking => _monitor != null;

        public event PropertyChangedEventHandler? PropertyChanged;

        public PlotModel? WeeklyPlotModel
        {
            get => _weeklyPlotModel;
            private set
            {
                _weeklyPlotModel = value;
                OnPropertyChanged(nameof(WeeklyPlotModel));
            }
        }

        public PlotModel? MonthlyPlotModel
        {
            get => _monthlyPlotModel;
            private set
            {
                _monthlyPlotModel = value;
                OnPropertyChanged(nameof(MonthlyPlotModel));
            }
        }

        public bool IsAggregateGraphs
        {
            get => _isAggregateGraphs;
            set
            {
                if (_isAggregateGraphs == value)
                {
                    return;
                }

                _isAggregateGraphs = value;
                OnPropertyChanged(nameof(IsAggregateGraphs));
                UpdatePlotModels();
            }
        }

        public ObservableCollection<AppFilterViewModel> AppFilters => _appFilters;

        public MainWindow()
        {
            InitializeComponent();

            DataContext = this;

            // Disable all mouse interaction with the charts to avoid drag/pan loops
            var controller = new PlotController();
            controller.UnbindAll();
            WeeklyPlotView.Controller = controller;
            MonthlyPlotView.Controller = controller;

            SegmentsGrid.ItemsSource = _segments;
            SummaryGrid.ItemsSource = _dailySummary;
            WeeklyGrid.ItemsSource = _weeklySummary;
            MonthlyGrid.ItemsSource = _monthlySummary;
            ProjectMappingsGrid.ItemsSource = _projectMappings;
            ReportGrid.ItemsSource = _reportRows;

            _store = new ActivityStore();

            LoadExistingSegments();
            LoadProjectMappings();
            InitializeReports();

            SummaryDatePicker.SelectedDate = DateTime.Today;
            RefreshDailySummary();
            RefreshRangeSummaries();

            // Tray icon
            _tray = new TrayIconManager(
                ShowFromTray,
                () => IsTracking,
                StartTracking,
                StopTracking,
                UnlockOverlayForMoving,
                LockOverlayPassthrough,
                ShowOverlayFromTray,
                HideOverlayFromTray);

            // Auto-start tracking and hide to tray
            Loaded += (_, _) =>
            {
                StartTracking();
                Hide();
            };
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // -------- INITIAL LOAD --------

        private void InitializeReports()
        {
            var today = DateTime.Today;
            ReportStartDatePicker.SelectedDate = today.AddDays(-6);
            ReportEndDatePicker.SelectedDate = today;
        }

        private void LoadExistingSegments()
        {
            if (_store == null)
            {
                return;
            }

            var existing = _store.LoadAll();

            foreach (var s in existing.OrderByDescending(s => s.Start).Take(200))
            {
                var minutes = s.Duration.TotalMinutes;
                _segments.Add(new SegmentViewModel
                {
                    Start = s.Start,
                    End = s.End,
                    DurationMinutes = minutes,
                    DurationFormatted = FormatDuration(s.Duration),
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

        // -------- TRACKING CONTROL --------

        private void StartTracking()
        {
            if (IsTracking)
            {
                return;
            }

            if (!double.TryParse(IdleMinutesTextBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture,
                    out var idleMinutes) ||
                idleMinutes <= 0)
            {
                idleMinutes = 5; // fallback
                IdleMinutesTextBox.Text = "5";
            }

            if (!double.TryParse(MinSegmentMinutesTextBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture,
                    out var minSegmentMinutes) ||
                minSegmentMinutes < 0)
            {
                minSegmentMinutes = 1; // fallback
                MinSegmentMinutesTextBox.Text = "1";
            }

            var idleThreshold = TimeSpan.FromMinutes(idleMinutes);
            var minSegmentDuration = TimeSpan.FromMinutes(minSegmentMinutes);

            _store ??= new ActivityStore();

            _monitor?.Dispose();
            _monitor = new ActivityMonitor(idleThreshold);
            _monitor.ActivityStateChanged += Monitor_ActivityStateChanged;

            _logger = new ActivityLogger(_store, minSegmentDuration);
            _logger.SegmentClosed += OnSegmentClosed;


            _overlay?.Close();
            _overlay = new OverlayWindow();
            _overlay.SetClickThrough(true); // start locked / passthrough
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

        // -------- TRAY / WINDOW / OVERLAY LOCK --------

        private void ShowFromTray()
        {
            Dispatcher.Invoke(() =>
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
            });
        }

        private void UnlockOverlayForMoving()
        {
            Dispatcher.Invoke(() =>
            {
                _overlay?.SetClickThrough(false);
            });
        }

        private void LockOverlayPassthrough()
        {
            Dispatcher.Invoke(() =>
            {
                _overlay?.SetClickThrough(true);
            });
        }

        private void ShowOverlayFromTray()
        {
            Dispatcher.Invoke(() =>
            {
                if (!IsTracking)
                {
                    // If not tracking, nothing to show; just ignore
                    return;
                }

                if (_overlay == null)
                {
                    _overlay = new OverlayWindow();
                    _overlay.SetClickThrough(true); // keep passthrough by default
                    _overlay.Show();
                }
                else
                {
                    _overlay.Show();
                    _overlay.Activate();
                }
            });
        }

        private void HideOverlayFromTray()
        {
            Dispatcher.Invoke(() =>
            {
                _overlay?.Hide();
            });
        }


        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_isShuttingDown)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            StopTracking();

            _tray?.Dispose();
            _tray = null;

            base.OnClosing(e);
        }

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
                var minutes = segment.Duration.TotalMinutes;

                _segments.Insert(0, new SegmentViewModel
                {
                    Start = segment.Start,
                    End = segment.End,
                    DurationMinutes = minutes,
                    DurationFormatted = FormatDuration(segment.Duration),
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
                var minutes = item.Duration.TotalMinutes;

                _dailySummary.Add(new DailySummaryViewModel
                {
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = minutes,
                    TotalFormatted = FormatDuration(item.Duration)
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

            // Week (Monday-based)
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
                var minutes = item.Duration.TotalMinutes;

                _weeklySummary.Add(new RangeSummaryViewModel
                {
                    ProjectName = item.ProjectName,
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = minutes,
                    TotalFormatted = FormatDuration(item.Duration)
                });
            }

            // Monthly
            _monthlySummary.Clear();
            var monthlyData = _store.GetRangeSummary(monthStart, monthEnd);

            foreach (var item in monthlyData)
            {
                var minutes = item.Duration.TotalMinutes;

                _monthlySummary.Add(new RangeSummaryViewModel
                {
                    ProjectName = item.ProjectName,
                    AppId = item.AppId,
                    WindowTitle = item.WindowTitle,
                    TotalMinutes = minutes,
                    TotalFormatted = FormatDuration(item.Duration)
                });
            }

            UpdateAppFilters();
            UpdateReportApps();
            UpdatePlotModels();
        }

        private void SummaryDatePicker_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
        {
            RefreshDailySummary();
            RefreshRangeSummaries();
        }

        // -------- APP FILTERS + PLOTS (HOURS, AGGREGATE, LABELS) --------

        private void UpdateAppFilters()
        {
            var appIds = _weeklySummary.Select(x => x.AppId)
                .Concat(_monthlySummary.Select(x => x.AppId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x)
                .ToList();

            var appIdSet = new HashSet<string>(appIds, StringComparer.OrdinalIgnoreCase);

            // Remove filters for apps no longer present
            for (int i = _appFilters.Count - 1; i >= 0; i--)
            {
                var appId = _appFilters[i].AppId;
                if (!appIdSet.Contains(appId))
                {
                    _appFilters[i].PropertyChanged -= OnAppFilterChanged;
                    _appFilters.RemoveAt(i);
                }
            }

            // Add filters for new apps
            var existingDict = _appFilters.ToDictionary(f => f.AppId, StringComparer.OrdinalIgnoreCase);

            foreach (var appId in appIds)
            {
                if (!existingDict.TryGetValue(appId, out var existing))
                {
                    var filter = new AppFilterViewModel
                    {
                        AppId = appId,
                        IsVisible = true
                    };
                    filter.PropertyChanged += OnAppFilterChanged;
                    _appFilters.Add(filter);
                }
            }
        }

        private void OnAppFilterChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AppFilterViewModel.IsVisible))
            {
                UpdatePlotModels();
            }
        }

        private void SummarySelectAllApps_Click(object sender, RoutedEventArgs e)
        {
            foreach (var filter in _appFilters)
            {
                filter.IsVisible = true;
            }
        }

        private void SummaryDeselectAllApps_Click(object sender, RoutedEventArgs e)
        {
            foreach (var filter in _appFilters)
            {
                filter.IsVisible = false;
            }
        }

        private void ReportSelectAllApps_Click(object sender, RoutedEventArgs e)
        {
            foreach (var app in _reportApps)
            {
                app.IsSelected = true;
            }
        }

        private void ReportDeselectAllApps_Click(object sender, RoutedEventArgs e)
        {
            foreach (var app in _reportApps)
            {
                app.IsSelected = false;
            }
        }


        private bool IsAppVisible(string appId)
        {
            var filter = _appFilters.FirstOrDefault(f =>
                string.Equals(f.AppId, appId, StringComparison.OrdinalIgnoreCase));

            return filter?.IsVisible ?? true;
        }

        private void UpdatePlotModels()
        {
            WeeklyPlotModel = BuildBarChartModel("Weekly usage (minutes)", _weeklySummary);
            MonthlyPlotModel = BuildBarChartModel("Monthly usage (minutes)", _monthlySummary);
        }

        private PlotModel BuildBarChartModel(string title, ObservableCollection<RangeSummaryViewModel> data)
        {
            var model = new PlotModel { Title = title };

            var catAxis = new CategoryAxis
            {
                Position = AxisPosition.Left,
                IsPanEnabled = false,
                IsZoomEnabled = false
            };

            var valueAxis = new LinearAxis
            {
                Position = AxisPosition.Bottom,
                Title = "Minutes",
                Minimum = 0,
                IsPanEnabled = false,
                IsZoomEnabled = false
            };

            var series = new BarSeries
            {
                IsStacked = false,
                StrokeThickness = 0.5,
                LabelFormatString = "{0:0}",        // Show the minutes on each bar
                LabelPlacement = LabelPlacement.Outside
            };

            // Filter by visible apps
            var filtered = data.Where(d => IsAppVisible(d.AppId)).ToList();

            var entries = new List<(string Label, double Minutes, string AppId, string WindowTitle)>();

            if (IsAggregateGraphs)
            {
                // Aggregate by app: one bar per AppId (all windows summed)
                var grouped = filtered
                    .GroupBy(x => x.AppId, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new
                    {
                        AppId = g.Key,
                        Minutes = g.Sum(x => x.TotalMinutes)
                    })
                    .OrderByDescending(x => x.Minutes)
                    .Take(10)
                    .ToList();

                foreach (var g in grouped)
                {
                    entries.Add((g.AppId, g.Minutes, g.AppId, string.Empty));
                }
            }
            else
            {
                // Per window: App + WindowTitle as label, sorted by minutes
                var topItems = filtered
                    .OrderByDescending(x => x.TotalMinutes)
                    .Take(10)
                    .ToList();

                foreach (var item in topItems)
                {
                    var minutes = item.TotalMinutes;
                    var label = BuildLabel(item);
                    entries.Add((label, minutes, item.AppId, item.WindowTitle));
                }
            }

            foreach (var entry in entries)
            {
                catAxis.Labels.Add(entry.Label);
                var bar = new BarItem(entry.Minutes)
                {
                    CategoryIndex = catAxis.Labels.Count - 1
                };
                series.Items.Add(bar);
            }

            model.Axes.Add(catAxis);
            model.Axes.Add(valueAxis);
            model.Series.Add(series);

            // Small trick for tooltips: used with TrackerFormatString
            // We pass app/window via "Text" and "Tag" is already taken, so we'll rely on labels + external context.
            // For simplicity, tracker shows label and value; App/window already in the label for per-window mode,
            // and in aggregate mode it's just app-level.

            return model;
        }

        private static string BuildLabel(RangeSummaryViewModel item)
        {
            var window = Truncate(item.WindowTitle, 30);

            if (!string.IsNullOrWhiteSpace(item.ProjectName) && item.ProjectName != "Unassigned")
            {
                // Example: "TTB - brave (YouTube - ...)"
                return $"{item.ProjectName} - {item.AppId} ({window})";
            }

            // Example: "brave (YouTube - ...)"
            return $"{item.AppId} ({window})";
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }

            return value[..maxLength] + "…";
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

        // -------- REPORT GENERATION --------

        private void UpdateReportApps()
        {
            if (_store == null)
            {
                return;
            }

            var appIds = _store.GetAllAppIds();

            var set = new HashSet<string>(appIds, StringComparer.OrdinalIgnoreCase);

            // Remove old
            for (int i = _reportApps.Count - 1; i >= 0; i--)
            {
                if (!set.Contains(_reportApps[i].AppId))
                {
                    _reportApps.RemoveAt(i);
                }
            }

            // Add new
            var existing = _reportApps.ToDictionary(a => a.AppId, StringComparer.OrdinalIgnoreCase);

            foreach (var id in appIds)
            {
                if (!existing.ContainsKey(id))
                {
                    _reportApps.Add(new ReportAppViewModel
                    {
                        AppId = id,
                        IsSelected = true
                    });
                }
            }
        }

        private void GenerateReportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_store == null)
            {
                return;
            }

            var fromDate = ReportStartDatePicker.SelectedDate ?? DateTime.Today;
            var toDate = ReportEndDatePicker.SelectedDate ?? DateTime.Today;

            if (toDate < fromDate)
            {
                System.Windows.MessageBox.Show("End date must be on or after start date.", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var selectedApps = _reportApps
                .Where(a => a.IsSelected)
                .Select(a => a.AppId)
                .ToList();

            // If nothing selected, treat as "all"
            IEnumerable<string>? appFilter = selectedApps.Count > 0 ? selectedApps : null;

            var rows = _store.GetPerDayAppSummary(fromDate, toDate, appFilter);

            _reportRows.Clear();

            foreach (var row in rows)
            {
                var minutes = row.Duration.TotalMinutes;

                _reportRows.Add(new DailyReportRowViewModel
                {
                    Date = row.Date,
                    AppId = row.AppId,
                    TotalMinutes = minutes,
                    TotalFormatted = FormatDuration(row.Duration)
                });
            }

            if (_reportRows.Count == 0)
            {
                System.Windows.MessageBox.Show("No data found for the selected range/apps.", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void ExportReportCsvButton_Click(object sender, RoutedEventArgs e)
        {
            if (_reportRows.Count == 0)
            {
                System.Windows.MessageBox.Show("No data to export. Generate a report first.", "Info",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "usage-report.csv"
            };

            if (dlg.ShowDialog() != true)
            {
                return;
            }

            try
            {
                var lines = new List<string>
                {
                    "Date,App,TotalMinutes,TotalFormatted"
                };

                foreach (var row in _reportRows)
                {
                    var dateStr = row.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var minutesStr = row.TotalMinutes.ToString("0.##", CultureInfo.InvariantCulture);
                    var formatted = row.TotalFormatted.Replace(",", " "); // avoid CSV delimiter clash

                    lines.Add($"{dateStr},{row.AppId},{minutesStr},{formatted}");
                }

                File.WriteAllLines(dlg.FileName, lines);
                System.Windows.MessageBox.Show("CSV exported successfully.", "Success",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Failed to export CSV:\n{ex.Message}", "Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }


        // -------- DURATION FORMAT HELPER --------

        private static string FormatDuration(TimeSpan duration)
        {
            // Round to nearest second to avoid 1.999 -> 2.00 noise
            var totalSeconds = (long)Math.Round(duration.TotalSeconds);

            var hours = totalSeconds / 3600;
            var minutes = (totalSeconds % 3600) / 60;
            var seconds = totalSeconds % 60;

            return $"{hours:D2}:{minutes:D2}:{seconds:D2}";
        }
    }
}