namespace DuelDx;

/// <summary>
/// 고를 것 목록(장비 · 직업)의 줄 자리 — 정한 테두리 안에 맞춘다. 아래로 넘치면 위로 올리고, 그래도 한 열에 다 안 들면
/// 여러 열로 펼친다(열마다 위에서 아래로). 전에는 목록이 누른 칸 아래로만 길어져 아이템이 많으면 화면 밖으로 잘렸다
/// (버그 리포트 #154 · #163).
/// </summary>
/// <param name="Pad">틀 안쪽 여백(위아래 · 양옆).</param>
/// <param name="Gap">열 사이 틈(줄 너비에서 뺀다).</param>
internal readonly record struct ChoiceGrid(int Left, int Top, int Cols, int Rows, int ColW, int RowH, int Pad, int Gap)
{
    internal int Width => Cols * ColW;
    internal int Height => Rows * RowH + 2 * Pad;

    /// <summary>i 번째 줄의 자리 — 열마다 위에서 아래로 채운다.</summary>
    internal (int X, int Y, int W, int H) Cell(int i) =>
        (Left + Pad + i / Rows * ColW, Top + Pad + i % Rows * RowH, ColW - 2 * Pad - Gap, RowH - 2);

    /// <summary>
    /// <paramref name="count"/> 줄을 (<paramref name="anchorX"/>, <paramref name="anchorY"/>) 에서 펼치되 [minX, maxX) × [minY, maxY) 안에 들게 한다.
    /// 한 열에 들어갈 줄 수를 넘으면 열을 늘리고(줄 수는 고르게), 열이 테두리보다 넓으면 열 너비를 줄인다.
    /// </summary>
    internal static ChoiceGrid Fit(int count, int anchorX, int anchorY, int colW, int rowH, int pad, int gap,
                                   int minX, int minY, int maxX, int maxY)
    {
        count = Math.Max(1, count);
        int rowsFit = Math.Max(1, (maxY - minY - 2 * pad) / rowH);
        int cols = (count + rowsFit - 1) / rowsFit;
        int rows = (count + cols - 1) / cols;
        if (cols * colW > maxX - minX) colW = Math.Max(1, (maxX - minX) / cols);
        int w = cols * colW, h = rows * rowH + 2 * pad;
        int left = Math.Clamp(anchorX, minX, Math.Max(minX, maxX - w));
        int top = Math.Clamp(anchorY, minY, Math.Max(minY, maxY - h));
        return new(left, top, cols, rows, colW, rowH, pad, gap);
    }
}
