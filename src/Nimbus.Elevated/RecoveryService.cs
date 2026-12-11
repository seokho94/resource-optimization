using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Recovery;
using Nimbus.Engine.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;

namespace Nimbus.Elevated;

/// <summary>중단된 세션을 찾아 복구 플래그를 세우고 항목별 제안을 만든다(ProcessRecoveryFlags, NFR-R5).</summary>
public interface IRecoveryService
{
    Task<IpcResponse> ProcessAsync(ModuleRegistry registry, CancellationToken ct);
}

/// <summary>
/// 시스템 범위 이력 저장소의 저널을 분석한다. 읽기와 플래그 기록만 하며 값을 되돌리지 않는다(자동 롤백 금지).
/// 되돌릴 것이 없는 세션(모든 항목이 적용 전)은 저널을 닫고 플래그를 지운다.
/// </summary>
public sealed class HistoryRecoveryService(HistoryStore store, Func<string, MutationContext> contextFactory) : IRecoveryService
{
    public async Task<IpcResponse> ProcessAsync(ModuleRegistry registry, CancellationToken ct)
    {
        ScanContext ctx = contextFactory("recovery");

        // 저널에는 모듈 ID가 없으므로 이 호스트의 모듈을 차례로 물어 처음으로 읽히는 값을 쓴다.
        async Task<StateSnapshot?> Read(TargetRef target, CancellationToken token)
        {
            foreach (ModuleRegistration registration in registry.Modules)
            {
                StateSnapshot? state = await registration.Create().ReadStateAsync(target, ctx, token).ConfigureAwait(false);
                if (state is not null)
                    return state;
            }

            return null;
        }

        IReadOnlyList<InterruptedSession> found = await InterruptedSessionDetector.DetectAsync(store, Read, ct).ConfigureAwait(false);

        var sessions = new List<RecoverySessionInfo>();
        foreach (InterruptedSession session in found)
        {
            if (session.Items.All(i => i.Status == InterruptedItemStatus.NotApplied))
            {
                CloseJournal(session.SessionId);
                store.ClearRecoveryFlag(session.SessionId);
            }

            sessions.Add(new RecoverySessionInfo
            {
                SessionId = session.SessionId,
                Items = [.. session.Items.Select(i => new RecoveryItemInfo
                {
                    ItemId = i.ItemId,
                    Status = i.Status.ToString(),
                    Suggestion = i.Suggestion.ToString(),
                })],
            });
        }

        return new IpcResponse
        {
            Seq = 0,
            Ok = true,
            Payload = JsonSerializer.SerializeToElement(new ProcessRecoveryResultPayload { Sessions = sessions }, NimbusJsonContext.Default.ProcessRecoveryResultPayload),
        };
    }

    private void CloseJournal(string sessionId)
    {
        long last = store.ReadJournal(sessionId).Records.Select(r => r.Seq).DefaultIfEmpty(0).Max();
        store.AppendJournal(sessionId, new JournalRecord { Seq = last + 1, Time = DateTimeOffset.UtcNow, Event = JournalEvent.SessionEnded });
    }
}
