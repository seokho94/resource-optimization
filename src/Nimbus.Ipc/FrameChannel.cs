using System.Buffers.Binary;
using Nimbus.Core.Contracts;

namespace Nimbus.Ipc;

/// <summary>프레임 안의 메시지 종류(길이 다음 1바이트).</summary>
public enum IpcMessageKind : byte
{
    Hello = 1,
    HelloAck = 2,
    Request = 3,
    Progress = 4,
    Response = 5,
}

public readonly record struct IpcFrame(IpcMessageKind Kind, byte[] Body);

/// <summary>
/// 길이 접두 프레이밍. 프레임 = [Int32 LE: 이후 바이트 수][종류 1바이트][UTF-8 JSON].
/// 본문이 <see cref="IpcLimits.MaxMessageBytes"/>를 넘으면 본문을 읽기 전에 거부한다.
/// </summary>
public sealed class FrameChannel(Stream stream) : IDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public async Task WriteAsync(IpcMessageKind kind, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        if (body.Length > IpcLimits.MaxMessageBytes)
            throw new IpcException(IpcFailure.ProtocolViolation, "메시지가 최대 크기를 초과했습니다.", IpcErrorCode.MessageTooLarge);

        byte[] frame = new byte[5 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length + 1);
        frame[4] = (byte)kind;
        body.CopyTo(frame.AsMemory(5));

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(frame, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw new IpcException(IpcFailure.Disconnected, "연결이 끊어졌습니다: " + ex.Message);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>프레임 하나를 읽는다. 프레임 경계에서 연결이 닫히면 null. 시간 초과는 <see cref="IpcFailure.Timeout"/>.</summary>
    public async Task<IpcFrame?> ReadAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            byte[] header = new byte[4];
            int got = await ReadFullAsync(header, cts.Token).ConfigureAwait(false);
            if (got == 0)
                return null;
            if (got < header.Length)
                throw new IpcException(IpcFailure.ProtocolViolation, "프레임 헤더가 잘렸습니다.", IpcErrorCode.InvalidRequest);

            int length = BinaryPrimitives.ReadInt32LittleEndian(header);
            if (length < 1)
                throw new IpcException(IpcFailure.ProtocolViolation, "프레임 길이가 잘못되었습니다.", IpcErrorCode.InvalidRequest);
            if (length - 1 > IpcLimits.MaxMessageBytes)
                throw new IpcException(IpcFailure.ProtocolViolation, "메시지가 최대 크기를 초과했습니다.", IpcErrorCode.MessageTooLarge);

            byte[] payload = new byte[length];
            if (await ReadFullAsync(payload, cts.Token).ConfigureAwait(false) < length)
                throw new IpcException(IpcFailure.ProtocolViolation, "프레임 본문이 잘렸습니다.", IpcErrorCode.InvalidRequest);

            var kind = (IpcMessageKind)payload[0];
            if (kind is < IpcMessageKind.Hello or > IpcMessageKind.Response)
                throw new IpcException(IpcFailure.ProtocolViolation, "알 수 없는 메시지 종류입니다.", IpcErrorCode.InvalidRequest);

            return new IpcFrame(kind, payload[1..]);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IpcException(IpcFailure.Timeout, "읽기 시간이 초과되었습니다.");
        }
        catch (IOException ex)
        {
            throw new IpcException(IpcFailure.Disconnected, "연결이 끊어졌습니다: " + ex.Message);
        }
    }

    private async Task<int> ReadFullAsync(byte[] buffer, CancellationToken ct)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(total), ct).ConfigureAwait(false);
            if (n == 0)
                break;
            total += n;
        }

        return total;
    }

    public void Dispose() => _writeLock.Dispose();
}
