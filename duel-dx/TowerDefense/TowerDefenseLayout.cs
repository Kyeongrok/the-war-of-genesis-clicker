namespace DuelDx;

/// <summary>짓기 칸(병종 · 영웅 카드)이 서는 자리.</summary>
internal enum TdDock { Bottom, Left, Right }

/// <summary>
/// 타워 디펜스 화면 나누기(사용자 요청 td-25) — 짓기 칸을 아래 · 왼쪽 · 오른쪽 가운데 하나에 두고 남은 자리가 맵 칸이 된다.
/// 자리는 모두 640×480 화면의 왼위에서 센다. 옆에 두면 카드가 두 줄로 서고 맵 칸은 좁아지는 대신 위아래로 길어진다.
/// </summary>
internal sealed class TowerDefenseLayout
{
    internal const int FrameW = MosesScene.MosesW, FrameH = 480, Top = 36, CardW = 56, CardH = 54;
    private const int BottomH = 80, SideW = 124, Gap = 2, TabW = 56, SideCardTop = Top + 58, DockH = 22;

    internal TdDock Dock { get; set; }
    internal bool Side => Dock != TdDock.Bottom;

    // ── 맵 칸 ──
    internal int FieldX => Dock == TdDock.Left ? SideW : 0;
    internal int FieldW => Side ? FrameW - SideW : FrameW;
    internal int FieldBottom => Side ? FrameH : FrameH - BottomH;
    internal int ViewH => FieldBottom - Top;
    internal bool OnMap(int x, int y) => x >= FieldX && x < FieldX + FieldW && y >= Top && y < FieldBottom;

    // ── 짓기 칸 ──
    internal (int X, int Y, int W, int H) Panel =>
        Side ? (Dock == TdDock.Left ? 0 : FrameW - SideW, Top, SideW, FrameH - Top) : (0, FrameH - BottomH, FrameW, BottomH);
    internal bool OnPanel(int x, int y) => Inside(Panel, x, y);

    internal (int X, int Y, int W, int H) Tab(int i) =>
        Side ? (Panel.X + 4 + i * (CardW + 4), Top + 4, CardW, 32) : (2, Panel.Y + 4 + i * 36, TabW - 4, 32);
    internal (int X, int Y) Title => Side ? (Panel.X + 5, Top + 40) : (TabW + 8, Panel.Y + 4);

    internal (int X, int Y, int W, int H) Card(int i) =>
        Side ? (Panel.X + 5 + i % 2 * (CardW + Gap), SideCardTop + i / 2 * (CardH + Gap), CardW, CardH)
             : (TabW + 6 + i * (CardW + Gap), Panel.Y + 22, CardW, CardH);

    /// <summary>옆에 두었을 때 카드 <paramref name="count"/> 장 밑의 빈 줄 — 고른 타워의 수치를 쓴다.</summary>
    internal int BelowCards(int count) => SideCardTop + (count + 1) / 2 * (CardH + Gap) + 2;

    /// <summary>어빌리티 칸 — 아래는 가로로 넷까지 142, 넘치면 좁힌다. 옆은 한 줄에 하나씩 쌓고 넘치면 낮춘다.</summary>
    internal (int X, int Y, int W, int H) Skill(int i, int count)
    {
        if (!Side)
        {
            int pitch = (FrameW - TabW - 8) / Math.Max(WarOfGenesis.Assets.TowerDefenseSkillBook.MaxPerTower, count);
            return (TabW + 6 + i * pitch, Panel.Y + 22, pitch - Gap, CardH);
        }
        int step = Math.Min(CardH + Gap, (DockButton.Y - 4 - SideCardTop) / Math.Max(1, count));
        return (Panel.X + 5, SideCardTop + i * step, 2 * CardW + Gap, step - Gap);
    }

    /// <summary>자리를 바꾸는 단추.</summary>
    internal (int X, int Y, int W, int H) DockButton =>
        Side ? (Panel.X + 5, FrameH - DockH - 4, 2 * CardW + Gap, DockH) : (FrameW - 116, Panel.Y + 2, 114, 18);

    internal static bool Inside((int X, int Y, int W, int H) r, int x, int y) => x >= r.X && x < r.X + r.W && y >= r.Y && y < r.Y + r.H;
}
