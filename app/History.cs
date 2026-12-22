using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DesktopTimeTracker
{
    internal sealed class AppIdentity
    {
        public readonly string Key;
        public readonly string Name;

        public AppIdentity(string key, string name)
        {
            Key = key;
            Name = name;
        }
    }

    internal sealed class Visit
    {
        public readonly AppIdentity App;
        public readonly DateTime Start;
        public readonly DateTime End;

        public Visit(AppIdentity app, DateTime start, DateTime end)
        {
            App = app;
            Start = start;
            End = end;
        }
    }

    internal sealed class ActivityClock
    {
        private AppIdentity current;
        private DateTime start;
        public AppIdentity Current { get { return current; } }

        public Visit Observe(AppIdentity app, DateTime now)
        {
            if (current != null && app != null && current.Key == app.Key)
                return null;

            var visit = Snapshot(now);
            current = app;
            start = now;
            return visit;
        }

        public Visit Checkpoint(DateTime now)
        {
            var visit = Snapshot(now);
            start = now;
            return visit;
        }

        public Visit Snapshot(DateTime now)
        {
            return current != null && now > start ? new Visit(current, start, now) : null;
        }
    }

    internal sealed class History
    {
        private readonly string folder;
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public History(string folder)
        {
            Directory.CreateDirectory(folder);
            this.folder = folder;
        }

        public void Append(Visit visit)
        {
            // A leading newline keeps the next record readable after an interrupted write.
            string row = string.Format(Invariant, "\n{0}\t{1}\t{2}\t{3}\n",
                visit.Start.Ticks, visit.End.Ticks, visit.App.Key, visit.App.Name);
            File.AppendAllText(FileFor(visit.Start), row);
        }

        public List<Visit> Read(DateTime from, DateTime to, Visit current)
        {
            var visits = new List<Visit>();
            for (DateTime day = from.Date.AddDays(-1); day < to; day = day.AddDays(1))
            {
                string path = FileFor(day);
                if (!File.Exists(path))
                    continue;

                foreach (string row in File.ReadLines(path))
                {
                    if (row.Length == 0)
                        continue;

                    var columns = row.Split('\t');
                    long start;
                    long end;
                    if (columns.Length == 4 && columns[2].Length > 0 && columns[3].Length > 0 &&
                        long.TryParse(columns[0], NumberStyles.None, Invariant, out start) &&
                        long.TryParse(columns[1], NumberStyles.None, Invariant, out end) &&
                        end > start && end <= DateTime.MaxValue.Ticks)
                    {
                        AddClipped(visits, new Visit(new AppIdentity(columns[2], columns[3]),
                            new DateTime(start, DateTimeKind.Utc), new DateTime(end, DateTimeKind.Utc)), from, to);
                    }
                }
            }

            AddClipped(visits, current, from, to);
            return visits;
        }

        private string FileFor(DateTime utc)
        {
            return Path.Combine(folder, utc.ToString("yyyy-MM-dd", Invariant) + ".tsv");
        }

        private static void AddClipped(List<Visit> visits, Visit visit, DateTime from, DateTime to)
        {
            if (visit == null || visit.End <= from || visit.Start >= to)
                return;

            DateTime start = visit.Start < from ? from : visit.Start;
            DateTime end = visit.End > to ? to : visit.End;
            int last = visits.Count - 1;
            if (last >= 0 && visits[last].App.Key == visit.App.Key && visits[last].End == start)
                visits[last] = new Visit(visit.App, visits[last].Start, end);
            else
                visits.Add(new Visit(visit.App, start, end));
        }
    }
}
