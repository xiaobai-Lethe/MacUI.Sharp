using System.Diagnostics;
using System.Globalization;
using BenchmarkDotNet.Running;

namespace MacUI.Sharp.Benchmarks;

public static class Program
{
    private static readonly Type[] BenchmarkTypes =
    {
        typeof(TextLayoutBenchmarks),
        typeof(LiquidGlassAndVectorBenchmarks),
        typeof(DataGridAndAnimationBenchmarks),
        typeof(HeadlessAndWorkspaceBenchmarks)
    };

    public static int Main(string[] args)
    {
        if (HasFlag(args, "--smoke"))
        {
            return RunSmokeSuite();
        }

        _ = BenchmarkSwitcher.FromTypes(BenchmarkTypes).Run(args);
        return 0;
    }

    private static bool HasFlag(string[]? args, string flag)
    {
        if (args is null)
        {
            return false;
        }

        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int RunSmokeSuite()
    {
        Console.WriteLine("MacUI.Sharp BenchmarkDotNet Smoke Verification");

        Stopwatch totalStopwatch = Stopwatch.StartNew();

        try
        {
            var textLayout = new TextLayoutBenchmarks();
            RunSuite(
                nameof(TextLayoutBenchmarks),
                textLayout.Setup,
                textLayout.RunSmokeVerification,
                textLayout.Cleanup);

            var liquidGlassAndVector = new LiquidGlassAndVectorBenchmarks();
            RunSuite(
                nameof(LiquidGlassAndVectorBenchmarks),
                liquidGlassAndVector.Setup,
                liquidGlassAndVector.RunSmokeVerification,
                liquidGlassAndVector.Cleanup);

            var dataGridAndAnimation = new DataGridAndAnimationBenchmarks();
            RunSuite(
                nameof(DataGridAndAnimationBenchmarks),
                dataGridAndAnimation.Setup,
                dataGridAndAnimation.RunSmokeVerification,
                dataGridAndAnimation.Cleanup);

            var headlessAndWorkspace = new HeadlessAndWorkspaceBenchmarks();
            RunSuite(
                nameof(HeadlessAndWorkspaceBenchmarks),
                headlessAndWorkspace.Setup,
                headlessAndWorkspace.RunSmokeVerification,
                headlessAndWorkspace.Cleanup);

            totalStopwatch.Stop();
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"BENCHMARK_SMOKE_OK suites=4 elapsedMs={totalStopwatch.Elapsed.TotalMilliseconds:F2}"));
            return 0;
        }
        catch (Exception ex)
        {
            totalStopwatch.Stop();
            Console.Error.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"BENCHMARK_SMOKE_FAIL elapsedMs={totalStopwatch.Elapsed.TotalMilliseconds:F2} {ex.GetType().Name}: {ex.Message}"));
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void RunSuite(
        string suiteName,
        Action setup,
        Func<string> runSmokeVerification,
        Action cleanup)
    {
        bool initialized = false;
        string? summary;
        Stopwatch suiteStopwatch = Stopwatch.StartNew();
        Stopwatch verifyStopwatch;

        try
        {
            setup();
            initialized = true;

            verifyStopwatch = Stopwatch.StartNew();
            summary = runSmokeVerification();
            verifyStopwatch.Stop();
        }
        finally
        {
            if (initialized)
            {
                cleanup();
            }
        }

        suiteStopwatch.Stop();

        if (string.IsNullOrWhiteSpace(summary))
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"[PASS] {suiteName} (verify={verifyStopwatch.Elapsed.TotalMilliseconds:F2} ms, total={suiteStopwatch.Elapsed.TotalMilliseconds:F2} ms)"));
        }
        else
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"[PASS] {suiteName} (verify={verifyStopwatch.Elapsed.TotalMilliseconds:F2} ms, total={suiteStopwatch.Elapsed.TotalMilliseconds:F2} ms) | {summary.Trim()}"));
        }
    }
}
