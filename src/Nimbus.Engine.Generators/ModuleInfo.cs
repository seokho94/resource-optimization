using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Nimbus.Engine.Generators;

/// <summary>증분 파이프라인 캐시용 값 모델. 심볼을 담지 않고 값 동등성을 구현한다.</summary>
internal sealed class ModuleInfo : IEquatable<ModuleInfo>
{
    public string TypeName { get; set; } = "";       // global:: 포함 전체 이름
    public string DisplayName { get; set; } = "";
    public string Id { get; set; } = "";
    public string Key { get; set; } = "";
    public int Category { get; set; }
    public int Elevation { get; set; }
    public int MaxRisk { get; set; }
    public int Rollback { get; set; }
    public int ExecutionOrder { get; set; }
    public int Scopes { get; set; }
    public int AllowedHosts { get; set; }
    public bool Schedulable { get; set; }
    public bool LockedOnManagedPc { get; set; }
    public int ScanTimeoutSeconds { get; set; }
    public string? LocationPath { get; set; }
    public int LocationStart { get; set; }
    public int LocationLength { get; set; }
    public ImmutableArray<DiagnosticInfo> Diagnostics { get; set; } = ImmutableArray<DiagnosticInfo>.Empty;

    public Location? ToLocation() =>
        LocationPath is null
            ? null
            : Location.Create(LocationPath, new TextSpan(LocationStart, LocationLength), default(LinePositionSpan));

    public bool Equals(ModuleInfo? o) =>
        o is not null && TypeName == o.TypeName && Id == o.Id && Key == o.Key && Category == o.Category
        && Elevation == o.Elevation && MaxRisk == o.MaxRisk && Rollback == o.Rollback
        && ExecutionOrder == o.ExecutionOrder && Scopes == o.Scopes && AllowedHosts == o.AllowedHosts
        && Schedulable == o.Schedulable && LockedOnManagedPc == o.LockedOnManagedPc
        && ScanTimeoutSeconds == o.ScanTimeoutSeconds && LocationPath == o.LocationPath
        && Diagnostics.SequenceEqual(o.Diagnostics);

    public override bool Equals(object? obj) => Equals(obj as ModuleInfo);
    public override int GetHashCode() => (TypeName, Id, Key).GetHashCode();
}

internal sealed class DiagnosticInfo : IEquatable<DiagnosticInfo>
{
    public DiagnosticInfo(DiagnosticDescriptor descriptor, params string[] args)
    {
        Descriptor = descriptor;
        Args = args;
    }

    public DiagnosticDescriptor Descriptor { get; }
    public string[] Args { get; }

    public bool Equals(DiagnosticInfo? o) =>
        o is not null && Descriptor.Id == o.Descriptor.Id && Args.SequenceEqual(o.Args);

    public override bool Equals(object? obj) => Equals(obj as DiagnosticInfo);
    public override int GetHashCode() => Descriptor.Id.GetHashCode();
}
