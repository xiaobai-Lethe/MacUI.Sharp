using System.Diagnostics;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.Integration;

public sealed class PerformanceAndVirtualizationBudgetTests
{
    private sealed class BenchmarkRow
    {
        public BenchmarkRow(int id, string name, string region, double score)
        {
            Id = id;
            Name = name;
            Region = region;
            Score = score;
        }

        public int Id { get; }
        public string Name { get; }
        public string Region { get; }
        public double Score { get; }
    }

    // -------------------------------------------------------------------------
    // 1. 100,000-Row MacDataGrid Render Budget Across 10 Scroll Positions
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_100000Rows_TenScrollPositions_RendersWithinBudgetWithStrictOVisibleRowCount()
    {
        // Warm up JIT past Tier-1 promotion (>= 35 calls) on a small 8-row grid so cold compilation noise
        // doesn't pollute render budget measurement on shared CI VMs.
        {
            var warmup = CreateDataGrid(8);
            var warmCanvas = new RecordingCanvas();
            for (int w = 0; w < 35; w++)
            {
                warmup.Measure(new MacSize(720f, 440f));
                warmup.Arrange(new MacRect(0f, 0f, 720f, 440f));
                warmup.ScrollToRow(w % 8);
                warmCanvas.Reset();
                warmup.Render(warmCanvas);
            }
            Assert.Equal(0, warmCanvas.SaveDepth);
        }

        const int totalRows = 100_000;
        const long maxElapsedMs = 2500;
        MacDataGrid grid = CreateDataGrid(totalRows);
        Assert.Equal(totalRows, grid.Items.Count);
        Assert.Equal(totalRows, grid.ViewItems.Count);

        // Strict virtualization invariant: visual tree must stay O(1) (no 100,000 materialized row elements).
        Assert.True(
            grid.Children.Count <= 4,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected O(1) child count in virtualized MacDataGrid, got {0}.",
                grid.Children.Count));

        int[] scrollPositions =
        {
            0,
            10_000,
            20_000,
            30_000,
            40_000,
            50_000,
            60_000,
            70_000,
            80_000,
            99_999
        };

        var sw = Stopwatch.StartNew();

