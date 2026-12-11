using Microsoft.CodeAnalysis;

namespace Nimbus.Engine.Generators;

/// <summary>[Module] 특성 인자를 값으로 읽는다. 기본값은 Nimbus.Engine.Abstractions.ModuleAttribute와 같아야 한다.</summary>
internal static class ModuleAttributeReader
{
    private const int ScopeBoth = 3;      // ScopeSupport.Both
    private const int HostUiElevated = 3; // HostKind.Ui | HostKind.Elevated

    public static ModuleInfo Read(AttributeData attr)
    {
        var info = new ModuleInfo
        {
            Scopes = ScopeBoth,
            AllowedHosts = HostUiElevated,
            ScanTimeoutSeconds = 60,
        };

        var a = attr.ConstructorArguments;
        if (a.Length == 7)
        {
            info.Id = a[0].Value as string ?? "";
            info.Key = a[1].Value as string ?? "";
            info.Category = ToInt(a[2]);
            info.Elevation = ToInt(a[3]);
            info.MaxRisk = ToInt(a[4]);
            info.Rollback = ToInt(a[5]);
            info.ExecutionOrder = ToInt(a[6]);
        }

        foreach (var kv in attr.NamedArguments)
        {
            switch (kv.Key)
            {
                case "Scopes": info.Scopes = ToInt(kv.Value); break;
                case "AllowedHosts": info.AllowedHosts = ToInt(kv.Value); break;
                case "Schedulable": info.Schedulable = kv.Value.Value is true; break;
                case "LockedOnManagedPc": info.LockedOnManagedPc = kv.Value.Value is true; break;
                case "ScanTimeoutSeconds": info.ScanTimeoutSeconds = ToInt(kv.Value); break;
            }
        }
        return info;
    }

    private static int ToInt(TypedConstant c) => c.Value is null ? 0 : Convert.ToInt32(c.Value);
}
