namespace DuelDx;

/// <summary>
/// 전투에서 Ctrl + 휠로 배율 바꾸기(사용자 요청 fa-91, 파트1 · 파트2) — 설정 > 화면 > 「전투 배율」을 잘게 옮기는 것이라 다음 전투에도 남는다.
/// 커서 밑의 맵 자리가 그대로 있게 카메라를 함께 옮긴다.
/// </summary>
/// <param name="host">배율 · 카메라를 쥔 창.</param>
internal sealed class BattleWheelZoom(GameWindow host)
{
    /// <summary>휠 한 눈금마다의 배율 %.</summary>
    private static readonly int[] Steps = [50, 65, 80, 100, 125, 150, 175, 200, 250, 300, 400, 500, 600, 800];

    /// <summary>지금 배율을 바꿀 수 있나 — 다른 화면에 덮이지 않은 전투 맵 위에서만.</summary>
    internal bool Allowed => host._battleLoaded && host.BoardIsMap && !host._loading && !host.BattleCovered;

    /// <summary>휠 <paramref name="notches"/> 눈금(+ 는 키우기).</summary>
    internal void Turn(int notches)
    {
        if (!Allowed || notches == 0) return;
        // 키우기는 원본 화면 한 장이 창에 들어가는 데까지(창 · 목록이 안 잘리게), 줄이기는 맵이 다 보이는 데까지.
        int top = (int)Math.Floor(host.MaxUsableZoom * 100 + 1e-6);
        double whole = Math.Min(host._resW / (double)host.BoardWidth, host._resH / (host.BoardHeight * 0.7));
        int bottom = Math.Clamp((int)Math.Ceiling(whole * 100), Steps[0], Math.Max(Steps[0], Math.Min(100, top)));
        int now = (int)Math.Round(host._zoom * 100), next = now;
        for (int i = 0; i < Math.Abs(notches); i++)
            next = notches > 0 ? Math.Min(Math.Max(now, top), Steps.FirstOrDefault(s => s > next, Steps[^1]))
                               : Math.Max(Math.Min(now, bottom), Steps.LastOrDefault(s => s < next, Steps[0]));
        if (next != now) Apply(next);
        host.Toast($"전투 배율: {next}%");
    }

    private void Apply(int percent)
    {
        var btl = host.Btl;
        // 커서의 화면 자리(보이는 판 안) — 커서가 판 밖이면 화면 가운데를 붙든다.
        var (vx, vy) = btl._mouseView;
        if (vx < 0 || vy < 0 || vx >= host.ViewWidth || vy >= host.ViewHeight) (vx, vy) = (host.ViewWidth / 2, host.ViewHeight / 2);
        double boardX = host._camX + vx, boardY = host._camY + vy;
        double clientX = host.ViewOffsetX + (vx + 0.5) * host._zoom, clientY = host.ViewOffsetY + (vy + 0.5) * host._zoom;

        host._battleZoomPercent = percent;
        host.SaveSettings();
        host._zoom = host.FitZoom();
        host.RebuildView(window: false);   // 창 크기는 그대로다 — 스왑체인까지 다시 만들지 않는다

        int nx = (int)Math.Floor((clientX - host.ViewOffsetX) / host._zoom), ny = (int)Math.Floor((clientY - host.ViewOffsetY) / host._zoom);
        btl._camPosX = btl._camTargetX = btl.ClampCamX(boardX - nx);
        btl._camPos = btl._camTarget = btl.ClampCamY(boardY - ny);
        host._camX = (int)Math.Round(btl._camPosX);
        host._camY = (int)Math.Round(btl._camPos);
        btl._edgeBlocked = true;   // 배율이 바뀌어 커서가 가장자리 띠에 들어도 마우스를 움직이기 전에는 밀지 않는다
        if (btl._mouseView.X >= 0)
        {
            btl._mouseView = (nx, ny);
            host._mouse = (nx + host._camX, ny + host._camY);
        }
    }
}
