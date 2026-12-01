using Xunit;

// WPF caches BAML metadata process-wide. Concurrent STA test windows can race
// during first load and also share native window/focus state. Serialize UI tests;
// the separate Core test assembly remains parallel.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
