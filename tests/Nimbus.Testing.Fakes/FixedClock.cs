using Nimbus.Engine.Abstractions;

namespace Nimbus.Testing.Fakes;

/// <summary>고정 시계. <see cref="Advance"/>로만 흐른다.</summary>
public sealed class FixedClock(DateTimeOffset now) : IClock
{
    public static readonly DateTimeOffset DefaultNow = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    public FixedClock() : this(DefaultNow) { }

    public DateTimeOffset UtcNow { get; set; } = now;

    public void Advance(TimeSpan by) => UtcNow += by;
}
