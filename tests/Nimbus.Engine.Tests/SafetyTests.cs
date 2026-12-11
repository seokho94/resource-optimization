using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Safety;

namespace Nimbus.Engine.Tests;

internal sealed class FakeProbe : IManagementProbe
{
    public bool Domain { get; init; }
    public bool Entra { get; init; }
    public bool Mdm { get; init; }
    public bool GroupPolicy { get; init; }
    public bool ThrowOnMdm { get; init; }
    public bool ThrowOnDomain { get; init; }

    public bool IsDomainJoined() => ThrowOnDomain ? throw new InvalidOperationException("NetGetJoinInformation 실패") : Domain;
    public bool IsEntraJoined() => Entra;
    public bool HasMdmEnrollment() => ThrowOnMdm ? throw new UnauthorizedAccessException() : Mdm;
    public bool HasGroupPolicyHistory() => GroupPolicy;
}

internal sealed class FakeOs(string? editionId, bool throws = false) : Core.Platform.IEnvironmentInfo
{
    public OsInfo GetOsInfo() => throws
        ? throw new InvalidOperationException()
        : new OsInfo(10, 0, 26100, 1, editionId, "24H2", 48, true);
}

public class EnvironmentDetectorTests
{
    private static EnvironmentSnapshot Detect(FakeProbe probe, FakeOs? os = null) =>
        new EnvironmentDetector(probe, os ?? new FakeOs("Professional")).Detect();

    [Fact]
    public void Nothing_detected_is_not_managed()
    {
        EnvironmentSnapshot s = Detect(new FakeProbe());
        Assert.False(s.ManagedPc.IsManaged);
        Assert.Equal(ManagedReason.None, s.ManagedPc.Reason);
        Assert.Equal("Professional", s.Edition.Name);
    }

    [Theory]
    [InlineData(true, false, false, false, ManagedReason.Domain)]
    [InlineData(false, true, false, false, ManagedReason.EntraJoined)]
    [InlineData(false, false, true, false, ManagedReason.MdmEnrolled)]
    [InlineData(false, false, false, true, ManagedReason.GroupPolicy)]
    public void Each_signal_marks_managed(bool domain, bool entra, bool mdm, bool gp, ManagedReason expected)
    {
        EnvironmentSnapshot s = Detect(new FakeProbe { Domain = domain, Entra = entra, Mdm = mdm, GroupPolicy = gp });
        Assert.True(s.ManagedPc.IsManaged);
        Assert.Equal(expected, s.ManagedPc.Reason);
    }

    [Fact]
    public void Probe_exception_is_treated_as_managed()
    {
        EnvironmentSnapshot s = Detect(new FakeProbe { ThrowOnMdm = true });
        Assert.True(s.ManagedPc.IsManaged);
        Assert.True(s.ManagedPc.Reason.HasFlag(ManagedReason.DetectionFailed));
    }

    [Fact]
    public void One_failure_keeps_other_signals_and_still_managed()
    {
        EnvironmentSnapshot s = Detect(new FakeProbe { ThrowOnDomain = true, Entra = true });
        Assert.True(s.ManagedPc.IsManaged);
        Assert.Equal(ManagedReason.DetectionFailed | ManagedReason.EntraJoined, s.ManagedPc.Reason);
    }

    [Fact]
    public void Edition_read_failure_is_treated_as_managed_with_unknown_edition()
    {
        EnvironmentSnapshot s = Detect(new FakeProbe(), new FakeOs(null, throws: true));
        Assert.True(s.ManagedPc.IsManaged);
        Assert.True(s.ManagedPc.Reason.HasFlag(ManagedReason.DetectionFailed));
        Assert.Equal("Unknown", s.Edition.Name);
    }

    [Theory]
    [InlineData("Core", true, false)]
    [InlineData("CoreSingleLanguage", true, false)]
    [InlineData("Professional", false, false)]
    [InlineData("Enterprise", false, true)]
    [InlineData("EnterpriseS", false, true)]
    [InlineData("Education", false, true)]
    [InlineData("ProfessionalEducation", false, true)]
    [InlineData(null, false, false)]
    public void Edition_classification(string? id, bool home, bool enterpriseOrEdu)
    {
        EditionInfo e = EnvironmentDetector.ClassifyEdition(id);
        Assert.Equal(home, e.IsHome);
        Assert.Equal(enterpriseOrEdu, e.IsEnterpriseOrEducation);
    }
}

internal sealed class FakeRestoreApi(RestorePointApiResult begin, bool throws = false) : IRestorePointApi
{
    public int BeginCalls { get; private set; }
    public List<long> Ended { get; } = [];

    public RestorePointApiResult Begin(string description)
    {
        BeginCalls++;
        return throws ? throw new InvalidOperationException() : begin;
    }

    public RestorePointApiResult End(long sequenceNumber)
    {
        Ended.Add(sequenceNumber);
        return new RestorePointApiResult(RestorePointApiStatus.Created, sequenceNumber, 0);
    }
}

public class RestorePointPolicyTests
{
    private static RestorePointApiResult R(RestorePointApiStatus s, long seq = 0) => new(s, seq, 0);

