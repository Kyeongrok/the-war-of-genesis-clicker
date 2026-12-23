using WarOfGenesis.Assets;

namespace DuelDx;

/// <summary>
/// 대사 음성에서 잘라 온 차례 목소리(<see cref="Part2TurnCall"/>)의 크기를 원본 차례 목소리(<c>Dmg.dat</c> 묶음)에 맞춘다.
/// 대사 음성은 원본 차례 목소리보다 크게 녹음되어 있어 진 · 슈로 위장한 진이 3~5 dB 크게 들렸다(버그 리포트 #187).
/// </summary>
internal static class VoiceLevel
{
    /// <summary>원본 부르는 목소리 112개를 <see cref="Loudness"/> 로 잰 중앙값(dBFS).</summary>
    private const double TargetDb = -18.2;

    /// <summary>그 소리를 원본 차례 목소리 크기로 맞추는 배율 — 키울 때는 가장 큰 점이 넘치지 않는 데까지만.</summary>
    internal static float GainFor(PcmSound pcm)
    {
        if (pcm.Samples.Length == 0) return 1f;
        double gain = Math.Pow(10, (TargetDb - Loudness(pcm)) / 20);
        double peak = pcm.Samples.Max(s => Math.Abs((int)s)) / 32768.0;
        return (float)Math.Clamp(gain, 0.25, Math.Max(0.25, Math.Min(2, 1 / Math.Max(peak, 1e-3))));
    }

    /// <summary>말소리 크기(dBFS) — 20ms 창마다 잰 세기 가운데 큰 쪽 절반의 평균. 말 사이 조용한 틈은 빠진다.</summary>
    internal static double Loudness(PcmSound pcm)
    {
        int window = Math.Max(1, pcm.SampleRate / 50) * Math.Max(1, pcm.Channels);
        var power = new List<double>();
        for (int at = 0; at < pcm.Samples.Length; at += window)
        {
            int end = Math.Min(pcm.Samples.Length, at + window);
            double sum = 0;
            for (int i = at; i < end; i++) sum += (pcm.Samples[i] / 32768.0) * (pcm.Samples[i] / 32768.0);
            power.Add(sum / (end - at));
        }
        power.Sort();
        return 10 * Math.Log10(power.Skip(power.Count / 2).DefaultIfEmpty(0).Average() + 1e-12);
    }
}
