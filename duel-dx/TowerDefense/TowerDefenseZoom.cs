using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 타워 디펜스 맵 칸의 배율(사용자 요청 td-21) — 휠로 커서 자리를 붙든 채 키우고 줄인다. 1배가 아니면 맵 · 유닛 · 탄을 보이는 넓이만 한 딴 판에
/// 1배로 그린 뒤 맵 칸에 늘이거나 줄여 옮긴다. 막대 · 카드 · 글은 배율을 안 탄다.
/// </summary>
/// <param name="host">판을 잠깐 딴 판으로 갈아 끼울 창.</param>
internal sealed class TowerDefenseZoom(GameWindow host)
{
    /// <summary>휠 한 칸마다의 배율 — 1 보다 작은 쪽은 싸움터가 다 들어오는 배율(<see cref="_min"/>)에서 멈춘다.</summary>
    private static readonly double[] Steps = [0.4, 0.5, 0.65, 0.8, 1, 1.25, 1.5, 2, 2.5, 3];

    /// <summary>맵 칸의 넓이(판 픽셀) — 짓기 칸을 어디 두느냐에 따라 바뀐다(td-25).</summary>
    private int _width = 1, _height = 1;
    private double _min = 1;
    private uint[] _canvas = [];

    internal double Scale { get; private set; } = 1;

    /// <summary>지금 배율로 맵 칸에 보이는 넓이(맵 픽셀).</summary>
    internal int SeenW => (int)Math.Ceiling(_width / Scale);
    internal int SeenH => (int)Math.Ceiling(_height / Scale);

    /// <summary>새 싸움터 — 1배로 되돌리고, 가장 작은 배율을 싸움터가 다 들어오는 만큼으로(화면보다 작은 싸움터는 1).</summary>
    internal void Reset(int fieldW, int fieldH, int areaW, int areaH)
    {
        Scale = 1;
        Resize(fieldW, fieldH, areaW, areaH);
    }

    /// <summary>맵 칸의 넓이가 바뀌었다 — 배율은 그대로 두되 새 가장 작은 배율보다 작으면 올린다.</summary>
    internal void Resize(int fieldW, int fieldH, int areaW, int areaH)
    {
        (_width, _height) = (fieldW, fieldH);
        _min = Math.Clamp(Math.Min(_width / (double)Math.Max(1, areaW), _height / (double)Math.Max(1, areaH)), Steps[0], 1);
        Scale = Math.Max(Scale, _min);
    }

    /// <summary>휠 <paramref name="notches"/> 칸(+ 는 키우기). 배율이 바뀌었으면 true.</summary>
    internal bool Turn(int notches)
    {
        double before = Scale;
        for (int i = 0; i < Math.Abs(notches); i++)
            Scale = notches > 0 ? Steps.FirstOrDefault(s => s > Scale + 1e-6, Steps[^1]) : Math.Max(_min, Steps.LastOrDefault(s => s < Scale - 1e-6, Steps[0]));
        return Math.Abs(before - Scale) > 1e-6;
    }

    /// <summary>
    /// <paramref name="draw"/>(왼위 x, y)로 맵 칸을 그린다 — 1배면 판의 (left, top) 에 바로, 아니면 딴 판의 (0, 0) 에 그려 옮긴다.
    /// <paramref name="draw"/> 안에서는 새 UI 층에 가는 글을 쓰면 안 된다(그 층은 판 좌표라 엉뚱한 자리에 선다).
    /// </summary>
    internal void Render(int left, int top, Action<int, int> draw)
    {
        if (Scale == 1) { draw(left, top); return; }
        var (fb, cols, rows) = (host._fb, host.Cols, host.Rows);
        int boardW = host.BoardWidth, boardH = host.BoardHeight, stride;
        try
        {
            host.Cols = SeenW / ObtMap.CellWidth + 1;
            host.Rows = SeenH / ObtMap.CellHeight + 1;
            stride = host.BoardWidth;
            int size = stride * host.BoardHeight;
            if (_canvas.Length != size) _canvas = new uint[size];
            else Array.Clear(_canvas);
            host._fb = _canvas;
            draw(0, 0);
        }
        finally { (host._fb, host.Cols, host.Rows) = (fb, cols, rows); }
        Stretch(fb, boardW, boardH, left, top, stride);
    }

    /// <summary>딴 판을 맵 칸으로 — 정수배는 점 그대로(도트가 또렷하게), 나머지는 이웃 네 점을 섞는다(점 굵기가 들쭉날쭉하지 않게).</summary>
    private void Stretch(uint[] fb, int boardW, int boardH, int left, int top, int stride)
    {
        bool whole = Scale == Math.Floor(Scale);
        int seenW = SeenW, seenH = SeenH;
        // 가로 자리는 줄마다 같다 — 한 번만 센다
        var at = new int[_width];
        var part = new uint[_width];
        for (int x = 0; x < _width; x++) (at[x], part[x]) = Source(x, seenW);
        for (int y = 0; y < _height; y++)
        {
            int by = top + y;
            if ((uint)by >= boardH) continue;
            var (sy, fy) = Source(y, seenH);
            int row = sy * stride, next = Math.Min(sy + 1, seenH - 1) * stride;
            for (int x = 0; x < _width; x++)
            {
                int bx = left + x;
                if ((uint)bx >= boardW) continue;
                int a = at[x], b = Math.Min(a + 1, seenW - 1);
                fb[by * boardW + bx] = 0xFF000000 | (whole ? _canvas[row + a]
                    : Mix(Mix(_canvas[row + a], _canvas[row + b], part[x]), Mix(_canvas[next + a], _canvas[next + b], part[x]), fy));
            }
        }

        (int At, uint Part) Source(int d, int seen)
        {
            if (whole) return (Math.Min((int)(d / Scale), seen - 1), 0);
            double s = Math.Clamp((d + 0.5) / Scale - 0.5, 0, seen - 1);
            return ((int)s, (uint)((s - (int)s) * 256));
        }
    }

    /// <summary>두 색을 k/256 로 섞는다 — 빨강 · 파랑을 한 번에, 초록을 따로.</summary>
    private static uint Mix(uint a, uint b, uint k)
    {
        uint rb = ((a & 0xFF00FF) * (256 - k) + (b & 0xFF00FF) * k) >> 8 & 0xFF00FF;
        uint g = ((a & 0x00FF00) * (256 - k) + (b & 0x00FF00) * k) >> 8 & 0x00FF00;
        return rb | g;
    }
}
