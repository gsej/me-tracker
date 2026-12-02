using Api.Integrations.Withings;
using AwesomeAssertions;

namespace Tests.Integrations.Withings;

public class WithingsStateStoreTests
{
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero));
    private readonly WithingsStateStore _store;

    public WithingsStateStoreTests()
    {
        _store = new WithingsStateStore(_time);
    }

    [Fact]
    public void Take_ReturnsTheUserWhoCreatedTheState()
    {
        var state = _store.Create("alice");

        _store.Take(state).Should().Be("alice");
    }

    [Fact]
    public void Take_WorksOnlyOnce()
    {
        var state = _store.Create("alice");
        _store.Take(state);

        _store.Take(state).Should().BeNull();
    }

    [Fact]
    public void Take_AfterTheStateExpires_ReturnsNull()
    {
        var state = _store.Create("alice");
        _time.Now += WithingsStateStore.Lifetime;

        _store.Take(state).Should().BeNull();
    }

    [Fact]
    public void Take_ForAnUnknownState_ReturnsNull()
    {
        _store.Take("not-a-state").Should().BeNull();
    }

    [Fact]
    public void Create_GivesEachCallADifferentState()
    {
        _store.Create("alice").Should().NotBe(_store.Create("alice"));
    }
}
