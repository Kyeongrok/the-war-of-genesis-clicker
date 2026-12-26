using System.Collections.Concurrent;
using WarOfGenesis.Assets;

namespace DuelDx;

using static DuelDx.GameWindow;

/// <summary>창토체스 유닛의 그림 · 공격 동작 · 소리 — 읽고 그리는 일은 타워 디펜스(<see cref="TowerDefenseScene"/>)의 것을 같이 쓴다.</summary>
internal sealed class ChessArt(GameWindow host)
{
    private readonly ConcurrentDictionary<int, (UnitSprite? Sprite, int Chr)> _sprites = new();
    private Task? _loading;
    private int _loaded;

    internal bool Loading => _loading is { IsCompleted: false };
    internal string Progress => $"인물 그림을 불러오는 중… {_loaded}/{ChessData.Units.Length}";

    /// <summary>모든 유닛의 그림을 뒤에서 읽는다 — 파트1 그림이 없으면 대신할 파트2 인물로.</summary>
    internal void Load()
    {
        if (_loading is { IsFaulted: false }) return;
        _loading = Task.Run(() =>
        {
            foreach (var def in ChessData.Units)
            {
                var sprite = host.TowerDef.LoadSprite(def.Chr);
                int chr = def.Chr;
                if (sprite == null && def.Fallback != def.Chr) (sprite, chr) = (host.TowerDef.LoadSprite(def.Fallback), def.Fallback);
                _sprites[def.Chr] = (sprite, chr);
                if (sprite != null)
                {
                    int action = Attack(def).Action;
                    host.PreloadSounds([.. new[] { Facing.Left, Facing.Up, Facing.Down }.Select(f => sprite.Clip(action, f)).Where(c => c != null).SelectMany(c => c!.Sounds.Select(x => x.Sound))]);
                }
                Interlocked.Increment(ref _loaded);
            }
        });
    }

    /// <summary>그 유닛의 기본 공격 — 실제로 선 인물(대신 선 파트2 인물일 수 있다)의 것. 동작이 없으면 가진 동작으로.</summary>
    internal (int Action, Part1Skill.BasicStyle Style, int AttackId) Attack(ChessUnitDef def)
    {
        var (sprite, chr) = _sprites.GetValueOrDefault(def.Chr, (null, def.Chr));
        bool yoyo = def.Weapon == "Yoyo";
        var atk = host.TowerDef.AttackOf(new TdTowerDef(chr, def.Name, yoyo ? TdWeapon.Sword : Enum.Parse<TdWeapon>(def.Weapon), 0));
        if (yoyo) atk.Style = Part1Skill.BasicStyle.Throw;   // 요요는 근접 동작(8)으로 던진다 — 쏘기 동작(9)은 제자리에서 돌리는 그림이다
        int plain = yoyo || atk.Style == Part1Skill.BasicStyle.Melee ? 8 : 9;
        if (!TowerDefenseScene.HasAction(sprite, atk.Action))
            atk.Action = TowerDefenseScene.HasAction(sprite, plain) ? plain : TowerDefenseScene.HasAction(sprite, 8) ? 8 : ObsMotionTable.ActionStand;
        return atk;
    }

    /// <summary>공격 모션의 길이와 타격 키까지의 시간(초) — 타격 키가 없으면 첫 소리 키, 그것도 없으면 절반.</summary>
    internal (double Length, double Hit) Timing(ChessUnitDef def, Facing facing)
    {
        var sprite = _sprites.GetValueOrDefault(def.Chr).Sprite;
        int action = Attack(def).Action;
        double len = sprite?.ActionSeconds(action, facing) ?? 0;
        if (len <= 0) len = 0.5;
        var clip = sprite?.Clip(action, facing);
        double hit = clip is { Hits.Count: > 0 } ? clip.Hits[0].Start / TicksPerSecond : clip is { Sounds.Count: > 0 } ? clip.Sounds[0].Start / TicksPerSecond : len * 0.5;
        return (len, Math.Clamp(hit, 0.05, len));
    }

    /// <summary>인물 한 컷 — 그린 컷의 윗끝(y). 그림이 없으면 이름을 쓴다.</summary>
    internal int Draw(ChessUnitDef def, int action, Facing facing, double seconds, bool loop, int sx, int sy, double fade = 1)
    {
        if (_sprites.GetValueOrDefault(def.Chr).Sprite is { } s) return host.TowerDef.DrawSprite(s, action, facing, seconds, loop, sx, sy, fade);
        host.FillRect(sx - 12, sy - 28, 24, 28, 0xA0203050);
        host.TowerDef.Outlined(def.Name.Length > 3 ? def.Name[..3] : def.Name, sx - 14, sy - 22, 0xFFFFFFFF, 10);
        return sy - 40;
    }

    // ── 소리 ──

    internal void AttackSounds(ChessUnitDef def, Facing facing, float x, double rate) => Queue(_sprites.GetValueOrDefault(def.Chr).Sprite?.Clip(Attack(def).Action, facing), x, rate);

    private void Queue(ObsMotionClip? clip, float x, double rate)
    {
        if (clip == null) return;
        foreach (var (start, sound) in clip.Sounds) host._pendingSounds.Add((host._lastTime + start / TicksPerSecond / rate, sound, x));
    }

    private void Obs(int part1Obs, int motion, float x) => Queue(host.UiFor(Part1Game.ObsBase + part1Obs)?.Clip(motion), x, 1);
    private void Sound(int part1Sound, float x) => host._pendingSounds.Add((host._lastTime, Part1Game.ObsBase + part1Sound, x));

    /// <summary>탄이 나갈 때 — 활시위 · 마법 소리(타워 디펜스와 같다).</summary>
    internal void ShootSound(ChessUnitDef def, float x)
    {
        var (_, style, id) = Attack(def);
        if (style == Part1Skill.BasicStyle.Arrow) { Obs(56, 1, x); Obs(793, 4, x); }
        else if (style == Part1Skill.BasicStyle.Missile) Sound(TowerDefenseScene.MissileParts(id).Sound, x);
        else if (style == Part1Skill.BasicStyle.Beam) Obs(505, 9, x);
    }

    /// <summary>기술이 터지는 그림(파트1 Obs) — 마법은 그 갈래의 터짐, 나머지는 0(타격 그림).</summary>
    internal int BurstObs(ChessUnitDef def) => def.Class == ChessClass.Mage ? TowerDefenseScene.MissileParts(Attack(def).AttackId).Burst : 0;

    internal void SkillSound(ChessUnitDef def, float x)
    {
        if (BurstObs(def) is > 0 and var obs) Obs(obs, 0, x); else Obs(183, 0, x);
    }

    internal uint ShotColor(ChessUnitDef def)
    {
        var (_, style, id) = Attack(def);
        return style == Part1Skill.BasicStyle.Beam ? 0xFF80FFFF : TowerDefenseScene.ShotColorOf(style, id);
    }
}
