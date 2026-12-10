// 설계 근거: docs/design/architecture.md 모듈 레지스트리, AD-2. 호스트는 허용되지 않은 모듈을 열거조차 하지 않는다.
using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Registry;

public sealed class ModuleRegistry
{
    private readonly ModuleRegistration[] _registrations;

    private ModuleRegistry(HostKind host, ModuleRegistration[] registrations)
    {
        Host = host;
        _registrations = registrations;
    }

    public HostKind Host { get; }

    /// <summary>호스트에서 실행할 수 있는 모듈. ExecutionOrder, Id 순으로 정렬된다.</summary>
    public IReadOnlyList<ModuleRegistration> Modules => _registrations;

    public ModuleRegistration? Find(string id)
    {
        foreach (var r in _registrations)
        {
            if (r.Descriptor.Id == id) return r;
        }
        return null;
    }

    /// <summary>
    /// 여러 어셈블리의 생성 카탈로그를 합쳐 호스트용 레지스트리를 만든다.
    /// 어셈블리 간 중복 기능 ID는 예외로 처리한다(같은 어셈블리 안의 중복은 컴파일 오류).
    /// </summary>
    public static ModuleRegistry Create(HostKind host, params IEnumerable<ModuleRegistration>[] catalogs)
    {
        if (host == 0 || (host & (host - 1)) != 0)
        {
            throw new ArgumentException("호스트는 하나만 지정해야 한다.", nameof(host));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var allowed = new List<ModuleRegistration>();
        foreach (var catalog in catalogs)
        {
            foreach (var r in catalog)
            {
                var invalid = r.Descriptor.Validate();
                if (invalid is not null)
                {
                    throw new InvalidOperationException($"모듈 {r.Descriptor.Id}: {invalid}");
                }
                if (!seen.Add(r.Descriptor.Id))
                {
                    throw new InvalidOperationException($"기능 ID가 중복되었다: {r.Descriptor.Id}");
                }
                if (IsAllowed(r.Descriptor, host)) allowed.Add(r);
            }
        }

        allowed.Sort(static (a, b) =>
        {
            var c = a.Descriptor.ExecutionOrder.CompareTo(b.Descriptor.ExecutionOrder);
            return c != 0 ? c : string.CompareOrdinal(a.Descriptor.Id, b.Descriptor.Id);
        });
        return new ModuleRegistry(host, allowed.ToArray());
    }

    /// <summary>
    /// 호스트 허용 여부. Scheduled 호스트는 무인 실행이므로 Schedulable(삭제형 '하') 모듈만 허용하고
    /// 설정 변경형 모듈은 AllowedHosts에 Scheduled가 있어도 제외한다(F-19).
    /// </summary>
    public static bool IsAllowed(ModuleDescriptor descriptor, HostKind host) =>
        descriptor.IsAllowedOn(host) && (host != HostKind.Scheduled || descriptor.Schedulable);
}
