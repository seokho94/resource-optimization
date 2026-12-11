namespace Nimbus.Core.Licensing;

/// <summary>제품 에디션.</summary>
public enum LicenseEdition
{
    Free,
    Pro,
}

/// <summary>라이선스 상태의 출처. 지금은 로컬뿐이며 서버·구독 출처는 없다.</summary>
public enum LicenseSource
{
    Local,
}

/// <summary>라이선스 상태. <paramref name="ExpiresAt"/>이 null이면 만료가 없다.</summary>
public sealed record LicenseStatus(LicenseEdition Edition, LicenseSource Source, DateTimeOffset? ExpiresAt);
