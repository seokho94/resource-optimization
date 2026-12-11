using System.Globalization;
using System.Text;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.System.EventLog;

namespace Nimbus.Platform.Windows.Events;

/// <summary>Windows 이벤트 로그에서 System·Application 채널의 이벤트 메타데이터를 최신순으로 읽는다. 메시지 본문은 읽지 않는다.</summary>
public sealed class WindowsEventLogReader : IEventLogReader
{
    private const int MaxAllowedResults = 1000;

    // winevt.h: EVT_QUERY_FLAGS / EVT_RENDER_FLAGS 값.
    private const uint EvtQueryChannelPath = 0x1;
    private const uint EvtQueryReverseDirection = 0x200;
    private const uint EvtRenderEventXml = 1;

    public unsafe IReadOnlyList<EventLogEntry> Query(EventLogQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.EventIds.Count == 0 || query.MaxResults <= 0)
            return [];

        var xpath = BuildXPath(query);
        var max = Math.Min(query.MaxResults, MaxAllowedResults);
        var result = new List<EventLogEntry>();

        using var results = PInvoke.EvtQuery(null, query.Channel.ToString(), xpath,
            EvtQueryChannelPath | EvtQueryReverseDirection);
        if (results.IsInvalid)
            return [];

        var handles = new nint[16];
        while (result.Count < max)
        {
            uint returned;
            fixed (nint* h = handles)
            {
                if (!PInvoke.EvtNext(new EVT_HANDLE(results.DangerousGetHandle()), (uint)handles.Length, h, 0, 0, &returned))
                    break;
            }

            for (var i = 0; i < returned; i++)
            {
                var evt = new EVT_HANDLE(handles[i]);
                try
                {
                    if (result.Count >= max)
                        continue;
                    var xml = RenderXml(evt);
                    if (xml is not null && ParseEvent(xml, query.Channel) is { } entry)
                        result.Add(entry);
                }
                finally
                {
                    PInvoke.EvtClose(evt);
                }
            }
        }

        return result;
    }

    private static unsafe string? RenderXml(EVT_HANDLE evt)
    {
        uint used;
        uint props;
        PInvoke.EvtRender(default, evt, EvtRenderEventXml, 0, null, &used, &props);
        if (used == 0 || used > 1 << 20)
            return null;

        var buffer = new char[(used + 1) / 2];
        fixed (char* p = buffer)
        {
            return PInvoke.EvtRender(default, evt, EvtRenderEventXml, used, p, &used, &props)
                ? new string(p)
                : null;
        }
    }

    /// <summary>이벤트 XML에서 System 요소의 메타데이터만 꺼낸다(EventData·메시지는 읽지 않는다).</summary>
    internal static EventLogEntry? ParseEvent(string xml, EventLogChannel channel)
    {
        try
        {
            var doc = System.Xml.Linq.XDocument.Parse(xml);
            var sys = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "System");
            if (sys is null)
                return null;

            string? Child(string name) => sys.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
            string? Attr(string name, string attr) =>
                sys.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Attributes().FirstOrDefault(a => a.Name.LocalName == attr)?.Value;

            if (!int.TryParse(Child("EventID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                return null;
            _ = long.TryParse(Child("EventRecordID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var recordId);
            var time = DateTime.TryParse(Attr("TimeCreated", "SystemTime"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t) ? t : DateTime.MinValue;
            _ = byte.TryParse(Child("Level"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level);
            return new EventLogEntry(recordId, id, Attr("Provider", "Name") ?? string.Empty, time, MapLevel(level), channel);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    /// <summary>XPath를 만든다. 숫자 ID와 날짜만 쓰고, 공급자 이름은 허용 문자만 받아 주입을 막는다.</summary>
    internal static string BuildXPath(EventLogQuery query)
    {
        var sb = new StringBuilder("*[System[(");
        sb.Append(string.Join(" or ", query.EventIds.Select(id => $"EventID={id.ToString(CultureInfo.InvariantCulture)}")));
        sb.Append(')');
        if (!string.IsNullOrEmpty(query.Provider))
        {
            if (!IsSafeProviderName(query.Provider))
                throw new ArgumentException("공급자 이름에 허용되지 않는 문자가 있습니다.", nameof(query));
            sb.Append(CultureInfo.InvariantCulture, $" and Provider[@Name='{query.Provider}']");
        }

        var since = query.SinceUtc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        sb.Append(CultureInfo.InvariantCulture, $" and TimeCreated[@SystemTime>='{since}']");
        sb.Append("]]");
        return sb.ToString();
    }

    private static bool IsSafeProviderName(string name) =>
        name.Length <= 128 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ' ');

    private static EventLogLevel MapLevel(byte level) => level switch
    {
        1 => EventLogLevel.Critical,
        2 => EventLogLevel.Error,
        3 => EventLogLevel.Warning,
        4 => EventLogLevel.Information,
        5 => EventLogLevel.Verbose,
        _ => EventLogLevel.Unknown,
    };
}
