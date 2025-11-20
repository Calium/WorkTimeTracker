using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using WorkTimeTracker.Models;

namespace WorkTimeTracker.Services
{
    public class ActivityStore
    {
        private readonly string _connectionString;

        public ActivityStore()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dir = Path.Combine(appData, "WorkTimeTracker");

            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var dbPath = Path.Combine(dir, "activity.db");
            _connectionString = $"Data Source={dbPath};Cache=Shared";

            InitializeDatabase();
        }

        private void InitializeDatabase()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            // Segments table
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText =
                    """
                    CREATE TABLE IF NOT EXISTS ActivitySegments
                    (
                        Id          INTEGER PRIMARY KEY AUTOINCREMENT,
                        AppId       TEXT    NOT NULL,
                        WindowTitle TEXT    NOT NULL,
                        StartTicks  INTEGER NOT NULL,
                        EndTicks    INTEGER NOT NULL
                    );
                    """;
                cmd.ExecuteNonQuery();
            }

            // Project mappings
            using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText =
                    """
                    CREATE TABLE IF NOT EXISTS ProjectMappings
                    (
                        Id            INTEGER PRIMARY KEY AUTOINCREMENT,
                        ProjectName   TEXT NOT NULL,
                        AppPattern    TEXT NOT NULL,
                        WindowPattern TEXT NOT NULL
                    );
                    """;
                cmd.ExecuteNonQuery();
            }
        }

        public void AppendSegment(ActivitySegment segment)
        {
            if (segment.End <= segment.Start)
            {
                return;
            }

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                INSERT INTO ActivitySegments (AppId, WindowTitle, StartTicks, EndTicks)
                VALUES ($appId, $windowTitle, $startTicks, $endTicks);
                """;

            cmd.Parameters.AddWithValue("$appId", segment.AppId);
            cmd.Parameters.AddWithValue("$windowTitle", segment.WindowTitle);
            cmd.Parameters.AddWithValue("$startTicks", segment.Start.Ticks);
            cmd.Parameters.AddWithValue("$endTicks", segment.End.Ticks);

            cmd.ExecuteNonQuery();
        }

        public List<ActivitySegment> LoadAll()
        {
            var result = new List<ActivitySegment>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                SELECT AppId, WindowTitle, StartTicks, EndTicks
                FROM ActivitySegments
                ORDER BY StartTicks DESC;
                """;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var appId = reader.GetString(0);
                var windowTitle = reader.GetString(1);
                var startTicks = reader.GetInt64(2);
                var endTicks = reader.GetInt64(3);

                result.Add(new ActivitySegment
                {
                    AppId = appId,
                    WindowTitle = windowTitle,
                    Start = new DateTime(startTicks),
                    End = new DateTime(endTicks)
                });
            }

            return result;
        }

        // ---------- DAILY SUMMARY (per app + window) ----------

        public List<(string AppId, string WindowTitle, TimeSpan Duration)> GetDailySummary(DateTime dayLocal)
        {
            var dayStart = dayLocal.Date;
            var dayEnd = dayStart.AddDays(1);

            var segments = GetSegmentsOverlappingRange(dayStart, dayEnd);

            var acc = new Dictionary<(string AppId, string WindowTitle), long>();

            foreach (var seg in segments)
            {
                var clampedStart = seg.Start < dayStart ? dayStart : seg.Start;
                var clampedEnd = seg.End > dayEnd ? dayEnd : seg.End;

                if (clampedEnd <= clampedStart)
                {
                    continue;
                }

                var key = (seg.AppId, seg.WindowTitle);
                var durationTicks = clampedEnd.Ticks - clampedStart.Ticks;

                if (!acc.ContainsKey(key))
                {
                    acc[key] = 0;
                }

                acc[key] += durationTicks;
            }

            var result = new List<(string AppId, string WindowTitle, TimeSpan Duration)>();

            foreach (var kvp in acc)
            {
                result.Add((kvp.Key.AppId, kvp.Key.WindowTitle, TimeSpan.FromTicks(kvp.Value)));
            }

            result.Sort((a, b) => b.Duration.CompareTo(a.Duration));

            return result;
        }

        // ---------- RANGE SUMMARY (for weekly / monthly, with PROJECTS) ----------

        public List<(string ProjectName, string AppId, string WindowTitle, TimeSpan Duration)>
            GetRangeSummary(DateTime rangeStartLocal, DateTime rangeEndLocal)
        {
            if (rangeEndLocal <= rangeStartLocal)
            {
                return new List<(string, string, string, TimeSpan)>();
            }

            var segments = GetSegmentsOverlappingRange(rangeStartLocal, rangeEndLocal);
            var mappings = GetProjectMappingsInternal();

            var acc = new Dictionary<(string Project, string App, string Window), long>();

            foreach (var seg in segments)
            {
                var clampedStart = seg.Start < rangeStartLocal ? rangeStartLocal : seg.Start;
                var clampedEnd = seg.End > rangeEndLocal ? rangeEndLocal : seg.End;

                if (clampedEnd <= clampedStart)
                {
                    continue;
                }

                var project = ResolveProjectName(seg.AppId, seg.WindowTitle, mappings);
                var key = (project, seg.AppId, seg.WindowTitle);
                var ticks = clampedEnd.Ticks - clampedStart.Ticks;

                if (!acc.ContainsKey(key))
                {
                    acc[key] = 0;
                }

                acc[key] += ticks;
            }

            var result = new List<(string ProjectName, string AppId, string WindowTitle, TimeSpan Duration)>();

            foreach (var kvp in acc)
            {
                result.Add((kvp.Key.Project, kvp.Key.App, kvp.Key.Window, TimeSpan.FromTicks(kvp.Value)));
            }

            result.Sort((a, b) => b.Duration.CompareTo(a.Duration));

            return result;
        }

        private string ResolveProjectName(string appId, string windowTitle, List<ProjectMapping> mappings)
        {
            foreach (var m in mappings)
            {
                var appOk = string.IsNullOrWhiteSpace(m.AppPattern) ||
                            appId.Contains(m.AppPattern, StringComparison.OrdinalIgnoreCase);

                var winOk = string.IsNullOrWhiteSpace(m.WindowPattern) ||
                            windowTitle.Contains(m.WindowPattern, StringComparison.OrdinalIgnoreCase);

                if (appOk && winOk)
                {
                    return m.ProjectName;
                }
            }

            return "Unassigned";
        }

        private List<ActivitySegment> GetSegmentsOverlappingRange(DateTime rangeStart, DateTime rangeEnd)
        {
            var result = new List<ActivitySegment>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                SELECT AppId, WindowTitle, StartTicks, EndTicks
                FROM ActivitySegments
                WHERE EndTicks > $fromTicks AND StartTicks < $toTicks;
                """;

            cmd.Parameters.AddWithValue("$fromTicks", rangeStart.Ticks);
            cmd.Parameters.AddWithValue("$toTicks", rangeEnd.Ticks);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var appId = reader.GetString(0);
                var windowTitle = reader.GetString(1);
                var startTicks = reader.GetInt64(2);
                var endTicks = reader.GetInt64(3);

                result.Add(new ActivitySegment
                {
                    AppId = appId,
                    WindowTitle = windowTitle,
                    Start = new DateTime(startTicks),
                    End = new DateTime(endTicks)
                });
            }

            return result;
        }

        // ---------- PROJECT MAPPINGS ----------

        public List<ProjectMapping> GetProjectMappings()
        {
            return GetProjectMappingsInternal();
        }

        private List<ProjectMapping> GetProjectMappingsInternal()
        {
            var list = new List<ProjectMapping>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                SELECT Id, ProjectName, AppPattern, WindowPattern
                FROM ProjectMappings
                ORDER BY Id ASC;
                """;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new ProjectMapping
                {
                    Id = reader.GetInt64(0),
                    ProjectName = reader.GetString(1),
                    AppPattern = reader.GetString(2),
                    WindowPattern = reader.GetString(3)
                });
            }

            return list;
        }

        public ProjectMapping AddProjectMapping(ProjectMapping mapping)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                INSERT INTO ProjectMappings (ProjectName, AppPattern, WindowPattern)
                VALUES ($projectName, $appPattern, $windowPattern);
                SELECT last_insert_rowid();
                """;

            cmd.Parameters.AddWithValue("$projectName", mapping.ProjectName);
            cmd.Parameters.AddWithValue("$appPattern", mapping.AppPattern);
            cmd.Parameters.AddWithValue("$windowPattern", mapping.WindowPattern);

            var id = (long)(cmd.ExecuteScalar() ?? 0);
            mapping.Id = id;

            return mapping;
        }

        public void DeleteProjectMapping(long id)
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                DELETE FROM ProjectMappings
                WHERE Id = $id;
                """;

            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        public List<string> GetAllAppIds()
        {
            var result = new List<string>();

            using var connection = new SqliteConnection(_connectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText =
                """
                SELECT DISTINCT AppId
                FROM ActivitySegments
                ORDER BY AppId ASC;
                """;

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(reader.GetString(0));
            }

            return result;
        }

        /// <summary>
        /// Per-day aggregated usage per app, for the given date range (inclusive).
        /// Durations are aggregated across all windows / titles.
        /// </summary>
        public List<(DateTime Date, string AppId, TimeSpan Duration)> GetPerDayAppSummary(
            DateTime fromLocal,
            DateTime toLocal,
            IEnumerable<string>? appFilter)
        {
            if (toLocal < fromLocal)
            {
                return new List<(DateTime, string, TimeSpan)>();
            }

            var from = fromLocal.Date;
            var toExclusive = toLocal.Date.AddDays(1);

            HashSet<string>? appSet = null;
            if (appFilter != null)
            {
                appSet = new HashSet<string>(appFilter, StringComparer.OrdinalIgnoreCase);
            }

            var segments = new List<ActivitySegment>();

            using (var connection = new SqliteConnection(_connectionString))
            {
                connection.Open();

                using var cmd = connection.CreateCommand();
                cmd.CommandText =
                    """
                    SELECT AppId, WindowTitle, StartTicks, EndTicks
                    FROM ActivitySegments
                    WHERE EndTicks > $fromTicks AND StartTicks < $toTicks;
                    """;

                cmd.Parameters.AddWithValue("$fromTicks", from.Ticks);
                cmd.Parameters.AddWithValue("$toTicks", toExclusive.Ticks);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    var appId = reader.GetString(0);
                    var windowTitle = reader.GetString(1);
                    var startTicks = reader.GetInt64(2);
                    var endTicks = reader.GetInt64(3);

                    segments.Add(new ActivitySegment
                    {
                        AppId = appId,
                        WindowTitle = windowTitle,
                        Start = new DateTime(startTicks),
                        End = new DateTime(endTicks)
                    });
                }
            }

            var acc = new Dictionary<(DateTime Date, string AppId), long>();

            foreach (var seg in segments)
            {
                if (appSet != null && !appSet.Contains(seg.AppId))
                {
                    continue;
                }

                var segStart = seg.Start < from ? from : seg.Start;
                var segEnd = seg.End > toExclusive ? toExclusive : seg.End;

                if (segEnd <= segStart)
                {
                    continue;
                }

                // Split segment by days
                var current = segStart;
                while (current < segEnd)
                {
                    var dayStart = current.Date;
                    var dayEnd = dayStart.AddDays(1);

                    var chunkEnd = segEnd < dayEnd ? segEnd : dayEnd;
                    var ticks = chunkEnd.Ticks - current.Ticks;

                    if (ticks > 0)
                    {
                        var key = (dayStart, seg.AppId);
                        if (!acc.ContainsKey(key))
                        {
                            acc[key] = 0;
                        }

                        acc[key] += ticks;
                    }

                    current = chunkEnd;
                }
            }

            var result = new List<(DateTime Date, string AppId, TimeSpan Duration)>();

            foreach (var kvp in acc)
            {
                result.Add((kvp.Key.Date, kvp.Key.AppId, TimeSpan.FromTicks(kvp.Value)));
            }

            result.Sort((a, b) =>
            {
                var cmp = a.Date.CompareTo(b.Date);
                if (cmp != 0)
                {
                    return cmp;
                }

                return string.Compare(a.AppId, b.AppId, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

    }
}