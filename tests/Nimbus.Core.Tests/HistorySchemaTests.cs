using System.Text.Json;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Xunit;

namespace Nimbus.Core.Tests;

public class HistorySchemaTests
{
    private static MiniJsonSchema Schema() =>
        MiniJsonSchema.Load(Path.Combine(AppContext.BaseDirectory, "schemas", "history.schema.json"));

    /// <summary>architecture.md 5.3.1의 예시 세션 파일.</summary>
    private const string DocSample = """
    {
      "schemaVersion": 1,
      "sessionId": "01JF3K8Z7Q9V2N4X6B8C0D1E2F",
      "scope": "user",
      "linkedSessionId": "01JF3K8Z7Q9V2N4X6B8C0D1E2F-m",
      "trigger": "manual",
      "kind": "apply",
      "rollbackOf": null,
      "startedAt": "2026-12-09T10:21:33.512+09:00",
      "endedAt": "2026-12-09T10:21:41.090+09:00",
      "appVersion": "1.0.0",
      "osBuild": "26200.1234",
      "osEdition": "Professional",
      "isManagedPc": false,
      "planHash": "sha256:9f2c",
      "restorePoint": null,
      "freeSpace": { "volume": "C:", "beforeBytes": 51234567890, "afterBytes": 54321098765 },
      "result": { "succeeded": 12, "skipped": 1, "failed": 0, "needsAttention": 0 },
      "items": [
        {
          "itemId": "i-0003",
          "moduleId": "F-06",
          "operation": "SetStartupApproved",
          "target": {
            "type": "registryValue",
            "hive": "HKCU",
            "view": "64",
            "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run",
            "valueName": "ExampleUpdater"
          },
          "displayName": "Example Updater",
          "risk": "low",
          "rollbackKind": "full",
          "requiredPrivilege": "user",
          "before": { "exists": true, "kind": "REG_BINARY", "data": "AgAAAAAAAAAAAAAA" },
          "after": { "exists": true, "kind": "REG_BINARY", "data": "AwAAAP7k3m1f1NsB" },
          "state": "verified",
          "error": null,
          "appliedAt": "2026-12-09T10:21:38.004+09:00"
        }
      ]
    }
    """;

    [Fact]
    public void DocumentSample_PassesSchema_AndDeserializes()
    {
        Assert.Empty(Schema().Validate(DocSample));
        var session = HistoryJson.ReadSession(DocSample);
        Assert.Equal(ItemState.Verified, session.Items[0].State);
    }

    [Fact]
    public void SerializedSession_PassesSchema()
    {
        var json = JsonSerializer.Serialize(ContractSerializationTests.SampleSession(), NimbusJsonContext.Default.SessionRecord);
        Assert.Empty(Schema().Validate(json));
    }

    [Fact]
    public void SerializedSession_WithMachineScopeAndRestorePoint_PassesSchema()
    {
        var session = ContractSerializationTests.SampleSession() with
        {
            Scope = SessionScope.Machine,
            Trigger = SessionTrigger.OneClick,
            EndedAt = null,
            RestorePoint = new RestorePointInfo { SequenceNumber = 42, Status = RestorePointStatus.Created },
        };
        var json = JsonSerializer.Serialize(session, NimbusJsonContext.Default.SessionRecord);
        Assert.Empty(Schema().Validate(json));
    }

    [Theory]
    [InlineData("\"scope\": \"user\"", "\"scope\": \"everyone\"")]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 2")]
    [InlineData("\"state\": \"verified\"", "\"state\": \"bogus\"")]
    [InlineData("\"isManagedPc\": false,", "\"isManagedPc\": false, \"extra\": 1,")]
    [InlineData("\"sessionId\": \"01JF3K8Z7Q9V2N4X6B8C0D1E2F\",", "")]
    public void InvalidSession_FailsSchema(string find, string replace)
    {
        var broken = DocSample.Replace(find, replace, StringComparison.Ordinal);
        Assert.NotEqual(DocSample, broken);
        Assert.NotEmpty(Schema().Validate(broken));
    }
}
