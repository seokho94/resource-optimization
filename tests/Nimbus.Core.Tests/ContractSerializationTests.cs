using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Xunit;

namespace Nimbus.Core.Tests;

public class ContractSerializationTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 9, 10, 21, 33, 512, TimeSpan.FromHours(9));

    private static void AssertRoundTrip<T>(T value, JsonTypeInfo<T> info)
    {
        var json = JsonSerializer.Serialize(value, info);
        var back = JsonSerializer.Deserialize(json, info);
        Assert.NotNull(back);
        Assert.Equal(json, JsonSerializer.Serialize(back, info));
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void Handshake_RoundTrips()
    {
        var c = NimbusJsonContext.Default;
        AssertRoundTrip(new IpcHello { ProtocolVersion = 1, Token = "tok" }, c.IpcHello);
        AssertRoundTrip(
            new IpcHelloAck { ProtocolVersion = 1, ServerNonce = "n", AllowedCommands = [IpcCommand.ApplyBatch, IpcCommand.QueryElevatedInfo] },
            c.IpcHelloAck);
    }

    [Fact]
    public void RequestResponse_RoundTrips()
    {
        var c = NimbusJsonContext.Default;
        AssertRoundTrip(new IpcRequest { Seq = 1, SessionToken = "t", Command = IpcCommand.CleanWer }, c.IpcRequest);
        AssertRoundTrip(
            new IpcRequest { Seq = 2, SessionToken = "t", Command = IpcCommand.SetTaskEnabled, Payload = Json("""{"a":1}""") },
            c.IpcRequest);
        AssertRoundTrip(new IpcProgress { Seq = 2, Percent = 40, Message = "진행" }, c.IpcProgress);
        AssertRoundTrip(new IpcResponse { Seq = 2, Ok = true }, c.IpcResponse);
        AssertRoundTrip(
            new IpcResponse { Seq = 3, Ok = false, ErrorCode = IpcErrorCode.PolicyViolation, ErrorMessage = "거부" },
            c.IpcResponse);
    }

    [Fact]
    public void Payloads_RoundTrip()
    {
        var c = NimbusJsonContext.Default;
        AssertRoundTrip(
            new ApplyBatchPayload
            {
                SessionId = "01JF3K8Z7Q9V2N4X6B8C0D1E2F-m",
                Items = [new BatchItem { ModuleId = "F-06", Operation = "SetStartupApproved", TargetId = "t1", Params = new Dictionary<string, string> { ["enabled"] = "false" } }],
            },
            c.ApplyBatchPayload);
        AssertRoundTrip(new RollbackItemsPayload { SessionId = "s", ItemIds = ["i-0001", "i-0002"] }, c.RollbackItemsPayload);
    }

    [Fact]
    public void RequestPayload_CanCarryTypedPayload()
    {
        var payload = new RollbackItemsPayload { SessionId = "s", ItemIds = ["i-1"] };
        var request = new IpcRequest
        {
            Seq = 1,
            SessionToken = "t",
            Command = IpcCommand.RollbackItems,
            Payload = Json(JsonSerializer.Serialize(payload, NimbusJsonContext.Default.RollbackItemsPayload)),
        };
        var json = JsonSerializer.Serialize(request, NimbusJsonContext.Default.IpcRequest);
        var back = JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest)!;
        var typed = JsonSerializer.Deserialize(back.Payload!.Value.GetRawText(), NimbusJsonContext.Default.RollbackItemsPayload)!;
        Assert.Equal(["i-1"], typed.ItemIds);
    }

    [Fact]
    public void EveryCommand_RoundTripsByName()
    {
        foreach (var command in Enum.GetValues<IpcCommand>())
        {
            var json = $$"""{"seq":1,"sessionToken":"t","command":"{{command}}"}""";
            var request = JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest);
            Assert.Equal(command, request!.Command);
        }
    }

    [Theory]
    [InlineData("FormatDisk")]
    [InlineData("applybatchx")]
    [InlineData("")]
    public void UnknownCommandString_IsRejected(string command)
    {
        var json = $$"""{"seq":1,"sessionToken":"t","command":"{{command}}"}""";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest));
    }

    [Fact]
    public void NumericCommand_IsRejected()
    {
        var json = """{"seq":1,"sessionToken":"t","command":0}""";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest));
    }

    [Fact]
    public void UnknownField_IsRejected()
    {
        var json = """{"seq":1,"sessionToken":"t","command":"CleanWer","path":"C:\\Windows"}""";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest));
    }

    [Fact]
    public void MissingRequiredField_IsRejected()
    {
        var json = """{"seq":1,"command":"CleanWer"}""";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize(json, NimbusJsonContext.Default.IpcRequest));
    }

    [Fact]
    public void Whitelist_ContainsExactlyTheDesignedCommands()
    {
        string[] expected =
        [
            "CreateRestorePoint", "EndRestorePoint", "ApplyBatch", "RollbackItems", "CleanSystemTemp", "CleanWer",
            "CleanUpdateDownload", "CleanDeliveryOptimization", "StartComponentCleanup", "SetStartupApprovedMachine",
            "SetTaskEnabled", "RunDefragOptimize", "SetScheduledDefragEnabled", "RestoreRiskySetting",
            "RegisterScheduledCleanup", "ProcessRecoveryFlags", "QueryElevatedInfo", "InstallDefinitions",
        ];
        Assert.Equal(expected.Order(), Enum.GetNames<IpcCommand>().Order());
    }

    [Fact]
    public void JournalRecord_RoundTrips_AndUsesShortNames()
    {
        var record = new JournalRecord
        {
            Seq = 2,
            Time = T0,
            Event = JournalEvent.Prepared,
            ItemId = "i-0003",
            Before = new StateSnapshot { Exists = true, Kind = "REG_BINARY", Data = "AgAAAAAAAAAAAAAA" },
        };
        AssertRoundTrip(record, NimbusJsonContext.Default.JournalRecord);
        var json = JsonSerializer.Serialize(record, NimbusJsonContext.Default.JournalRecord);
        Assert.Contains("\"ev\":\"prepared\"", json);
        Assert.Contains("\"t\":\"2026-12-09T10:21:33.512+09:00\"", json);
    }

    [Fact]
    public void SessionRecord_RoundTrips()
    {
        AssertRoundTrip(SampleSession(), NimbusJsonContext.Default.SessionRecord);
    }

    [Fact]
    public void UnsupportedSchemaVersion_IsRejected()
    {
        var json = JsonSerializer.Serialize(SampleSession() with { SchemaVersion = 99 }, NimbusJsonContext.Default.SessionRecord);
        Assert.Throws<NotSupportedException>(() => HistoryJson.ReadSession(json));
    }

    internal static SessionRecord SampleSession() => new()
    {
        SchemaVersion = HistorySchema.CurrentVersion,
        SessionId = "01JF3K8Z7Q9V2N4X6B8C0D1E2F",
        Scope = SessionScope.User,
        LinkedSessionId = "01JF3K8Z7Q9V2N4X6B8C0D1E2F-m",
        Trigger = SessionTrigger.Manual,
        Kind = SessionKind.Apply,
        StartedAt = T0,
        EndedAt = T0.AddSeconds(8),
        AppVersion = "1.0.0",
        OsBuild = "26200.1234",
        OsEdition = "Professional",
        PlanHash = "sha256:9f2c",
        FreeSpace = new FreeSpaceInfo { Volume = "C:", BeforeBytes = 51234567890, AfterBytes = 54321098765 },
        Result = new SessionResult { Succeeded = 12, Skipped = 1, Failed = 0, NeedsAttention = 0 },
        Items =
        [
            new ItemRecord
            {
                ItemId = "i-0003",
                ModuleId = "F-06",
                Operation = "SetStartupApproved",
                Target = new TargetRef
                {
                    Type = TargetType.RegistryValue,
                    Hive = "HKCU",
                    View = "64",
                    Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
                    ValueName = "ExampleUpdater",
                },
                DisplayName = "Example Updater",
                Risk = RiskLevel.Low,
                RollbackKind = RollbackKind.Full,
                RequiredPrivilege = RequiredPrivilege.User,
                Before = new StateSnapshot { Exists = true, Kind = "REG_BINARY", Data = "AgAAAAAAAAAAAAAA" },
                After = new StateSnapshot { Exists = true, Kind = "REG_BINARY", Data = "AwAAAP7k3m1f1NsB" },
                State = ItemState.Verified,
                AppliedAt = T0.AddSeconds(4),
            },
        ],
    };
}
