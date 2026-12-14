// 설계 근거: feature-spec 2.9절(F-19), architecture.md 2.2절. 예약 정리 작업의 일정·고정 경로·작업 XML.
using System.Globalization;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Nimbus.Core.Serialization;

namespace Nimbus.Core.Scheduling;

[JsonConverter(typeof(StrictEnumConverter<ScheduleFrequency>))]
public enum ScheduleFrequency
{
    Daily,
    Weekly,
    Monthly,
}

/// <summary>예약 일정. 매일/매주(요일)/매월(일자) + 시각.</summary>
public sealed record ScheduleSpec
{
    public ScheduleFrequency Frequency { get; init; } = ScheduleFrequency.Weekly;

    /// <summary>하루 중 실행 시각(0~23).</summary>
    public int Hour { get; init; } = 3;
    public int Minute { get; init; }

    /// <summary>매주일 때 요일(System.DayOfWeek 값, 0=일요일). 비어 있으면 일요일.</summary>
    public IReadOnlyList<int> DaysOfWeek { get; init; } = [];

    /// <summary>매월일 때 일자(1~28). 28 초과는 짧은 달에 건너뛰므로 받지 않는다.</summary>
    public int DayOfMonth { get; init; } = 1;

    public bool IsValid() =>
        Hour is >= 0 and <= 23 && Minute is >= 0 and <= 59
        && Enum.IsDefined(Frequency)
        && DayOfMonth is >= 1 and <= 28
        && DaysOfWeek.All(d => d is >= 0 and <= 6);
}

/// <summary>예약 정리 작업의 고정 값. 작업 경로와 실행 파일 경로는 어디서도 인수로 받지 않는다.</summary>
public static class ScheduledCleanupTask
{
    public const string TaskName = "ScheduledCleanup";
    public const string TaskPath = NimbusNames.ScheduledTaskFolder + @"\" + TaskName;
    public const string ExecutableName = "Nimbus.Scheduled.exe";

    /// <summary>실행 제한(NFR-P6). ISO 8601 기간.</summary>
    public const string ExecutionTimeLimit = "PT30M";

    /// <summary>%ProgramFiles%\Nimbus\Nimbus.Scheduled.exe.</summary>
    public static string ExecutablePath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), NimbusNames.ProductFolderName, ExecutableName);
}

