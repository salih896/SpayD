using GameCore.Game;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Tests;

public class DeterminismTests
{
    private readonly ITestOutputHelper output;
    public DeterminismTests(ITestOutputHelper output) { this.output = output; }

    /// <summary>Unity tarafındaki GameTests.Determinism_SameAsServer ile aynı sayı: istemci ve sunucu aynı savaşı oynar.</summary>
    public const long Expected = -4841908669206981746; // #148 hedef gücü zorluk başına

    [Fact]
    public void Probe_MatchesUnity()
    {
        long v = DeterminismProbe.Run();
        output.WriteLine("probe=" + v);
        Assert.Equal(Expected, v);
    }
}
