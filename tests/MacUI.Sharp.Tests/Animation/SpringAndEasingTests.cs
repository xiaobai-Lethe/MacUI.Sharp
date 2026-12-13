using MacUI.Sharp.Animation;
using Xunit;

namespace MacUI.Sharp.Tests.Animation;

public sealed class SpringAndEasingTests
{
    public static IEnumerable<object[]> SpringPresetData()
    {
        yield return new object[] { "Snappy", MacSprings.Snappy };
        yield return new object[] { "Smooth", MacSprings.Smooth };
        yield return new object[] { "Bouncy", MacSprings.Bouncy };
        yield return new object[] { "Gentle", MacSprings.Gentle };
    }

    [Theory]
    [MemberData(nameof(SpringPresetData))]
    public void SpringAnimation_AllPresets_ConvergeCleanlyToTarget(string presetName, SpringParameters preset)
    {
        var spring = new SpringAnimation(preset, initialValue: 0.0);
        Assert.True(spring.IsSettled);

        spring.SetTarget(100.0);
        Assert.False(spring.IsSettled);

        const double dt = 1.0 / 60.0;
        bool stillRunning = true;
        for (int frame = 0; frame < 600 && stillRunning; frame++)
        {
            stillRunning = spring.Step(dt);
            Assert.False(double.IsNaN(spring.Value), $"Spring '{presetName}' produced NaN.");
            Assert.False(double.IsInfinity(spring.Value), $"Spring '{presetName}' produced Infinity.");
        }

        Assert.False(stillRunning, $"Spring '{presetName}' did not settle within 10 seconds.");
        Assert.True(spring.IsSettled);
        Assert.Equal(100.0, spring.Value, precision: 3);
        Assert.Equal(0.0, spring.Velocity, precision: 3);
    }

    [Fact]
    public void SpringAnimation_BouncyPreset_ExhibitsUnderdampedOvershoot()
    {
        Assert.True(MacSprings.Bouncy.DampingRatio < 1.0);

        var spring = new SpringAnimation(MacSprings.Bouncy, initialValue: 0.0);
        spring.SetTarget(1.0);

        double maxValue = 0.0;
        for (int i = 0; i < 240; i++)
        {
            spring.Step(1.0 / 120.0);
            if (spring.Value > maxValue)
                maxValue = spring.Value;
        }

        Assert.True(maxValue > 1.02, $"Expected bouncy overshoot above 1.02, got {maxValue}");
        Assert.True(spring.IsSettled);
        Assert.Equal(1.0, spring.Value, precision: 3);
    }

    [Fact]
    public void SpringAnimation_HandlesLargeAndInvalidDeltaTimesWithoutDiverging()
    {
        var spring = new SpringAnimation(MacSprings.Snappy, initialValue: 0.0);
        spring.SetTarget(50.0);

        // Zero, negative, NaN, and Infinity dt should be ignored safely.
        Assert.True(spring.Step(0.0));
        Assert.True(spring.Step(-0.5));
        Assert.True(spring.Step(double.NaN));
        Assert.True(spring.Step(double.PositiveInfinity));
        Assert.Equal(0.0, spring.Value);

        // Huge frame hitch (e.g., 5 seconds or 100 seconds) must sub-step and converge safely.
        spring.Step(5.0);
        Assert.False(double.IsNaN(spring.Value));
        Assert.False(double.IsInfinity(spring.Value));
        Assert.True(spring.IsSettled);
        Assert.Equal(50.0, spring.Value, precision: 3);

        // SnapTo resets state immediately.
        spring.SnapTo(12.5);
        Assert.Equal(12.5, spring.Value);
        Assert.Equal(12.5, spring.Target);
        Assert.Equal(0.0, spring.Velocity);
        Assert.True(spring.IsSettled);
    }

    [Fact]
    public void SpringParameters_FromResponse_ProducesPositiveStiffnessAndExpectedDampingRatio()
    {
        SpringParameters p = SpringParameters.FromResponse(responseSeconds: 0.35, dampingRatio: 0.85, mass: 1.0);
        Assert.True(p.Stiffness > 0.0);
        Assert.True(p.Damping > 0.0);
        Assert.InRange(p.DampingRatio, 0.84, 0.86);
        Assert.True(p.NaturalFrequency > 0.0);
    }

    [Theory]
    [InlineData(MacEasingType.Linear)]
    [InlineData(MacEasingType.EaseOutCubic)]
    [InlineData(MacEasingType.EaseInOutCubic)]
    [InlineData(MacEasingType.AppleDefault)]
    [InlineData(MacEasingType.AntdEase)]
    [InlineData(MacEasingType.AntdBall)]
    [InlineData(MacEasingType.AntdResilience)]
    public void EasingCurves_BoundaryInvariants_ZeroMapsToZeroAndOneMapsToOne(MacEasingType easing)
    {
        Assert.InRange(EasingCurves.Evaluate(0.0, easing), -1e-6, 1e-6);
        Assert.InRange(EasingCurves.Evaluate(1.0, easing), 1.0 - 1e-6, 1.0 + 1e-6);

        // Out-of-range inputs are clamped cleanly.
        Assert.Equal(EasingCurves.Evaluate(0.0, easing), EasingCurves.Evaluate(-0.5, easing), precision: 6);
        Assert.Equal(EasingCurves.Evaluate(1.0, easing), EasingCurves.Evaluate(1.5, easing), precision: 6);
    }

