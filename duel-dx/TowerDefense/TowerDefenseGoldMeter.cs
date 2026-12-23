namespace DuelDx;

/// <summary>
/// 위 막대의 골드(사용자 요청 td-23) — 쓰면 숫자가 붉게 바뀌어 주르륵 내려가고 그 밑으로 「-값」이 떨어진다. 벌면 숫자만 올라간다.
/// 판의 골드는 바로 바뀌고 보이는 숫자만 따라간다. 판 속도(x2 · x3)와 상관없이 실제 시간으로 돈다.
/// </summary>
internal sealed class TowerDefenseGoldMeter(TowerDefenseScene scene)
{
    private const double CountSeconds = 0.45, DropSeconds = 0.9;
    private const uint Gold = 0xFFFFD860, Red = 0xFFFF7070;

    private int _gold;
    private double _from, _changedAt = -9;
    private bool _spending;
    private readonly List<(int Cost, double At)> _drops = [];

    /// <summary>새 판 — 움직임 없이 그 값부터.</summary>
    internal void Reset(int gold)
    {
        _gold = gold;
        _from = gold;
        _changedAt = -9;
        _drops.Clear();
    }

    private double Shown(double now)
    {
        double k = Math.Clamp((now - _changedAt) / CountSeconds, 0, 1);
        return _gold + (_from - _gold) * (1 - k) * (1 - k);   // 처음에 빠르고 끝에 느리게
    }

    internal void Draw(int gold, double now, int x, int y)
    {
        if (gold != _gold)
        {
            _from = Shown(now);
            _spending = gold < _gold;
            if (_spending) _drops.Add((_gold - gold, now));
            _gold = gold;
            _changedAt = now;
        }
        _drops.RemoveAll(d => now - d.At > DropSeconds);
        bool moving = now - _changedAt < CountSeconds;
        scene.Outlined($"골드 {(int)Math.Round(Shown(now))}", x, y, moving && _spending ? Red : Gold, 13);
        foreach (var (cost, at) in _drops)
            scene.Outlined($"-{cost}", x + 34, y + 16 + (int)((now - at) / DropSeconds * 26), Red, 13);
    }
}
