using GameCore.Game;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Tests;

public class DeterminismTests
{
    private readonly ITestOutputHelper output;
    public DeterminismTests(ITestOutputHelper output) { this.output = output; }

    /// <summary>Unity tarafındaki GameTests.Determinism_SameAsServer ile aynı sayı: istemci ve sunucu aynı savaşı oynar.</summary>
    public const long Expected = -3449857159022255114; // 13.12.2026 denge: askerler, kuleler, duvar, köy kalibrasyonu (Unity GameTests ile aynı)

    [Fact]
    public void Probe_MatchesUnity()
    {
        long v = DeterminismProbe.Run();
        output.WriteLine("probe=" + v);
        Assert.Equal(Expected, v);
    }
}
