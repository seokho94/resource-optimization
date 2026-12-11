using Nimbus.Definitions;

namespace Nimbus.Modules.Privacy;

/// <summary>
/// 프라이버시 모듈이 쓰는 매핑 표. 처음에는 앱에 내장된 registry-map이고, 호스트가 검증을 마친 정의 파일을 받으면 <see cref="Use"/>로 바꾼다.
/// 어떤 매핑 표든 <see cref="RegistryMapPolicyChecker"/>를 통과해야 쓰인다(통과하지 못하면 이전 표를 그대로 둔다).
/// </summary>
public static class PrivacyMapCatalog
{
    private static RegistryMapFile? _current;

    public static RegistryMapFile Current => Volatile.Read(ref _current) ?? RegistryMapLoader.BuiltinMap;

    /// <summary>정책 검사를 통과한 표만 받아들인다. 위반 목록을 돌려주며 비어 있으면 적용된 것이다.</summary>
    public static IReadOnlyList<string> Use(RegistryMapFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var errors = RegistryMapPolicyChecker.Check(map);
        if (errors.Count == 0)
        {
            Volatile.Write(ref _current, map);
        }

        return errors;
    }
}
