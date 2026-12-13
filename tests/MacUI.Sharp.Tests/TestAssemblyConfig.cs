using Xunit;

// Several test suites exercise process-global UI singletons (MacLocalization.Current,
// MacTextMetrics.CustomMeasurer, MacTrayIcon.PlatformBackendFactory). Running tests
// sequentially within each TFM process guarantees deterministic, flake-free execution
// while dotnet test still executes all 5 target frameworks in parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
