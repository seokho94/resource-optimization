namespace Nimbus.Ui.ViewModels;

/// <summary>트리맵 입력 한 항목. <see cref="Tag"/>는 호출자가 타일에 되돌려 받을 값(형식 그룹 등)이다.</summary>
public sealed record TreemapInput(string Key, string Label, long Value, object? Tag = null);

public readonly record struct TreemapRect(double X, double Y, double Width, double Height)
{
    public double Area => Width * Height;
}

/// <summary>배치된 타일. <see cref="IsOther"/>이면 작은 항목 <see cref="OtherCount"/>개를 묶은 '기타' 타일이다.</summary>
public sealed record TreemapTile(string Key, string Label, long Value, TreemapRect Bounds, object? Tag, bool IsOther, int OtherCount);

/// <summary>
/// 단순 squarified 트리맵(Bruls·Huizing·van Wijk 2000) 배치. 외부 패키지 없이 자체 구현한다:
/// 필요한 것이 사각형 분할 하나뿐이고, 외부 패키지는 WPF 컨트롤까지 끌고 와 접근성(표가 주, 트리맵이 보조)을 통제하기 어렵다.
/// 순수 계산이라 UI 없이 테스트한다. 타일 면적의 합은 항상 전체 면적과 같다.
/// </summary>
public static class TreemapLayout
{
    public const string OtherKey = "<other>";

    /// <param name="maxTiles">타일 수 상한(기타 포함).</param>
    /// <param name="minShare">전체 대비 이 비율보다 작은 항목은 '기타'로 묶는다.</param>
    public static IReadOnlyList<TreemapTile> Compute(IReadOnlyList<TreemapInput> items, double width, double height, int maxTiles = 12, double minShare = 0.02)
    {
        var sorted = items.Where(i => i.Value > 0).OrderByDescending(i => i.Value).ThenBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToList();
        if (sorted.Count == 0 || width <= 0 || height <= 0)
            return [];

        var total = sorted.Sum(i => i.Value);
        var main = new List<TreemapInput>();
        var rest = new List<TreemapInput>();
        foreach (var item in sorted)
        {
            var small = (double)item.Value / total < minShare;
            if (small || main.Count >= Math.Max(1, maxTiles) - 1 && sorted.Count > maxTiles)
                rest.Add(item);
            else
                main.Add(item);
        }

        if (rest.Count == 1) // 하나만 묶는 것은 의미가 없다.
        {
            main.Add(rest[0]);
            rest.Clear();
        }

        var entries = main.Select(i => (Input: (TreemapInput?)i, Value: i.Value, Other: 0)).ToList();
        if (rest.Count > 0)
            entries.Add((null, rest.Sum(i => i.Value), rest.Count));
        entries = [.. entries.OrderByDescending(e => e.Input is null ? long.MinValue : e.Value)
            .Select(e => e)]; // '기타'는 항상 마지막
        var areas = entries.Select(e => e.Value / (double)total * width * height).ToList();
        var rects = Squarify(areas, new TreemapRect(0, 0, width, height));

        var tiles = new List<TreemapTile>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            tiles.Add(e.Input is { } input
                ? new TreemapTile(input.Key, input.Label, input.Value, rects[i], input.Tag, false, 0)
                : new TreemapTile(OtherKey, "", e.Value, rects[i], null, true, e.Other));
        }

        return tiles;
    }

    private static TreemapRect[] Squarify(IReadOnlyList<double> areas, TreemapRect bounds)
    {
        var result = new TreemapRect[areas.Count];
        var rect = bounds;
        var start = 0;
        while (start < areas.Count)
        {
            var side = Math.Min(rect.Width, rect.Height);
            var end = start + 1;
            var worst = Worst(areas, start, end, side);
            while (end < areas.Count)
            {
                var next = Worst(areas, start, end + 1, side);
                if (next > worst)
                    break;
                worst = next;
                end++;
            }

            rect = LayoutRow(areas, start, end, rect, result);
            start = end;
        }

        return result;
    }

    // 가장 나쁜 가로세로비(1에 가까울수록 정사각형).
    private static double Worst(IReadOnlyList<double> areas, int start, int end, double side)
    {
        double sum = 0, max = double.MinValue, min = double.MaxValue;
        for (var i = start; i < end; i++)
        {
            sum += areas[i];
            max = Math.Max(max, areas[i]);
            min = Math.Min(min, areas[i]);
        }

        if (sum <= 0 || min <= 0)
            return double.MaxValue;
        var s2 = side * side;
        return Math.Max(s2 * max / (sum * sum), sum * sum / (s2 * min));
    }

    private static TreemapRect LayoutRow(IReadOnlyList<double> areas, int start, int end, TreemapRect rect, TreemapRect[] result)
    {
        var sum = 0.0;
        for (var i = start; i < end; i++)
            sum += areas[i];

        var horizontal = rect.Width >= rect.Height; // 짧은 변을 따라 줄을 세운다.
        if (horizontal)
        {
            var rowWidth = rect.Height > 0 ? sum / rect.Height : 0;
            var y = rect.Y;
            for (var i = start; i < end; i++)
            {
                var h = i == end - 1 ? rect.Y + rect.Height - y : (rowWidth > 0 ? areas[i] / rowWidth : 0);
                result[i] = new TreemapRect(rect.X, y, rowWidth, h);
                y += h;
            }

            return new TreemapRect(rect.X + rowWidth, rect.Y, Math.Max(0, rect.Width - rowWidth), rect.Height);
        }

        var rowHeight = rect.Width > 0 ? sum / rect.Width : 0;
        var x = rect.X;
        for (var i = start; i < end; i++)
        {
            var w = i == end - 1 ? rect.X + rect.Width - x : (rowHeight > 0 ? areas[i] / rowHeight : 0);
            result[i] = new TreemapRect(x, rect.Y, w, rowHeight);
            x += w;
        }

        return new TreemapRect(rect.X, rect.Y + rowHeight, rect.Width, Math.Max(0, rect.Height - rowHeight));
    }
}
