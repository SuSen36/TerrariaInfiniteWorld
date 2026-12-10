using System;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.World;

internal static class SharedWindowLayoutPlanner
{
    internal static ActiveWindow? Plan(ActiveWindow window, IReadOnlyList<GlobalRange> requiredTiles, GlobalRange preferredColumns, int contiguousMarginColumns = 0)
    {
        int width = window.ChunkWidth;
        int slotCount = window.Columns.Length;
        long firstColumn = long.MinValue / width;
        long lastColumn = (long.MaxValue - (width - 1)) / width;
        List<GlobalRange> spans = new(requiredTiles.Count);
        foreach (GlobalRange required in requiredTiles)
        {
            long left = ChunkGeometry.FloorDiv(required.LeftInclusive, width);
            long right = ChunkGeometry.FloorDiv(required.RightInclusive, width);
            if (left >= firstColumn && right <= lastColumn)
                spans.Add(new GlobalRange(left, right));
        }

        ActiveWindow? layout = null;
        if (spans.Count == requiredTiles.Count && spans.Count > 0)
        {
            spans.Sort((a, b) => a.LeftInclusive.CompareTo(b.LeftInclusive));
            long left = spans[0].LeftInclusive;
            long right = left;
            foreach (GlobalRange span in spans)
                right = Math.Max(right, span.RightInclusive);

            // 连续视图要给两端玩家留出移动余量，分段时各片段共用剩余槽位。
            left = Math.Max(firstColumn, left - contiguousMarginColumns);
            right = Math.Min(lastColumn, right + contiguousMarginColumns);
            if (right - left < slotCount)
            {
                long start = Math.Clamp(preferredColumns.LeftInclusive,
                    Math.Max(firstColumn, right - slotCount + 1), Math.Min(left, lastColumn - slotCount + 1));
                layout = new ActiveWindow(start * width, window.Width, window.Height, width);
            }
            else
            {
                layout = PlanSegments(window, spans);
            }
        }
        return layout;
    }

    private static ActiveWindow? PlanSegments(ActiveWindow window, List<GlobalRange> spans)
    {
        int width = window.ChunkWidth;
        long firstColumn = long.MinValue / width;
        long lastColumn = (long.MaxValue - (width - 1)) / width;
        int slotCount = window.Columns.Length;
        int segments = 0;
        for (int i = 0; i < spans.Count; i++)
        {
            GlobalRange span = spans[i];
            // 填一列的间距与保留隔离槽占用相同的空间。
            if (segments > 0 && span.LeftInclusive <= spans[segments - 1].RightInclusive + 2)
            {
                GlobalRange previous = spans[segments - 1];
                spans[segments - 1] = new GlobalRange(previous.LeftInclusive, Math.Max(previous.RightInclusive, span.RightInclusive));
            }
            else
            {
                spans[segments++] = span;
            }
        }

        long remaining = slotCount - (segments - 1);
        for (int i = 0; i < segments; i++)
            remaining -= spans[i].Width;

        ActiveWindow? layout = null;
        if (remaining >= 0)
        {
            // 轮流补足窄片段两侧，同时保留本地隔离槽和全局列唯一性。
            bool grew = true;
            while (remaining > 0 && grew)
            {
                grew = false;
                for (int i = 0; i < segments && remaining > 0; i++)
                {
                    GlobalRange span = spans[i];
                    long leftLimit = i == 0 ? firstColumn : spans[i - 1].RightInclusive + 2;
                    long rightLimit = i == segments - 1 ? lastColumn : spans[i + 1].LeftInclusive - 2;
                    long left = span.LeftInclusive;
                    long right = span.RightInclusive;
                    if (left > leftLimit)
                    {
                        left--;
                        remaining--;
                    }
                    if (right < rightLimit && remaining > 0)
                    {
                        right++;
                        remaining--;
                    }
                    grew |= left != span.LeftInclusive || right != span.RightInclusive;
                    spans[i] = new GlobalRange(left, right);
                }
            }

            long?[] columns = new long?[slotCount];
            int slot = 0;
            for (int i = 0; i < segments; i++)
            {
                GlobalRange span = spans[i];
                for (long column = span.LeftInclusive; column <= span.RightInclusive; column++)
                    columns[slot++] = column;
                slot++;
            }
            layout = new ActiveWindow(columns, window.Height, width);
        }
        return layout;
    }
}