    [Fact]
    public void Not_required_does_not_call_api()
    {
        var api = new FakeRestoreApi(R(RestorePointApiStatus.Created, 5));
        RestorePointOutcome o = new RestorePointPolicy(api).Attempt(RestorePointRequirement.None, "x");
        Assert.Equal(RestorePointOutcomeKind.NotRequired, o.Kind);
        Assert.Equal(0, api.BeginCalls);
    }

    [Fact]
    public void Created_returns_sequence_and_End_closes_it()
    {
        var api = new FakeRestoreApi(R(RestorePointApiStatus.Created, 42));
        var policy = new RestorePointPolicy(api);
        RestorePointOutcome o = policy.Attempt(RestorePointRequirement.Attempt, "x");
        Assert.Equal(RestorePointOutcomeKind.Created, o.Kind);
        Assert.Equal(42, o.SequenceNumber);
        policy.End(o);
        Assert.Equal(new long[] { 42 }, api.Ended);
    }

    [Fact]
    public void End_is_skipped_when_nothing_was_created()
    {
        var api = new FakeRestoreApi(R(RestorePointApiStatus.FrequencyLimited));
        var policy = new RestorePointPolicy(api);
        policy.End(policy.Attempt(RestorePointRequirement.Attempt, "x"));
        Assert.Empty(api.Ended);
    }

    [Fact]
    public void Protection_disabled_attempt_needs_confirmation_with_enable_continue_cancel()
    {
        RestorePointOutcome o = RestorePointPolicy.Resolve(RestorePointRequirement.Attempt, R(RestorePointApiStatus.SystemProtectionDisabled));
        Assert.Equal(RestorePointOutcomeKind.NeedsUserConfirmation, o.Kind);
        Assert.Equal(RestorePointSkipReason.SystemProtectionDisabled, o.SkipReason);
        Assert.Equal(
            new[] { RestorePointChoice.EnableSystemProtection, RestorePointChoice.ContinueWithoutRestorePoint, RestorePointChoice.Cancel },
            o.Choices);
    }

    [Fact]
    public void Protection_disabled_mandatory_is_blocked_without_choices()
    {
        RestorePointOutcome o = RestorePointPolicy.Resolve(RestorePointRequirement.Mandatory, R(RestorePointApiStatus.SystemProtectionDisabled));
        Assert.Equal(RestorePointOutcomeKind.Blocked, o.Kind);
        Assert.Equal(RestorePointSkipReason.SystemProtectionDisabled, o.SkipReason);
        Assert.Empty(o.Choices);
    }

    [Fact]
    public void Frequency_limited_attempt_asks_reuse_continue_cancel()
    {
        RestorePointOutcome o = RestorePointPolicy.Resolve(RestorePointRequirement.Attempt, R(RestorePointApiStatus.FrequencyLimited));
        Assert.Equal(RestorePointOutcomeKind.NeedsUserConfirmation, o.Kind);
        Assert.Equal(RestorePointSkipReason.FrequencyLimited, o.SkipReason);
        Assert.Equal(
            new[] { RestorePointChoice.UseRecentRestorePoint, RestorePointChoice.ContinueWithoutRestorePoint, RestorePointChoice.Cancel },
            o.Choices);
    }

    [Fact]
    public void Frequency_limited_mandatory_has_no_continue_without_choice()
    {
        RestorePointOutcome o = RestorePointPolicy.Resolve(RestorePointRequirement.Mandatory, R(RestorePointApiStatus.FrequencyLimited));
        Assert.Equal(RestorePointOutcomeKind.NeedsUserConfirmation, o.Kind);
        Assert.DoesNotContain(RestorePointChoice.ContinueWithoutRestorePoint, o.Choices);
        Assert.Contains(RestorePointChoice.UseRecentRestorePoint, o.Choices);
    }

    [Theory]
    [InlineData(RestorePointRequirement.Attempt, RestorePointOutcomeKind.NeedsUserConfirmation)]
    [InlineData(RestorePointRequirement.Mandatory, RestorePointOutcomeKind.Blocked)]
    public void Api_failure_and_exception_follow_requirement(RestorePointRequirement req, RestorePointOutcomeKind expected)
    {
        Assert.Equal(expected, RestorePointPolicy.Resolve(req, R(RestorePointApiStatus.Failed)).Kind);

        var throwing = new FakeRestoreApi(R(RestorePointApiStatus.Created, 1), throws: true);
        RestorePointOutcome o = new RestorePointPolicy(throwing).Attempt(req, "x");
        Assert.Equal(expected, o.Kind);
        Assert.Equal(RestorePointSkipReason.Failed, o.SkipReason);
    }

    [Theory]
    [InlineData(false, false, RestorePointRequirement.None)]
    [InlineData(true, false, RestorePointRequirement.Attempt)]
    [InlineData(false, true, RestorePointRequirement.Mandatory)]
    [InlineData(true, true, RestorePointRequirement.Mandatory)]
    public void Classify_matches_policy_table(bool machineSetting, bool service, RestorePointRequirement expected)
        => Assert.Equal(expected, RestorePointPolicy.Classify(machineSetting, service));
}
