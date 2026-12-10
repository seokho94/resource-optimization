namespace Nimbus.Core;

/// <summary>제품 이름에서 파생되는 식별자. 제품명 변경 시 <see cref="ProductFolderName"/> 하나만 고친다.</summary>
public static class NimbusNames
{
    /// <summary>데이터·설치 폴더, 서비스·예약 작업 이름의 기준 이름.</summary>
    public const string ProductFolderName = "Nimbus";

    /// <summary>제품 서비스 이름.</summary>
    public const string ServiceName = ProductFolderName + "Svc";

    /// <summary>제품 예약 작업 폴더(작업 스케줄러 경로).</summary>
    public const string ScheduledTaskFolder = @"\" + ProductFolderName;
}
