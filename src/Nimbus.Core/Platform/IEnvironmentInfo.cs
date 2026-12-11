namespace Nimbus.Core.Platform;

/// <summary>OS 빌드·에디션 정보.</summary>
public sealed record OsInfo(
    int MajorVersion,
    int MinorVersion,
    int BuildNumber,
    int? UpdateBuildRevision,
    string? EditionId,
    string? DisplayVersion,
    uint ProductType,
    bool Is64BitOperatingSystem);

public interface IEnvironmentInfo
{
    OsInfo GetOsInfo();
}
