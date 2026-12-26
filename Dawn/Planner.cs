using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Dawn;

partial class State
{
    public PlannerData Planner { get; set; } = new();
    public bool ValidPlanner()
    {
        if (Folders==null || Projects==null || Planner?.Tasks==null || Planner.Agenda==null ||
            Planner.Counters==null || Planner.Focus?.Records==null) return false;
        var c=Planner.Focus;
        if (c.Minutes is <1 or >180 || c.Rest is <1 or >120 ||
            c.PausedTicks<0 || c.PausedTicks>c.Duration*TimeSpan.TicksPerSecond ||
            c.SinceUtc?.Year is <1900 or >9900 ||
            c.Records.Any(r=>r==null || r.EndUtc.Year is <1900 or >9900 ||
                r.Ticks<=0 || r.Ticks>180*TimeSpan.TicksPerMinute) ||
            c.Records.Sum(r=>r.Ticks/TimeSpan.TicksPerSecond)>int.MaxValue-2000000) return false;
        if (Planner.Agenda.Any(e=>e==null || e.Title==null || e.Note==null || e.Except==null ||
            e.Repeat==null || e.Start.Year is <1900 or >2200 || e.Length is <1 or >1440 ||
            e.Lead is < -1 or >1440)) return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        if (Planner.Tasks.Any(t=>t==null || t.Title==null || t.Category==null ||
            string.IsNullOrWhiteSpace(t.Id) || !ids.Add(t.Id) || t.Priority is <0 or >3)) return false;
        if (Planner.Counters.Any(t=>t==null || t.Title==null || t.Kind==null)) return false;
        return Folders.All(f=>f!=null&&f.Name!=null&&f.Path!=null) &&
            Projects.All(p=>p!=null&&p.Name!=null&&p.Path!=null&&p.Next!=null&&p.Tasks!=null&&
                p.Manual is not (<0 or >100)&&p.Tasks.All(t=>t!=null&&t.Title!=null));
    }
}

public sealed class PlannerData
{
    public List<AgendaEntry> Agenda { get; set; } = new();
    public List<DailyTask> Tasks { get; set; } = new();
    public List<DayCounter> Counters { get; set; } = new();
    public StudyClock Focus { get; set; } = new();
}

public sealed class AgendaEntry
{
    public bool Course { get; set; }
    public int Length { get; set; } = 60;
    public string Title { get; set; } = "";
    public DateTime Start { get; set; }
    public string Repeat { get; set; } = "不重复";
    public DateTime? Until { get; set; }
    public int Lead { get; set; } = 0;
    public DateTime Alerted { get; set; }
    public string Note { get; set; } = "";
    public List<DateTime> Except { get; set; } = new();

    public bool On(DateTime date)
    {
        var d = date.Date;
        if (d < Start.Date || d > Until?.Date || Except.Contains(d)) return false;
        return Repeat switch
        {
            "每天" => true,
            "工作日" => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
            "每周" => Start.DayOfWeek == d.DayOfWeek,
            "每月" => d.Day == Math.Min(Start.Day, DateTime.DaysInMonth(d.Year, d.Month)),
            "每年" => d.Month == Start.Month && d.Day == Math.Min(Start.Day, DateTime.DaysInMonth(d.Year, d.Month)),
            _ => d == Start.Date
        };
    }
}

public sealed class DailyTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public DateTime Day { get; set; } = DateTime.Today;
    public DateTime? Due { get; set; }
    public DateTime? Finished { get; set; }
    public string Category { get; set; } = "";
    public int Priority { get; set; }
    public bool Carry { get; set; } = true;
    public bool VisibleOn(DateTime d) => d.Date == Day.Date ||
        (Carry && d.Date > Day.Date && (Finished == null || Finished.Value.Date >= d.Date));
}

public sealed class DayCounter
{
    public string Kind { get; set; } = "考试";
    public string Title { get; set; } = "";
    public DateTime Target { get; set; } = DateTime.Today;
    public bool Annual { get; set; }
    public DateTime At(DateTime today)
    {
        if (!Annual || Target.Date >= today.Date) return Target.Date;
        DateTime OnYear(int y) => new(y, Target.Month, Math.Min(Target.Day, DateTime.DaysInMonth(y, Target.Month)));
        var next = OnYear(today.Year);
        return next < today.Date && today.Year < 9999 ? OnYear(today.Year + 1) : next;
    }
}

public sealed class StudyClock
{
    public int Minutes { get; set; } = 25;
    public int Rest { get; set; } = 5;
    public bool Break { get; set; }
    public DateTime? SinceUtc { get; set; }
    public long PausedTicks { get; set; }
    [JsonIgnore] public double PausedSeconds => PausedTicks/(double)TimeSpan.TicksPerSecond;
    public List<FocusRecord> Records { get; set; } = new();
    [JsonIgnore] public int Duration => 60 * (Break ? Rest : Minutes);
    long Segment(DateTime utc) => SinceUtc is DateTime started ?
        Math.Clamp(utc.Ticks-started.Ticks,0,Math.Max(0,Duration*TimeSpan.TicksPerSecond-PausedTicks)) : 0;
    public double Elapsed(DateTime utc) => (PausedTicks+Segment(utc))/(double)TimeSpan.TicksPerSecond;
    public void Pause(DateTime now)
    {
        var ticks=Segment(now);
        if (!Break && SinceUtc is DateTime from && ticks>0)
            Records.Add(new FocusRecord { EndUtc=from.AddTicks(ticks), Ticks=ticks });
        PausedTicks+=ticks;
        SinceUtc = null;
    }
    public bool Finish(DateTime now)
    {
        if (SinceUtc == null || Elapsed(now) < Duration) return false;
        Pause(now);
        Reset();
        Break = !Break;
        return true;
    }
    public Dictionary<DateTime,int> Totals(DateTime now)
    {
        var days = new Dictionary<DateTime,long>();
        void Add(DateTime end, long ticks)
        {
            while (ticks > 0)
            {
                DateTime day = end.AddTicks(-1).ToLocalTime().Date;
                long inDay=(end-day.ToUniversalTime()).Ticks;
                long count = inDay>0 ? Math.Min(ticks,inDay) : ticks;
                days[day] = days.GetValueOrDefault(day) + count;
                ticks -= count;
                end = end.AddTicks(-count);
            }
        }
        foreach (var r in Records) Add(r.EndUtc, r.Ticks);
        if (!Break && SinceUtc is DateTime from)
        {
            var ticks=Segment(now);
            if (ticks>0) Add(from.AddTicks(ticks),ticks);
        }
        return days.ToDictionary(p=>p.Key,p=>(int)(p.Value/TimeSpan.TicksPerSecond));
    }
    public void Reset()
    {
        SinceUtc = null;
        PausedTicks = 0;
    }
}

public sealed class FocusRecord
{
    public DateTime EndUtc { get; set; }
    public long Ticks { get; set; }
}
