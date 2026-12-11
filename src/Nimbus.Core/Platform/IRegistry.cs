namespace Nimbus.Core.Platform;

/// <summary>레지스트리 루트 하이브.</summary>
public enum RegistryHiveId
{
    ClassesRoot,
    CurrentUser,
    LocalMachine,
    Users,
}

/// <summary>64/32비트 레지스트리 뷰(WOW64 리디렉션 선택).</summary>
public enum RegistryViewId
{
    Registry64,
    Registry32,
}

/// <summary>레지스트리 값 종류. Win32 <c>REG_*</c> 번호와 같게 둬서 읽은 종류를 그대로 보존한다.</summary>
public enum RegistryValueType : uint
{
    None = 0,
    String = 1,
    ExpandString = 2,
    Binary = 3,
    DWord = 4,
    DWordBigEndian = 5,
    Link = 6,
    MultiString = 7,
    QWord = 11,
}

/// <summary>값 조회 결과의 상태. 키 없음과 값 없음을 구분한다.</summary>
public enum RegistryReadStatus
{
    Found,
    KeyNotFound,
    ValueNotFound,
}

/// <summary>읽은 값. <see cref="Bytes"/>는 저장된 원시 바이트(문자열은 UTF-16LE, 종료 NUL 포함)이다.</summary>
public sealed record RegistryValue(RegistryReadStatus Status, RegistryValueType Kind, byte[] Bytes)
{
    public bool Exists => Status == RegistryReadStatus.Found;
}

/// <summary>레지스트리 읽기·쓰기 추상화. 구현은 Nimbus.Platform.Windows. 정책(L2) 검사는 호출 계층 책임이다.</summary>
public interface IRegistry
{
    RegistryValue GetValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName);

    /// <summary>값을 쓴다. 키가 없으면 만든다. 값 종류를 그대로 기록한다.</summary>
    void SetValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName, RegistryValueType kind, ReadOnlySpan<byte> data);

    /// <summary>값을 지운다. 키나 값이 없으면 false.</summary>
    bool DeleteValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName);

    /// <summary>키 바로 아래 값 이름 목록(기본값 제외). 키가 없으면 빈 목록.</summary>
    IReadOnlyList<string> GetValueNames(RegistryHiveId hive, RegistryViewId view, string subKey);

    /// <summary>키 바로 아래 하위 키 이름 목록. 키가 없으면 빈 목록.</summary>
    IReadOnlyList<string> GetSubKeyNames(RegistryHiveId hive, RegistryViewId view, string subKey);

    bool KeyExists(RegistryHiveId hive, RegistryViewId view, string subKey);

    /// <summary>키와 하위 키 전체를 지운다. 키가 없으면 false.</summary>
    bool DeleteKeyTree(RegistryHiveId hive, RegistryViewId view, string subKey);
}
