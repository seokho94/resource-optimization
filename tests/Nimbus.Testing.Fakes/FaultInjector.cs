namespace Nimbus.Testing.Fakes;

/// <summary>주입된 장애. IOException 계열이라 모듈의 파일 오류 처리 경로를 그대로 탄다.</summary>
public sealed class InjectedFaultException(int writeNumber)
    : IOException($"주입된 쓰기 실패: {writeNumber}번째 쓰기")
{
    public int WriteNumber { get; } = writeNumber;
}

/// <summary>
/// 장애 주입 훅. 페이크 파일 시스템·레지스트리가 쓰기 직전에 <see cref="BeforeWrite"/>를 호출한다.
/// 한 인스턴스를 여러 페이크가 공유하면 쓰기 횟수를 전체 기준으로 센다.
/// </summary>
public sealed class FaultInjector
{
    private readonly HashSet<int> _failOn = [];
    private int _writes;

    /// <summary>지금까지 시도한 쓰기 횟수(실패한 시도 포함).</summary>
    public int WriteCount => _writes;

    /// <summary>누적 기준 n번째(1부터) 쓰기를 한 번 실패시킨다.</summary>
    public FaultInjector FailNthWrite(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        _failOn.Add(n);
        return this;
    }

    /// <summary>true이면 이후 모든 쓰기를 실패시킨다.</summary>
    public bool FailAllWrites { get; set; }

    /// <summary>true이면 이후 모든 쓰기가 접근 거부(UnauthorizedAccessException)로 실패한다(Tamper Protection 등).</summary>
    public bool DenyAccess { get; set; }

    public void Reset()
    {
        _writes = 0;
        _failOn.Clear();
        FailAllWrites = false;
        DenyAccess = false;
    }

    internal void BeforeWrite()
    {
        var n = ++_writes;
        if (DenyAccess) throw new UnauthorizedAccessException("주입된 접근 거부");
        if (FailAllWrites || _failOn.Contains(n)) throw new InjectedFaultException(n);
    }
}
