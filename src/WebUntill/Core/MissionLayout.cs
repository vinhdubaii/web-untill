namespace WebUntill;

/// <summary>Where the window cards go in Mission Control.</summary>
public static class MissionLayout
{
    public readonly record struct Cell(double X, double Y, double Width, double Height);

    /// <summary>
    /// Fits <paramref name="count"/> cards of the same shape into an area, as large as they can be
    /// (but never wider than <paramref name="maxWidth"/>), and centers every row.
    /// </summary>
    /// <param name="aspect">Width divided by height of one card.</param>
    public static IReadOnlyList<Cell> Cards(int count, double width, double height, double aspect, double gap,
        double maxWidth)
    {
        if (count <= 0 || width <= 0 || height <= 0 || aspect <= 0) return Array.Empty<Cell>();

        var columns = 1;
        var cardWidth = 0.0;
        for (var tryColumns = 1; tryColumns <= count; tryColumns++)
        {
            var rows = (count + tryColumns - 1) / tryColumns;
            var cellWidth = (width - gap * (tryColumns - 1)) / tryColumns;
            var cellHeight = (height - gap * (rows - 1)) / rows;
            var fit = Math.Min(Math.Min(cellWidth, cellHeight * aspect), maxWidth);
            if (fit <= cardWidth) continue;
            cardWidth = fit;
            columns = tryColumns;
        }
        cardWidth = Math.Max(1, cardWidth);

        var cardHeight = cardWidth / aspect;
        var rowCount = (count + columns - 1) / columns;
        var top = (height - (rowCount * cardHeight + gap * (rowCount - 1))) / 2;
        var cells = new List<Cell>(count);
        for (var row = 0; row < rowCount; row++)
        {
            var inRow = Math.Min(columns, count - row * columns);
            var left = (width - (inRow * cardWidth + gap * (inRow - 1))) / 2;
            for (var i = 0; i < inRow; i++)
                cells.Add(new Cell(left + i * (cardWidth + gap), top + row * (cardHeight + gap), cardWidth, cardHeight));
        }
        return cells;
    }
}