/// <summary>작업 XML의 비교 가능한 요약. 작업 스케줄러가 돌려주는 XML은 서식이 달라 문자열 비교를 못 하므로 의미 필드만 뽑아 비교한다.</summary>
public sealed record ScheduledTaskSnapshot(
    string Command,
    bool Enabled,
    bool Highest,
    bool OnlyOnAc,
    bool StartWhenAvailable,
    bool RunOnlyIfIdle,
    string TimeLimit,
    ScheduleFrequency Frequency,
    string TimeOfDay,
    string DaysOfWeek,
    int DayOfMonth)
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private static readonly string[] DayNames = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] MonthNames =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    public static ScheduledTaskSnapshot FromSpec(ScheduleSpec spec, string exePath, bool enabled, bool highest)
    {
        int[] days = spec.Frequency == ScheduleFrequency.Weekly ? NormalizedDays(spec) : [];
        return new ScheduledTaskSnapshot(
            exePath, enabled, highest, true, true, true, ScheduledCleanupTask.ExecutionTimeLimit, spec.Frequency,
            $"{spec.Hour:D2}:{spec.Minute:D2}", string.Join(',', days),
            spec.Frequency == ScheduleFrequency.Monthly ? spec.DayOfMonth : 0);
    }

    /// <summary>XML을 요약으로 바꾼다. 알아볼 수 없으면 null(변조로 본다).</summary>
    public static ScheduledTaskSnapshot? TryParse(string xml)
    {
        try
        {
            XElement? task = XDocument.Parse(xml).Root;
            if (task is null || task.Name != Ns + "Task")
                return null;
            XElement? settings = task.Element(Ns + "Settings");
            XElement? principal = task.Element(Ns + "Principals")?.Element(Ns + "Principal");
            XElement[] triggers = [.. task.Element(Ns + "Triggers")?.Elements() ?? []];
            XElement[] actions = [.. task.Element(Ns + "Actions")?.Elements() ?? []];
            if (triggers.Length != 1 || actions.Length != 1 || actions[0].Name != Ns + "Exec"
                || actions[0].Element(Ns + "Arguments") is { Value.Length: > 0 })
                return null;

            XElement trigger = triggers[0];
            ScheduleFrequency frequency;
            string days = "";
            int dayOfMonth = 0;
            if (trigger.Element(Ns + "ScheduleByDay") is not null)
            {
                frequency = ScheduleFrequency.Daily;
            }
            else if (trigger.Element(Ns + "ScheduleByWeek") is { } week)
            {
                frequency = ScheduleFrequency.Weekly;
                string[] names = [.. week.Element(Ns + "DaysOfWeek")?.Elements().Select(e => e.Name.LocalName) ?? []];
                days = string.Join(',', names.Select(n => Array.IndexOf(DayNames, n)).Order());
            }
            else if (trigger.Element(Ns + "ScheduleByMonth") is { } month)
            {
                frequency = ScheduleFrequency.Monthly;
                string[] dom = [.. month.Element(Ns + "DaysOfMonth")?.Elements(Ns + "Day").Select(e => e.Value) ?? []];
                if (dom.Length != 1)
                    return null;
                dayOfMonth = int.Parse(dom[0], CultureInfo.InvariantCulture);
            }
            else
            {
                return null;
            }

            string? start = trigger.Element(Ns + "StartBoundary")?.Value;
            if (!DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime boundary))
                return null;

            return new ScheduledTaskSnapshot(
                actions[0].Element(Ns + "Command")?.Value.Trim() ?? "",
                Flag(settings, "Enabled", true) && Flag(trigger, "Enabled", true),
                principal?.Element(Ns + "RunLevel")?.Value == "HighestAvailable",
                Flag(settings, "DisallowStartIfOnBatteries", false),
                Flag(settings, "StartWhenAvailable", false),
                Flag(settings, "RunOnlyIfIdle", false),
                settings?.Element(Ns + "ExecutionTimeLimit")?.Value ?? "",
                frequency, $"{boundary.Hour:D2}:{boundary.Minute:D2}", days, dayOfMonth);
        }
        catch (Exception e) when (e is System.Xml.XmlException or FormatException or OverflowException)
        {
            return null;
        }
    }

    private static bool Flag(XElement? parent, string name, bool missing) =>
        parent?.Element(Ns + name) is { } e ? string.Equals(e.Value, "true", StringComparison.OrdinalIgnoreCase) : missing;

    private static int[] NormalizedDays(ScheduleSpec spec) => spec.DaysOfWeek.Count == 0 ? [0] : [.. spec.DaysOfWeek.Distinct().Order()];

    /// <summary>예약 작업 XML을 만든다(작업 스케줄러 스키마 1.4). 인수는 없다.</summary>
    public static string BuildXml(ScheduleSpec spec, string exePath, bool enabled, bool highest)
    {
        var boundary = new XElement(Ns + "StartBoundary", $"2026-01-01T{spec.Hour:D2}:{spec.Minute:D2}:00");
        XElement trigger = spec.Frequency switch
        {
            ScheduleFrequency.Daily => new XElement(Ns + "CalendarTrigger", boundary,
                new XElement(Ns + "ScheduleByDay", new XElement(Ns + "DaysInterval", 1))),
            ScheduleFrequency.Weekly => new XElement(Ns + "CalendarTrigger", boundary,
                new XElement(Ns + "ScheduleByWeek",
                    new XElement(Ns + "DaysOfWeek", NormalizedDays(spec).Select(d => new XElement(Ns + DayNames[d]))),
                    new XElement(Ns + "WeeksInterval", 1))),
            _ => new XElement(Ns + "CalendarTrigger", boundary,
                new XElement(Ns + "ScheduleByMonth",
                    new XElement(Ns + "DaysOfMonth", new XElement(Ns + "Day", spec.DayOfMonth)),
                    new XElement(Ns + "Months", MonthNames.Select(m => new XElement(Ns + m))))),
        };

        var task = new XElement(Ns + "Task", new XAttribute("version", "1.4"),
            new XElement(Ns + "RegistrationInfo", new XElement(Ns + "URI", ScheduledCleanupTask.TaskPath)),
            new XElement(Ns + "Triggers", trigger),
            new XElement(Ns + "Principals",
                new XElement(Ns + "Principal", new XAttribute("id", "Author"),
                    new XElement(Ns + "LogonType", "InteractiveToken"),
                    new XElement(Ns + "RunLevel", highest ? "HighestAvailable" : "LeastPrivilege"))),
            new XElement(Ns + "Settings",
                new XElement(Ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(Ns + "DisallowStartIfOnBatteries", true),
                new XElement(Ns + "StopIfGoingOnBatteries", true),
                new XElement(Ns + "StartWhenAvailable", true),
                new XElement(Ns + "RunOnlyIfIdle", true),
                new XElement(Ns + "IdleSettings",
                    new XElement(Ns + "Duration", "PT10M"), new XElement(Ns + "WaitTimeout", "PT1H"),
                    new XElement(Ns + "StopOnIdleEnd", true), new XElement(Ns + "RestartOnIdle", false)),
                new XElement(Ns + "AllowStartOnDemand", true),
                new XElement(Ns + "Enabled", enabled),
                new XElement(Ns + "ExecutionTimeLimit", ScheduledCleanupTask.ExecutionTimeLimit)),
            new XElement(Ns + "Actions", new XAttribute("Context", "Author"),
                new XElement(Ns + "Exec", new XElement(Ns + "Command", exePath))));
        return new XDocument(new XDeclaration("1.0", "UTF-16", null), task).ToString();
    }
}