    [Theory]
    [InlineData(MacEasingType.Linear)]
    [InlineData(MacEasingType.EaseOutCubic)]
    [InlineData(MacEasingType.EaseInOutCubic)]
    [InlineData(MacEasingType.AppleDefault)]
    [InlineData(MacEasingType.AntdEase)]
    [InlineData(MacEasingType.AntdBall)]
    public void EasingCurves_ReverseProgress_RoundTripsAcrossMonotonicCurves(MacEasingType easing)
    {
        double[] sampleTimes = { 0.0, 0.15, 0.35, 0.5, 0.72, 0.9, 1.0 };

        foreach (double t in sampleTimes)
        {
            double value = EasingCurves.Evaluate(t, easing);
            double recoveredT = EasingCurves.ReverseProgress(value, easing, isReverse: false);
            Assert.InRange(Math.Abs(recoveredT - t), 0.0, 0.002);
        }
    }

    [Fact]
    public void EasingCurves_AntdResilience_ReverseProgressRecoversRisingBranch()
    {
        // AntdResilience rises monotonically up to its apex at t = 0.8 (value = 1.0666...).
        double[] sampleTimes = { 0.1, 0.25, 0.5, 0.7 };
        foreach (double t in sampleTimes)
        {
            double value = EasingCurves.Evaluate(t, MacEasingType.AntdResilience);
            double recovered = EasingCurves.ReverseProgress(value, MacEasingType.AntdResilience, isReverse: false);
            Assert.InRange(Math.Abs(recovered - t), 0.0, 0.002);
        }
    }

    [Fact]
    public void EasingCurves_CubicBezier_MatchesAppleDefaultAndEndpoints()
    {
        Assert.Equal(0.0, EasingCurves.CubicBezier(0.0, 0.25, 0.1, 0.25, 1.0), precision: 6);
        Assert.Equal(1.0, EasingCurves.CubicBezier(1.0, 0.25, 0.1, 0.25, 1.0), precision: 6);

        double mid = EasingCurves.CubicBezier(0.5, 0.25, 0.1, 0.25, 1.0);
        Assert.True(mid > 0.7 && mid < 0.9, $"Apple ease curve at t=0.5 should be ~0.802, got {mid}");
        Assert.Equal(mid, EasingCurves.Evaluate(0.5, MacEasingType.AppleDefault), precision: 6);
    }

    [Fact]
    public void AnimationClock_TicksRegisteredCallbacksAndStopsOnceCompleted()
    {
        var clock = new AnimationClock();
        Assert.False(clock.HasActiveAnimations);
        Assert.Equal(0, clock.ActiveCount);
        Assert.False(clock.Tick(0.016));

        int ticks = 0;
        var spring = new SpringAnimation(MacSprings.Snappy, initialValue: 0.0);
        spring.SetTarget(1.0);

        clock.Register(dt =>
        {
            ticks++;
            return spring.Step(dt);
        });

        Assert.True(clock.HasActiveAnimations);
        Assert.Equal(1, clock.ActiveCount);

        for (int i = 0; i < 300 && clock.HasActiveAnimations; i++)
        {
            Assert.True(clock.Tick(1.0 / 60.0));
        }

        Assert.False(clock.HasActiveAnimations);
        Assert.Equal(0, clock.ActiveCount);
        Assert.True(ticks > 1);
        Assert.True(spring.IsSettled);

        // Subsequent ticks should do nothing and return false.
        int countAfterDone = ticks;
        Assert.False(clock.Tick(1.0 / 60.0));
        Assert.Equal(countAfterDone, ticks);
    }

    [Fact]
    public void AnimationClock_SupportsEarlyDisposalAndClear()
    {
        var clock = new AnimationClock();
        int countA = 0;
        int countB = 0;

        IDisposable handleA = clock.Register(_ =>
        {
            countA++;
            return true;
        });

        clock.Register(_ =>
        {
            countB++;
            return true;
        });

        Assert.Equal(2, clock.ActiveCount);
        Assert.True(clock.Tick(0.016));
        Assert.Equal(1, countA);
        Assert.Equal(1, countB);

        handleA.Dispose();
        Assert.Equal(1, clock.ActiveCount);
        Assert.True(clock.Tick(0.016));
        Assert.Equal(1, countA);
        Assert.Equal(2, countB);

        clock.Clear();
        Assert.False(clock.HasActiveAnimations);
        Assert.False(clock.Tick(0.016));
        Assert.Equal(2, countB);
    }
}
