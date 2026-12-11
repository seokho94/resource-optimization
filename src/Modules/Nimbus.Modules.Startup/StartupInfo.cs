// 시작 항목의 표시 정보: 실행 파일 경로 해석, 서명자, 시작 영향 근사. 모두 읽기 전용이며 실패해도 스캔을 막지 않는다.
using System.Xml.Linq;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Startup;

/// <summary>ScanItem.Details에 쓰는 키와 값. UI는 이 값을 리소스 문자열로 바꿔 보여 준다.</summary>
public static class StartupDetails
{
    public const string Path = "path";
    public const string Signature = "signature";
    public const string Publisher = "publisher";
    public const string Impact = "impact";
    public const string ImpactBasis = "impactBasis";
    public const string Source = "source";

    /// <summary>서명자를 확인했다.</summary>
    public const string Signed = "signed";

    /// <summary>서명 없음·조회 실패·경로를 알 수 없음. UI 표시는 '확인 안 됨'(startup.publisher.unverified).</summary>
    public const string Unverified = "unverified";

    public const string High = "high";
    public const string Medium = "medium";
    public const string Low = "low";

    /// <summary>근거가 없어 측정 안 됨.</summary>
    public const string NotMeasured = "notMeasured";

    public const string BasisEvent = "event";
    public const string BasisSize = "size";
    public const string BasisNone = "none";
}

internal static class StartupInfo
{
    public const string PerformanceChannel = "Microsoft-Windows-Diagnostics-Performance/Operational";

    // 이벤트 ID 101 = 앱 시작 지연(Diagnostics-Performance). [가정] 필드 이름 FileName/Name/TotalTime(ms)은 PoC에서 대조한다.
    public const string PerformanceXPath = "*[System[(EventID=101)]]";
    private const int MaxEvents = 200;

    private const long HighEventMs = 3000;
    private const long MediumEventMs = 1000;
    private const long HighSizeBytes = 50L * 1024 * 1024;
    private const long MediumSizeBytes = 10L * 1024 * 1024;

    /// <summary>명령줄(따옴표 처리 포함)에서 실행 파일 경로를 뽑는다. 전체 경로를 알 수 없으면 null.</summary>
    public static string? ExecutablePath(string commandLine)
    {
        var text = commandLine.Trim();
        if (text.Length == 0) return null;

        string candidate;
        if (text[0] == '"')
        {
            var end = text.IndexOf('"', 1);
            if (end < 0) return null;
            candidate = text[1..end];
        }
        else
        {
            // 따옴표 없는 경로는 공백 앞까지가 아니라 ".exe" 등 확장자까지를 실행 파일로 본다(공백이 든 경로 대응).
            candidate = text;
            var m = System.Text.RegularExpressions.Regex.Match(text, @"^.+?\.(exe|com|bat|cmd)(?=\s|$)",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            if (m.Success) candidate = m.Value;
            else
            {
                var space = text.IndexOf(' ');
                if (space > 0) candidate = text[..space];
            }
        }

        return candidate.Length >= 3 && candidate[1] == ':' && candidate[2] == '\\' ? candidate : null;
    }

    /// <summary>서명자 정보. 서명 없음·조회 실패·경로 없음은 모두 '확인 안 됨'이다.</summary>
    public static (string Signature, string? Publisher) Signer(ScanContext ctx, string? path)
    {
        if (path is null) return (StartupDetails.Unverified, null);
        SignerInfo? info;
        try
        {
            info = ctx.Signatures.GetSigner(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            ctx.Log.Write(LogLevel.Debug, "startup.signer.failed");
            return (StartupDetails.Unverified, null);
        }

        return info?.Subject is { Length: > 0 } subject ? (StartupDetails.Signed, CommonName(subject)) : (StartupDetails.Unverified, null);
    }

    /// <summary>"CN=Contoso, O=Contoso Ltd" 형태에서 CN 값을 뽑는다. 없으면 주체 전체.</summary>
    internal static string CommonName(string subject)
    {
        foreach (var part in subject.Split(','))
        {
            var p = part.Trim();
            if (p.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) && p.Length > 3) return p[3..].Trim('"');
        }

        return subject;
    }

    /// <summary>최근 앱 시작 지연 이벤트의 실행 파일 이름(소문자) → 최대 지연 시간(ms).</summary>
    public static Dictionary<string, long> LoadStartupDelays(ScanContext ctx)
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> events;
        try
        {
            events = ctx.EventLog.Query(PerformanceChannel, PerformanceXPath, MaxEvents);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            ctx.Log.Write(LogLevel.Debug, "startup.events.unavailable");
            return result;
        }

        foreach (var xml in events)
        {
            try
            {
                var data = XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName == "Data" && e.Attribute("Name") is not null)
                    .ToDictionary(e => e.Attribute("Name")!.Value, e => e.Value, StringComparer.OrdinalIgnoreCase);
                if (!data.TryGetValue("TotalTime", out var total) || !long.TryParse(total, out var ms)) continue;
                var file = data.GetValueOrDefault("FileName") ?? data.GetValueOrDefault("Name");
                if (string.IsNullOrWhiteSpace(file)) continue;
                var key = System.IO.Path.GetFileName(file.Replace('/', '\\'));
                result[key] = Math.Max(result.GetValueOrDefault(key), ms);
            }
            catch (System.Xml.XmlException)
            {
                // 형식이 다른 이벤트는 건너뛴다.
            }
        }

        return result;
    }

    /// <summary>
    /// 시작 영향 근사: 시작 지연 이벤트가 있으면 그 시간으로, 없으면 실행 파일 크기로 추정한다.
    /// 둘 다 없으면 '측정 안 됨'. 작업 관리자 값과 같지 않은 근사치다.
    /// </summary>
    public static (string Impact, string Basis) Impact(ScanContext ctx, string? path, IReadOnlyDictionary<string, long> delays)
    {
        if (path is null) return (StartupDetails.NotMeasured, StartupDetails.BasisNone);

        if (delays.TryGetValue(System.IO.Path.GetFileName(path), out var ms))
            return (ms >= HighEventMs ? StartupDetails.High : ms >= MediumEventMs ? StartupDetails.Medium : StartupDetails.Low, StartupDetails.BasisEvent);

        long? size = null;
        try
        {
            size = ctx.Files.GetFileSize(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            ctx.Log.Write(LogLevel.Debug, "startup.size.failed");
        }

        return size is null
            ? (StartupDetails.NotMeasured, StartupDetails.BasisNone)
            : (size >= HighSizeBytes ? StartupDetails.High : size >= MediumSizeBytes ? StartupDetails.Medium : StartupDetails.Low, StartupDetails.BasisSize);
    }

    public static Dictionary<string, string> BuildDetails(ScanContext ctx, string source, string? path, IReadOnlyDictionary<string, long> delays)
    {
        var (signature, publisher) = Signer(ctx, path);
        var (impact, basis) = Impact(ctx, path, delays);
        var details = new Dictionary<string, string>
        {
            [StartupDetails.Source] = source,
            [StartupDetails.Signature] = signature,
            [StartupDetails.Impact] = impact,
            [StartupDetails.ImpactBasis] = basis,
        };
        if (path is not null) details[StartupDetails.Path] = path;
        if (publisher is not null) details[StartupDetails.Publisher] = publisher;
        return details;
    }
}