        for (int i = 0; i < scrollPositions.Length; i++)
        {
            int targetRow = scrollPositions[i];

            grid.Measure(new MacSize(720f, 440f));
            grid.Arrange(new MacRect(0f, 0f, 720f, 440f));
            grid.ScrollToRow(targetRow);

            var canvas = new RecordingCanvas();
            grid.Render(canvas);

            Assert.Equal(0, canvas.SaveDepth);
            Assert.True(
                grid.LastRenderedRowCount > 0 && grid.LastRenderedRowCount < 45,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Expected LastRenderedRowCount in (0, 45) at row {0}, actual {1}.",
                    targetRow,
                    grid.LastRenderedRowCount));
            Assert.True(
                canvas.Records.Count < 1000,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Expected O(visible) draw command count (< 1000) at row {0}, actual {1}.",
                    targetRow,
                    canvas.Records.Count));

            string expectedRowText = "Row-" + targetRow.ToString(CultureInfo.InvariantCulture);
            Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == expectedRowText);
        }

        sw.Stop();

        Assert.True(
            sw.ElapsedMilliseconds < maxElapsedMs,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected 100,000-row MacDataGrid across 10 scroll positions < {0}ms, actual {1}ms.",
                maxElapsedMs,
                sw.ElapsedMilliseconds));
    }

    private static MacDataGrid CreateDataGrid(int rowCount)
    {
        var items = new object[rowCount];
        string[] regions = { "Americas", "EMEA", "APAC", "Japan" };
        for (int i = 0; i < rowCount; i++)
        {
            items[i] = new BenchmarkRow(
                i,
                "Row-" + i.ToString(CultureInfo.InvariantCulture),
                regions[i & 3],
                (i % 1000) * 0.5);
        }

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f,
            AlternatingRows = true,
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass)
        };

        grid.AddColumn(new MacDataGridColumn("Id", "ID", width: 90f, MacTextAlignment.End)
        {
            ValueSelector = o => ((BenchmarkRow)o).Id.ToString(CultureInfo.InvariantCulture)
        });
        grid.AddColumn(new MacDataGridColumn("Name", "Name", width: 220f)
        {
            ValueSelector = o => ((BenchmarkRow)o).Name
        });
        grid.AddColumn(new MacDataGridColumn("Region", "Region", width: 140f)
        {
            ValueSelector = o => ((BenchmarkRow)o).Region
        });
        grid.AddColumn(new MacDataGridColumn("Score", "Score", width: 120f, MacTextAlignment.End)
        {
            ValueSelector = o => ((BenchmarkRow)o).Score.ToString("0.0", CultureInfo.InvariantCulture)
        });

        grid.SetItems(items);
        return grid;
    }

    // -------------------------------------------------------------------------
    // 2. 1,000,000-Row MacVirtualListView Render Budget at Index 500,000
    // -------------------------------------------------------------------------

    [Fact]
    public void MacVirtualListView_1000000Rows_AtIndex500000_RendersWithinBudgetWithLessThan35Rows()
    {
        // Warm up JIT past Tier-1 promotion (>= 35 calls) on a tiny virtual list first.
        {
            var warmList = new MacVirtualListView
            {
                ItemCount = 20,
                ItemHeight = 32f,
                TextProvider = i => "Warm #" + i.ToString(CultureInfo.InvariantCulture),
                LocalTheme = MacTheme.Dark(MacVisualStyle.LiquidGlass)
            };
            var warmCanvas = new RecordingCanvas();
            for (int w = 0; w < 35; w++)
            {
                warmList.Measure(new MacSize(460f, 400f));
                warmList.Arrange(new MacRect(0f, 0f, 460f, 400f));
                warmList.ScrollToIndex(w % 20);
                warmCanvas.Reset();
                warmList.Render(warmCanvas);
            }
            Assert.Equal(0, warmCanvas.SaveDepth);
        }

        const int oneMillion = 1_000_000;
        const int targetIndex = 500_000;
        const long maxElapsedMs = 1000;

        var list = new MacVirtualListView
        {
            ItemCount = oneMillion,
            ItemHeight = 32f,
            AlternatingRows = true,
            TextProvider = i => "Item #" + i.ToString(CultureInfo.InvariantCulture),
            SubtitleProvider = i => "Bucket " + (i % 64).ToString(CultureInfo.InvariantCulture),
            LocalTheme = MacTheme.Dark(MacVisualStyle.LiquidGlass)
        };

        var sw = Stopwatch.StartNew();

        list.Measure(new MacSize(460f, 400f));
        list.Arrange(new MacRect(0f, 0f, 460f, 400f));
        list.ScrollToIndex(targetIndex);

        var canvas = new RecordingCanvas();
        list.Render(canvas);

        sw.Stop();

        Assert.Equal(0, canvas.SaveDepth);
        Assert.True(
            list.Children.Count <= 4,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected O(1) child count in virtualized MacVirtualListView, got {0}.",
                list.Children.Count));
        Assert.True(
            list.LastRenderedRowCount > 0 && list.LastRenderedRowCount < 35,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected LastRenderedRowCount in (0, 35) for 1M-row virtual list, actual {0}.",
                list.LastRenderedRowCount));
        Assert.True(
            canvas.Records.Count < 500,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected O(visible) draw command count (< 500) for 1M-row virtual list, actual {0}.",
                canvas.Records.Count));

        Assert.True(
            sw.ElapsedMilliseconds < maxElapsedMs,
            string.Format(
                CultureInfo.InvariantCulture,
                "Expected 1,000,000-row MacVirtualListView Measure+Arrange+Render at 500,000 < {0}ms, actual {1}ms.",
                maxElapsedMs,
                sw.ElapsedMilliseconds));

        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Item #500000");
        Assert.DoesNotContain(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Item #0");
        Assert.DoesNotContain(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Item #999999");
    }

    // -------------------------------------------------------------------------
    // 3. MacObservableProperty<T>: 10,000 Rapid Updates Without Stack Overflow or Leak
    // -------------------------------------------------------------------------

    [Fact]
    public void MacObservableProperty_10000RapidUpdates_PropagatesTwoWayAndDerivedWithoutStackOverflowOrLeak()
    {
        const int updateCount = 10_000;

        var left = new MacObservableProperty<int>(0);
        var right = new MacObservableProperty<int>(0);
        var multiplier = new MacObservableProperty<int>(2);

        MacObservableProperty<int> doubled = left.Select(v => v * 2);
        MacObservableProperty<int> product = left.Combine(multiplier, (a, b) => a * b);

        int leftNotifications = 0;
        int rightNotifications = 0;
        int derivedNotifications = 0;
        int productNotifications = 0;

        IDisposable subLeft = left.Subscribe(_ => leftNotifications++, emitInitial: false);
        IDisposable subRight = right.Subscribe(_ => rightNotifications++, emitInitial: false);
        IDisposable subDerived = doubled.Subscribe(_ => derivedNotifications++, emitInitial: false);
        IDisposable subProduct = product.Subscribe(_ => productNotifications++, emitInitial: false);

        using (IDisposable twoWay = left.BindTwoWay(right))
        {
            for (int i = 1; i <= updateCount; i++)
            {
                if ((i & 1) == 1)
                    left.Value = i;
                else
                    right.Value = i;
            }
        }

        Assert.Equal(updateCount, left.Value);
        Assert.Equal(updateCount, right.Value);
        Assert.Equal(updateCount * 2, doubled.Value);
        Assert.Equal(updateCount * 2, product.Value);

        Assert.Equal(updateCount, leftNotifications);
        Assert.Equal(updateCount, rightNotifications);
        Assert.Equal(updateCount, derivedNotifications);
        Assert.Equal(updateCount, productNotifications);

        // Dispose subscriptions and detach derived properties -> verify zero leaked notifications
        subLeft.Dispose();
        subRight.Dispose();
        subDerived.Dispose();
        subProduct.Dispose();
        doubled.Detach();
        product.Detach();

        int postDisposeLeft = leftNotifications;
        int postDisposeRight = rightNotifications;
        int postDisposeDerived = derivedNotifications;
        int postDisposeProduct = productNotifications;

        for (int i = 1; i <= 500; i++)
        {
            left.Value = updateCount + i;
            right.Value = updateCount + i + 1000;
            multiplier.Value = 3 + (i % 5);
        }

        Assert.Equal(postDisposeLeft, leftNotifications);
        Assert.Equal(postDisposeRight, rightNotifications);
        Assert.Equal(postDisposeDerived, derivedNotifications);
        Assert.Equal(postDisposeProduct, productNotifications);

        // Detached projections remain frozen at their pre-detach values
        Assert.Equal(updateCount * 2, doubled.Value);
        Assert.Equal(updateCount * 2, product.Value);
    }

    // -------------------------------------------------------------------------
    // 4. SkiaImageCache: Bounded LRU Eviction Under 200 Distinct Procedural Bitmaps
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaImageCache_200DistinctProceduralBitmaps_EnforcesStrictBoundedLruEviction()
    {
        const int bitmapCount = 200;
        const int tightCapacity = 32;

        // 1. Tight-bound LRU eviction & hot-entry retention check
        using (var tightCache = new SkiaImageCache(maxEntries: tightCapacity))
        {
            Assert.Equal(tightCapacity, tightCache.MaxEntries);

            MacImageSource hotBitmap = MacImageSource.CreateGradientBitmap(
                24,
                24,
                MacColor.FromHex("#007AFF"),
                MacColor.FromHex("#34C759"),
                "hot-pinned");

            SKImage? hotDecoded = tightCache.GetOrDecode(hotBitmap);
            Assert.NotNull(hotDecoded);

            for (int i = 0; i < bitmapCount; i++)
            {
                byte r = (byte)((i * 37) % 256);
                byte g = (byte)((i * 73) % 256);
                byte b = (byte)((i * 113) % 256);

                MacImageSource procedural = MacImageSource.CreateGradientBitmap(
                    24,
                    24,
                    MacColor.FromArgb(255, r, g, b),
                    MacColor.FromArgb(255, (byte)(255 - r), g, (byte)(255 - b)),
                    "proc-" + i.ToString(CultureInfo.InvariantCulture));

                SKImage? decoded = tightCache.GetOrDecode(procedural);
                Assert.NotNull(decoded);
                Assert.Equal(24, decoded!.Width);
                Assert.Equal(24, decoded.Height);
                Assert.True(
                    tightCache.Count <= tightCapacity,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Cache count {0} exceeded MaxEntries {1} at iteration {2}.",
                        tightCache.Count,
                        tightCapacity,
                        i));

                // Periodically touch the hot bitmap so LRU keeps it resident across all 200 insertions
                if (i % 15 == 0)
                {
                    SKImage? hotHit = tightCache.GetOrDecode(hotBitmap);
                    Assert.Same(hotDecoded, hotHit);
                }
            }

            Assert.Equal(tightCapacity, tightCache.Count);
            Assert.Same(hotDecoded, tightCache.GetOrDecode(hotBitmap));

            tightCache.Clear();
            Assert.Equal(0, tightCache.Count);
        }

        // 2. Default-capacity (128) cache under 200 distinct procedural bitmaps stays strictly capped at 128
        using var defaultCache = new SkiaImageCache();
        Assert.Equal(SkiaImageCache.DefaultMaxEntries, defaultCache.MaxEntries);

        for (int i = 0; i < bitmapCount; i++)
        {
            MacImageSource bmp = MacImageSource.CreateGradientBitmap(
                16,
                16,
                MacColor.FromArgb(255, (byte)(i % 256), 120, 220),
                MacColor.FromArgb(255, 40, (byte)((i * 3) % 256), 180),
                "default-proc-" + i.ToString(CultureInfo.InvariantCulture));

            SKImage? img = defaultCache.GetOrDecode(bmp);
            Assert.NotNull(img);
            Assert.True(defaultCache.Count <= SkiaImageCache.DefaultMaxEntries);
        }

        Assert.Equal(SkiaImageCache.DefaultMaxEntries, defaultCache.Count);
    }
}
