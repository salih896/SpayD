using GameCore.Game;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Tests;

public class DeterminismTests
{
    private readonly ITestOutputHelper output;
    public DeterminismTests(ITestOutputHelper output) { this.output = output; }

    /// <summary>Unity tarafındaki GameTests.Determinism_SameAsServer ile aynı sayı: istemci ve sunucu aynı savaşı oynar.</summary>
    public const long Expected = -7356176642900404125; // 12.12.2026 denge: koçbaşı, tuzak, element, kalibrasyon, Sv3-4 ilk gün (Unity GameTests ile aynı)

    [Fact]
    public void Probe_MatchesUnity()
    {
        long v = DeterminismProbe.Run();
        output.WriteLine("probe=" + v);
        Assert.Equal(Expected, v);
    }
}
