using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>트리맵 배치 계산: 면적 비율 합 = 전체, 작은 항목은 '기타 n개'로 묶고, 타일이 서로 겹치지 않는다.</summary>
public sealed class TreemapLayoutTests
{
    private const double W = 360, H = 240;

    private static TreemapInput Item(string key, long value) => new(key, key, value);

    private static void AssertInside(TreemapRect r)
    {
        const double eps = 1e-6;
        Assert.True(r.X >= -eps && r.Y >= -eps && r.X + r.Width <= W + eps && r.Y + r.Height <= H + eps, $"범위 밖: {r}");
    }

    [Fact]
    public void Tile_areas_sum_to_the_whole_area()
    {
        var tiles = TreemapLayout.Compute([Item("a", 50), Item("b", 30), Item("c", 15), Item("d", 5)], W, H);

        Assert.Equal(W * H, tiles.Sum(t => t.Bounds.Area), 6);
        Assert.All(tiles, t => AssertInside(t.Bounds));
    }

    [Fact]
    public void Each_tile_area_is_proportional_to_its_value()
    {
        var tiles = TreemapLayout.Compute([Item("a", 600), Item("b", 300), Item("c", 100)], W, H);

        foreach (var t in tiles)
            Assert.Equal(t.Value / 1000.0 * W * H, t.Bounds.Area, 6);
    }

    [Fact]
    public void Tiles_do_not_overlap()
    {
        var tiles = TreemapLayout.Compute([.. Enumerable.Range(1, 9).Select(i => Item("f" + i, i * 10))], W, H);

        for (var i = 0; i < tiles.Count; i++)
        {
            for (var j = i + 1; j < tiles.Count; j++)
            {
                var a = tiles[i].Bounds;
                var b = tiles[j].Bounds;
                var overlapW = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
                var overlapH = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
                Assert.False(overlapW > 1e-6 && overlapH > 1e-6, $"{tiles[i].Key}와 {tiles[j].Key}가 겹친다");
            }
        }
    }

    [Fact]
    public void Small_items_are_grouped_into_one_other_tile_with_a_count()
    {
        var items = new List<TreemapInput> { Item("big", 900), Item("mid", 80) };
        items.AddRange(Enumerable.Range(1, 5).Select(i => Item("tiny" + i, 4))); // 각각 0.4% → 묶음

        var tiles = TreemapLayout.Compute(items, W, H);

        var other = Assert.Single(tiles, t => t.IsOther);
        Assert.Equal(5, other.OtherCount);
        Assert.Equal(20, other.Value);
        Assert.Equal(TreemapLayout.OtherKey, other.Key);
        Assert.Equal(3, tiles.Count);
        Assert.Equal(W * H, tiles.Sum(t => t.Bounds.Area), 6); // 묶어도 합은 전체
    }

    [Fact]
    public void A_single_small_item_is_not_grouped()
    {
        var tiles = TreemapLayout.Compute([Item("big", 990), Item("small", 10)], W, H);

        Assert.DoesNotContain(tiles, t => t.IsOther);
        Assert.Equal(2, tiles.Count);
    }

    [Fact]
    public void Tile_count_is_capped_and_the_rest_goes_to_other()
    {
        var items = Enumerable.Range(1, 30).Select(i => Item("f" + i, 100)).ToList(); // 모두 3.3% → 개수 상한으로 묶임

        var tiles = TreemapLayout.Compute(items, W, H, maxTiles: 8);

        Assert.Equal(8, tiles.Count);
        var other = Assert.Single(tiles, t => t.IsOther);
        Assert.Equal(30 - 7, other.OtherCount);
        Assert.Equal(W * H, tiles.Sum(t => t.Bounds.Area), 6);
    }

    [Fact]
    public void Largest_tile_comes_first_and_other_is_last()
    {
        var items = new List<TreemapInput> { Item("a", 10), Item("b", 500), Item("c", 300) };
        items.AddRange(Enumerable.Range(1, 3).Select(i => Item("t" + i, 1)));

        var tiles = TreemapLayout.Compute(items, W, H);

        Assert.Equal("b", tiles[0].Key);
        Assert.True(tiles[^1].IsOther);
    }

    [Fact]
    public void Empty_zero_and_degenerate_input_yield_no_tiles()
    {
        Assert.Empty(TreemapLayout.Compute([], W, H));
        Assert.Empty(TreemapLayout.Compute([Item("a", 0)], W, H));
        Assert.Empty(TreemapLayout.Compute([Item("a", 5)], 0, H));
    }

    [Fact]
    public void A_single_item_fills_the_whole_area()
    {
        var tile = Assert.Single(TreemapLayout.Compute([Item("only", 42)], W, H));

        Assert.Equal(new TreemapRect(0, 0, W, H), tile.Bounds);
    }

    [Fact]
    public void Layout_is_deterministic_and_aspect_ratios_stay_reasonable()
    {
        var items = new[] { Item("a", 40), Item("b", 25), Item("c", 15), Item("d", 10), Item("e", 6), Item("f", 4) };

        var first = TreemapLayout.Compute(items, W, H);
        var second = TreemapLayout.Compute(items.Reverse().ToArray(), W, H);

        Assert.Equal(first.Select(t => (t.Key, t.Bounds)), second.Select(t => (t.Key, t.Bounds)));
        Assert.All(first, t => Assert.True(Math.Max(t.Bounds.Width / t.Bounds.Height, t.Bounds.Height / t.Bounds.Width) < 6));
    }
}
