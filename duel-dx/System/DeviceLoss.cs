using SharpGen.Runtime;

namespace DuelDx;

/// <summary>
/// 그래픽 장치가 끊긴 것(드라이버 재시작 · 업데이트 · GPU 멈춤, <c>DXGI_ERROR_DEVICE_REMOVED</c> · <c>DEVICE_RESET</c>)을 알아채 장치를 새로 만든다.
/// 판 그림은 CPU 메모리(<c>_fb</c>)에 있어 장치만 다시 만들면 하던 자리에서 이어진다. 전에는 예외가 그대로 올라가 게임이 꺼졌다(버그 리포트 #186 · #187 의 오류 기록).
/// </summary>
internal sealed class DeviceLoss(GameWindow host)
{
    private const int Removed = unchecked((int)0x887A0005), Hung = unchecked((int)0x887A0006), Reset = unchecked((int)0x887A0007), Internal = unchecked((int)0x887A0020);

    /// <summary>드라이버가 아직 돌아오는 중이면 새 장치도 못 만든다 — 이만큼 되풀이하고도 안 되면 포기하고 원래대로 오류를 낸다.</summary>
    private const int MaxTries = 20, RetryMs = 500;

    /// <summary>시험용 — DUELDX_DEVLOST=N 이면 N 번째 틀에서 끊긴 것처럼 꾸민다(한 번).</summary>
    private int _fakeIn = int.TryParse(Environment.GetEnvironmentVariable("DUELDX_DEVLOST"), out int n) ? n : -1;

    internal static bool IsLoss(Result result) => result.Code is Removed or Hung or Reset or Internal;

    /// <summary>한 틀을 화면에 낸다 — 그리다 장치가 끊기면 새로 만들고, 그 틀은 버린다(다음 틀부터 나온다).</summary>
    internal void Guard(Action draw)
    {
        try
        {
            if (_fakeIn > 0 && --_fakeIn == 0) throw new SharpGenException(new Result(Removed));
            draw();
        }
        catch (SharpGenException ex) when (IsLoss(ex.ResultCode)) { Recover(ex); }
    }

    private void Recover(SharpGenException cause)
    {
        HangWatchdog.Append($"그래픽 장치 끊김 0x{cause.ResultCode.Code:X8} — 다시 만든다");
        for (int tries = 1; ; tries++)
        {
            try
            {
                host.RecreateDevice();
                HangWatchdog.Append($"그래픽 장치를 다시 만들었다({tries}번째)");
                return;
            }
            catch (SharpGenException) when (tries < MaxTries)
            {
                HangWatchdog.Beat(HangWatchdog.Stage.Messages);   // 기다리는 동안은 멈춤이 아니다
                Thread.Sleep(RetryMs);
            }
        }
    }
}
