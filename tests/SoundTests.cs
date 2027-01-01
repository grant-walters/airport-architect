using AirportGame;
using Xunit;

namespace AirportSim.Tests;

/// <summary>What can be checked about a sound without hearing it.</summary>
public class SoundTests
{
    public static TheoryData<Noise> Every => [.. Enum.GetValues<Noise>()];

    [Theory, MemberData(nameof(Every))]
    public void EverySoundIsCleanAndDoesNotClick(Noise n)
    {
        var c = SoundMaker.Make(n); int step = c.Stereo ? 2 : 1; var d = c.Data;
        Assert.All(d, v => Assert.True(float.IsFinite(v) && MathF.Abs(v) < 1, $"{n} is too loud or broken"));
        Assert.True(d.Max(MathF.Abs) > 0.2f, $"{n} is nearly silent");
        if (!c.Loop) { Assert.True(MathF.Abs(d[0]) < 0.02f && MathF.Abs(d[^1]) < 0.02f, $"{n} would click"); return; }
        // From the end of a loop back to its start is no bigger a step than those inside it.
        float most = 0; for (int i = step; i < d.Length; i++) most = MathF.Max(most, MathF.Abs(d[i] - d[i - step]));
        for (int side = 0; side < step; side++) Assert.True(MathF.Abs(d[side] - d[d.Length - step + side]) <= most, $"{n} has a seam");
    }

    [Fact]
    public void TheSameSoundComesOutEveryTime() => Assert.Equal(SoundMaker.Make(Noise.PropIdle).Data, SoundMaker.Make(Noise.PropIdle).Data);
}
