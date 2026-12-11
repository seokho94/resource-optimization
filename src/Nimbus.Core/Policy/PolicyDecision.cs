namespace Nimbus.Core.Policy;

public enum PolicyDecisionKind
{
    Allowed,
    AllowedWithConfirmation,
    Denied,
}

/// <summary>정책 평가 결과. 거부일 때 <see cref="ReasonCode"/>는 사용자 문구 리소스와 매핑되는 코드다.</summary>
public readonly record struct PolicyDecision(PolicyDecisionKind Kind, string? ReasonCode)
{
    public static PolicyDecision Allowed { get; } = new(PolicyDecisionKind.Allowed, null);

    public bool IsDenied => Kind == PolicyDecisionKind.Denied;

    public static PolicyDecision Deny(string reasonCode) => new(PolicyDecisionKind.Denied, reasonCode);
}

/// <summary>거부 사유 코드.</summary>
public static class PolicyReasonCodes
{
    public const string L1Path = "L1.Path";
    public const string L1RegistryKey = "L1.RegistryKey";
    public const string L1Service = "L1.Service";
    public const string L1MicrosoftTask = "L1.MicrosoftTask";
    public const string L1Command = "L1.Command";

    public const string L2OutsideRoot = "L2.OutsideRoot";
    public const string L2RootUnavailable = "L2.RootUnavailable";
    public const string L2RegistryOutsidePrefix = "L2.RegistryOutsidePrefix";

    public const string InvalidPath = "Path.Invalid";
    public const string InvalidRegistryKey = "Registry.Invalid";
    public const string InvalidName = "Name.Invalid";

    /// <summary>정의 파일이 허용 루트를 넓히려 함(P-5).</summary>
    public const string P5WidenRoot = "P5.WidenRoot";

    public const string V1Absolute = "V1.Absolute";
    public const string V1RelativeSegment = "V1.RelativeSegment";
    public const string V1Wildcard = "V1.Wildcard";
    public const string V1Profile = "V1.Profile";
    public const string V2LeafNotAllowed = "V2.LeafNotAllowed";
    public const string V3DeniedSegment = "V3.DeniedSegment";
    public const string V4TooShallow = "V4.TooShallow";
    public const string V6MachineScope = "V6.MachineScope";
}
