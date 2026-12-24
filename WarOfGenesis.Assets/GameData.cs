using System.IO;

namespace WarOfGenesis.Assets;

/// <summary>
/// 게임 자료 파일 읽기 — 게임 폴더(낱장 우선, 없으면 <c>.idx/.pak</c> 에서 메모리로)나 저장소 <c>assets/data</c>
/// (폴더 구조를 그대로 둔 낱장들) 어느 쪽에서든 <c>(폴더, 파일)</c> 로 꺼낸다. 게임 폴더에는 쓰지 않는다.
/// </summary>
public sealed class GameFiles
{
    private readonly string _root;
    private readonly bool _pak;
    private readonly Dictionary<string, Dictionary<string, (string Pak, int Start, int End)>> _index = [];

    private GameFiles(string root, bool pak) { _root = root; _pak = pak; }

    public static GameFiles FromGameRoot(string root) => new(root, pak: true);
    public static GameFiles FromFolder(string folder) => new(folder, pak: false);

    public byte[]? Read(string folder, string name) => ReadCore(folder, name, int.MaxValue);

    /// <summary>파일 앞 <paramref name="count"/> 바이트까지만 읽는다(머리만 볼 때 — 목록을 채울 때 쓴다).</summary>
    public byte[]? ReadHead(string folder, string name, int count) => ReadCore(folder, name, count);

    /// <summary>낱장으로 놓여 있으면 그 자리 — 묶음(<c>.pak</c>) 안에만 있거나 없으면 null.</summary>
    public string? LoosePath(string folder, string name) =>
        Path.Combine(_root, folder, name) is var loose && File.Exists(loose) ? loose : null;

    /// <summary>
    /// 그 파일이 디스크의 어디에 있나 — 낱장이면 (그 파일, 0, 크기), 묶음 안이면 (그 <c>.pak</c>, 시작, 길이). 없으면 null.
    /// 큰 파일(원본 영상 <c>Mov\NNNN.mov</c>)을 메모리에 다 올리지 않고 그 자리에서 읽을 때 쓴다(<see cref="BinkMovie.Open"/>).
    /// </summary>
    public (string Path, long Offset, long Length)? FindRange(string folder, string name)
    {
        string loose = Path.Combine(_root, folder, name);
        if (File.Exists(loose)) return (loose, 0, new FileInfo(loose).Length);
        if (!_pak || !IndexOf(folder).TryGetValue(name, out var ent)) return null;
        string pak = Path.Combine(_root, folder, ent.Pak);
        return File.Exists(pak) ? (pak, ent.Start, ent.End - ent.Start + 1L) : null;
    }

    /// <summary>폴더에 든 파일 이름과 크기 — 낱장과 <c>.idx</c> 색인을 합친 것(같은 이름이면 낱장 크기).</summary>
    public IReadOnlyDictionary<string, long> List(string folder, string extension)
    {
        var result = new SortedDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (_pak)
            foreach (var (fn, ent) in IndexOf(folder))
                if (fn.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) result[fn] = ent.End - ent.Start + 1;
        string dir = Path.Combine(_root, folder);
        if (Directory.Exists(dir))
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*" + extension)) result[f.Name] = f.Length;
        return result;
    }

    private byte[]? ReadCore(string folder, string name, int maxBytes)
    {
        string loose = Path.Combine(_root, folder, name);
        if (File.Exists(loose))
        {
            if (!_pak) AssetTrace.Note($"data/{folder}/{name}");
            if (maxBytes == int.MaxValue) return File.ReadAllBytes(loose);
            using var lf = File.OpenRead(loose);
            var head = new byte[(int)Math.Min(maxBytes, lf.Length)];
            lf.ReadExactly(head);
            return head;
        }
        if (!_pak) return null;

        if (!IndexOf(folder).TryGetValue(name, out var ent)) return null;
        using var f = File.OpenRead(Path.Combine(_root, folder, ent.Pak));
        f.Seek(ent.Start, SeekOrigin.Begin);
        var buf = new byte[Math.Min(ent.End - ent.Start + 1, maxBytes)];
        f.ReadExactly(buf);
        return buf;
    }

    private Dictionary<string, (string Pak, int Start, int End)> IndexOf(string folder)
    {
        lock (_index)
        {
            if (_index.TryGetValue(folder, out var map)) return map;
            map = new(StringComparer.OrdinalIgnoreCase);
            string dir = Path.Combine(_root, folder);
            if (Directory.Exists(dir))
            {
                foreach (var idx in Directory.EnumerateFiles(dir, "*.idx"))
                {
                    byte[] d = File.ReadAllBytes(idx);
                    int total = (int)(BitConverter.ToUInt32(d, 0) / 0x10000);
                    for (int i = 0, o = 6; i < total && o + 36 <= d.Length; i++, o += 36)
                    {
                        string fn = XorName(d, o + 14, 9), pak = XorName(d, o + 23, 13);
                        map[fn] = (pak, (int)BitConverter.ToUInt32(d, o + 2), (int)BitConverter.ToUInt32(d, o + 8));
                    }
                }
            }
            _index[folder] = map;
            return map;
        }
    }

    private static string XorName(byte[] d, int o, int n)
    {
        var bytes = new List<byte>();
        for (int i = 0; i < n; i++)
        {
            byte b = (byte)(d[o + i] ^ 0xFF);
            if (b == 0) break;
            bytes.Add(b);
        }
        return System.Text.Encoding.ASCII.GetString([.. bytes]);
    }
}

/// <summary><c>Chr/NNNN.chr</c> 90바이트 전체 (<c>CChr.Load 0x10031530</c> 읽는 순서).</summary>
public sealed record CharacterData(
    int Code, ushort NameId, ushort Name2Id, ushort SpriteId, ushort FaceId, ushort TitleId,
    byte Body, ushort JobId, ushort BasicWorkId, ushort Level, uint Lp,
    ushort Psy, ushort Tp, ushort TpDivisor, ushort Ctp, ushort Dep, ushort Dex,
    ushort[] Items, (ushort Ability, ushort Level)[] Abilities)
{
    /// <summary>Status 화면 "WEAPON ○○" 띠 그림(파일 40, <c>CChr+0x48</c>) — Obs 0326 모션. 0 이면 62.</summary>
    public byte WeaponBand { get; init; }

    /// <summary>무기 종류(파일 39, <c>CChr+0x4a</c>) — 무기 칸에는 이 종류 아이템만 낀다(<c>0x10032d70</c>).</summary>
    public byte WeaponType { get; init; }

    /// <summary>장착 어빌리티 칸(<c>CChr+0x142</c>, 최대 3) — 패시브(분류 3) 어빌리티 번호, 0 은 빈 칸. .chr 파일에는 없어 처음엔 비어 있다.</summary>
    public ushort[] Passives { get; init; } = [0, 0, 0];

    /// <summary>쌓인 경험치(<c>CChr+0x2e</c>) — 레벨 = 이 값 ÷ 100. .chr 파일에는 없다.</summary>
    public int CumExp { get; init; }

    /// <summary>목소리 묶음 번호(파일 6) — <c>Dat/Dmg.dat</c> 레코드(맞을 때·차례 부르는 목소리).</summary>
    public ushort VoiceSet { get; init; }

    /// <summary>큰 유닛(파일 18 = 1) — 3×3 칸이 모두 비어야 들어간다(<c>0x100d9c7d</c>). 스파이더·퉁 파오·바루스 등 11명.</summary>
    public bool Big { get; init; }

    /// <summary>이동 종류(파일 17, 메모리 +0x128) — 1 이면 걷지 않고 순간이동한다(0x10076680, ba-20 P4). 2 는 0 과 같은 걷기.</summary>
    public byte MoveKind { get; init; }

    /// <summary>EXP(<c>CChr+0x30</c>) — 어빌리티를 올리고 배우는 데 쓴다. .chr 파일에는 없다.</summary>
    public int Exp { get; init; }

    public static CharacterData? Parse(int code, byte[]? b)
    {
        if (b == null || b.Length != 90) return null;
        ushort U(int o) => BitConverter.ToUInt16(b, o);
        return new CharacterData(code, U(2), U(4), U(8), U(10), U(12), b[14], U(15), U(19), U(21), BitConverter.ToUInt32(b, 23),
            U(27), U(29), U(31), U(33), U(35), U(37),
            [.. Enumerable.Range(0, 6).Select(i => U(42 + 2 * i))],
            [.. Enumerable.Range(0, 8).Select(i => (U(56 + 4 * i), U(58 + 4 * i))).Where(a => a.Item1 != 0)])
        {
            WeaponType = b[39],
            WeaponBand = b[40],
            VoiceSet = U(6),
            Big = b[18] == 1,
            MoveKind = b[17],
        };
    }

    public int AbilityLevel(int abilityId) => Abilities.FirstOrDefault(a => a.Ability == abilityId).Level;

    /// <summary>
    /// 그 어빌리티를 <b>가지고 있나</b> — 원본은 칸이 비었는지(<c>0xff</c>)로 보지 레벨로 보지 않는다(<c>0x100324e0</c>).
    /// 레벨 0 으로 가진 것도 「가진 것」이라 다시 배울 수 없다.
    /// </summary>
    public bool HasAbility(int abilityId) => Abilities.Any(a => a.Ability == abilityId);
}

/// <summary><c>Dat/Job.dat</c> 레코드(파일 67바이트). 53 오프셋 이름 6칸 = 체질(0 무속성 … 5 메텔)별 직업 이름.</summary>
/// <param name="NeedLevel">파일 2(메모리 <c>+4</c>) — 이 직업으로 바꾸려면 있어야 하는 레벨. 전직 화면이 보는 <b>유일한</b> 조건이다(<c>0x100f9aae</c>).</param>
/// <param name="NeedAbility">파일 4(메모리 <c>+6</c>) — 3단계 직업이 요구하는 어빌리티 번호. <b>가지고만 있으면 된다</b>(<c>0x100fa1b4</c>).</param>
/// <param name="NeedAbilityLevel">파일 6(메모리 <c>+8</c>) — 자료에는 다 5 인데 <b>엔진이 한 번도 안 읽는다</b>.</param>
public sealed record JobData(int Id, ushort[] Growth, ushort[] AbilityList, ushort[] NamesByBody, ushort DescriptionId,
                             ushort NeedLevel = 0, ushort NeedAbility = 0, byte NeedAbilityLevel = 0);

/// <summary><c>Dat/Dep.dat</c> 레코드 — 직업 묶음(계열 이름, 단계, 직업 번호들).</summary>
public sealed record DepData(int Id, ushort NameId, byte Tier, ushort[] Jobs);

/// <summary>
/// <c>Dat/Sta.dat</c> 레코드(머리 6바이트 + 18바이트 × 45) — 상태이상 번호마다 아이콘과 설명글.
/// </summary>
/// <param name="Icon">
/// 파일 +2 — 상태이상 칸에 그릴 <c>Obs 0489</c> 모션 번호. <b>0 이면 빈 칸(모션 0 이 곧 「EMPTY」 판이다)</b>.
/// 번호 44·45·46(「없음」)과 30~33·37·39·48 이 0 이다.
/// </param>
/// <param name="DescriptionId">파일 +5(짝수 자리가 아니다) — 설명 TXR. 32~70 이 대부분이고 41·42·43·47 만 835·850·851·2066 이다.</param>
/// <remarks>
/// 배치는 자료로 확정했다 — 설명글이 [[분석-전투]] 의 「번호 → 뜻」 표와 한 줄도 어긋나지 않고(예: 2 = 화염, 41 = 반격),
/// 아이콘 번호 0~31 이 <c>Obs 0489</c> 의 장 번호 0~31 과 딱 맞는다. 파일 +4 한 바이트(0/1)는 아직 뜻을 모른다.
/// </remarks>
public sealed record StatusData(int Id, ushort Icon, ushort DescriptionId);

/// <summary>
/// <c>Dat/Itm.dat</c> 레코드(파일 48바이트, 메모리 56바이트). 종류 0 VES … 14 일반검, 15 대검 …
/// <para>
/// 로더 <c>0x1004b120</c> 가 칸마다 한 번씩 읽는 것을 그대로 옮겼다. 파일에는 <b>(번호, 값) 짝이 두 무리</b> 있는데 뜻이 전혀 다르다 —
/// <b>18/22/26 · 20/24/28 이 장비 보정</b>(<see cref="Bonuses"/>, 메모리 <c>+0x18</c>·<c>+0x1e</c>, 읽는 곳 <c>0x10032c60</c>)이고,
/// <b>30/34/38 · 32/36/40 이 기본공격이 거는 상태이상</b>(<see cref="AttackEffects"/>, 메모리 <c>+0x24</c>·<c>+0x2a</c>, 읽는 곳 <c>0x1007bdd1</c>)이다.
/// 무리마다 <b>셋</b>이고 값은 <b>부호 있는 수</b>다(리볼버발렌타인의 LP −10 처럼).
/// 파일 15·44 는 엔진이 한 번도 안 읽는 죽은 칸이다.
/// </para>
/// </summary>
/// <param name="Picture">
/// 파일 9 — 아이템 그림(<c>Obs 0326</c> 모션 번호). <c>0xffff</c> 면 <see cref="Type"/> 를 그림 번호로 쓴다(분석-캐릭터 "아이템 그림").
/// </param>
public sealed record ItemData(int Id, ushort NameId, uint Price, byte Type, ushort Attack, ushort Defense,
                              (ushort Stat, short Value)[] Bonuses, ushort Picture = 0xFFFF,
                              ushort UseWork = 0, ushort DescriptionId = 0, ushort Range = 0,
                              (byte Status, short Value)[]? AttackEffects = null)
{
    /// <summary>전투에서 쓸 수 있는 소모품인가 — 종류 7(캡슐)이고 쓰는 work 이 있는 것(분석-전투 「전투 중 아이템 쓰기」).</summary>
    public bool IsConsumable => Type == 7 && UseWork != 0;

    /// <summary>실제로 그릴 Obs 0326 모션 번호.</summary>
    public int PictureMotion => Picture == 0xFFFF ? Type : Picture;
}

/// <summary>
/// <c>Abi/NNNN.abi</c> 레코드(26바이트)와 레벨별 work 번호. 파일 오프셋: 6 선행1·8 그 레벨, 9 선행2·11 그 레벨,
/// 12 분류(0 전투 밖, 1 전투, 2 군단기, 3 패시브), 18·20·22 목록 아이콘(A·B·C), 24 설명 TXR.
/// </summary>
/// <param name="IconSide">18(메모리 +0x16) 아이콘 색 무리 — 0 아군(파랑)·1 적(빨강)·2 피아무관(금색). 0xFFFF 면 아이콘 없음. 색 뜻은 가설.</param>
/// <param name="IconArea">20(+0x18) 0 단일·1 광역 — 가설.</param>
/// <param name="IconKind">22(+0x1a) 0 攻·1 回·2 異·3 軍(군단기, 확정)·4 必.</param>
public sealed record AbilityData(int Id, ushort NameId, ushort MaxLevel, Dictionary<int, int> WorkByLevel,
                                 ushort Prereq1 = 0, byte Prereq1Level = 0, ushort Prereq2 = 0, byte Prereq2Level = 0,
                                 byte Category = 0, ushort DescriptionId = 0,
                                 ushort IconSide = 0xFFFF, ushort IconArea = 0, ushort IconKind = 0)
{
    public bool IsPassive => Category == 3;

    /// <summary>
    /// 그 레벨의 work — 없으면 그 밑 가장 가까운 레벨 것. 편집기에서 레벨을 지워 최대 레벨이 줄면 저장된 인물의 레벨이 최대보다 클 수 있다.
    /// </summary>
    public bool TryWorkAt(int level, out int workId)
    {
        if (WorkByLevel.TryGetValue(level, out workId)) return true;
        var below = WorkByLevel.Keys.Where(k => k <= level).DefaultIfEmpty(0).Max();
        return WorkByLevel.TryGetValue(below, out workId);
    }

    /// <summary>목록 왼쪽 아이콘(종류) — Obs 0488 모션 <c>A×10 + C</c>. 아이콘이 없으면 −1.</summary>
    public int IconKindMotion => IconSide == 0xFFFF ? -1 : IconSide * 10 + IconKind;

    /// <summary>목록 오른쪽 아이콘(대상) — Obs 0488 모션 <c>A×10 + B + 5</c>. 아이콘이 없으면 −1.</summary>
    public int IconTargetMotion => IconSide == 0xFFFF ? -1 : IconSide * 10 + IconArea + 5;
}

/// <summary>
/// <c>Dat/NNNN.att</c> work 레코드(62바이트) 중 쓰는 칸. 이름 옆은 메모리 칸(파일 오프셋).
/// </summary>
/// <param name="RangeKind">+0x8(6) 사거리 종류 — 0 없음, 1·3 자기 값, <b>2 무기 사거리</b>(Itm 파일 16 ×4), 4 무기 + 자기 값.</param>
/// <param name="HeightRange">+0xf(12) 사거리 거리에 높이 차를 더한다.</param>
/// <param name="Sight">+0x10(13) 시야 — 사이에 더 높은 칸이 있으면 못 겨눈다.</param>
/// <param name="SameHeightRange">+0x11(14) 같은 높이 칸만.</param>
/// <param name="HeightGraded">+0x12(15) 높이 차등 — 올려치기 +3/층, 내려치기 −2/층(끄면 +2×|층차|).</param>
/// <param name="HeightArea">+0x16(19) 효과 범위 거리에 높이 차를 더한다.</param>
/// <param name="SameHeightArea">+0x18(21) 효과 범위: 같은 높이 칸만.</param>
/// <param name="RangeShape">+0x7(5) 사거리 모양 1~9 — 1 마름모, 2 십자, 3 부채꼴, 4 화면 전체, 5 직선, 6 폭3 줄, 7 폭5 줄, 8 대각선 X, 9 45° 삼각형. 0 = 자기 자리.</param>
/// <param name="RangeMin">+0xa(7) 사거리 최소 — <b>4분의 1칸 단위</b>(로더: 값 ? 값×4−3 : 0).</param>
/// <param name="RangeMax">+0xc(9) 사거리 최대 — 4분의 1칸 단위(로더: 값×4). 한 칸 = 4.</param>
/// <param name="TargetMode">+0x13(16) 대상 방식 — 0·2 자기 자리, 1 적, 3·6 아무 칸, 4 아군, 5 아무 유닛, 7 빈 칸, 8 오브젝트.</param>
/// <param name="AreaShape">+0x14(17) 효과 범위 모양 1~9(사거리와 같은 표).</param>
/// <param name="AreaArg">+0x1a(22) 효과 범위 최대 — 칸 수(거리로는 ×4).</param>
/// <param name="AreaMin">+0x1c(24) 효과 범위 최소 — c×(4c−3).</param>
/// <param name="AreaMode">+0x1e(26) 효과 범위 안에서 누구를 맞히나(대상 방식과 같은 값).</param>
/// <param name="Kind">+0x1f(27) 0 피해, 1·5 회복, 2·3 보조(HP 변화 없음), 4 오브젝트.</param>
/// <param name="Power">+0x2a(37) 피해면 공격력 ×(200+값)/2000, 회복이면 최대 HP %.</param>
/// <param name="Accuracy">+0x2c(39) 명중 바탕.</param>
/// <param name="Critical">+0x2d(40) 치명 확률 − 1 (%).</param>
/// <param name="HpFactor">+0x2e(41) TP 비용 체질 항.</param>
/// <param name="ExpCost">+0x30(43) 다음 레벨 EXP.</param>
/// <param name="TpBase">+0x32(45) TP 비용.</param>
/// <param name="SoulBase">+0x34(47) SOUL 비용.</param>
/// <param name="MinTargets">+0x3d(55) AI 가 쓸 만하다고 보는 최소 대상 수 − 1(분석-전투 ba-11).</param>
/// <param name="AiCriterion">+0x3e(56) AI 의 칸 점수 기준: 값&gt;&gt;1 = 0 현재HP·1 SOUL·2 ATK·3 TP·4 RDP·5 ACR·6 잃은HP·7 세력점수·8 위험도, 짝수 = 최댓값·홀수 = 최솟값.</param>
/// <param name="Prepare">+0x3f(57) 준비 동작 종류.</param>
/// <param name="Bonuses">+0x20/+0x24 … (파일 28/29, 31/32, 34/35) (능력치 번호, 값) 세 짝 — 패시브 보너스(<c>0x10032af0</c>).</param>
public sealed record WorkData(int Id, ushort AbilityId, byte Level, byte RangeShape, ushort RangeMin, ushort RangeMax,
                              byte TargetMode, byte AreaShape, short AreaArg, byte Kind, short Power, byte Accuracy, byte Critical,
                              ushort HpFactor, ushort ExpCost, ushort TpBase, ushort SoulBase, byte MinTargets, byte AiCriterion, byte Prepare,
                              (byte Stat, short Value)[] Bonuses, int AreaMin = 0, byte AreaMode = 0,
                              byte RangeKind = 0, byte HeightRange = 0, byte Sight = 0, byte SameHeightRange = 0,
                              byte HeightGraded = 0, byte HeightArea = 0, byte SameHeightArea = 0, byte SoulSpend = 0,
                              byte FollowersJoin = 1, byte AiSide = 1,
                              byte TintMode = 0, byte TintLevel = 0)
{
    /// <summary>AI 가 세는 대상 편(메모리 <c>+0x3c</c>, 파일 54) — 1 적 · 4 아군 · 2 자기. 종류 3(보조) 이득 판정이 이것으로 갈린다(<c>0x1005c766</c>).</summary>
    public int AiTargetSide => AiSide;

    /// <summary>군단 부하가 따라 치나(메모리 <c>+0x41</c>, 파일 59) — 0 이면 대장 혼자 쓴다(<c>0x1005fd00</c>). 피해 work 469개가 0 이다.</summary>
    public bool FollowersAct => FollowersJoin != 0;

    public bool IsDamage => Kind == 0;
    public bool IsHeal => Kind is 1 or 5;

    /// <summary>겨냥 없이 자기 자리에 쓰는 work(모드 0·2) — 크래쉬 봄처럼 자기를 가운데로 터진다.</summary>
    public bool SelfCentred => TargetMode is 0 or 2;

    /// <summary>사거리 최소·최대(4분의 1칸)로 고친 값.</summary>
    public int RangeMinQuarters => RangeMin == 0 ? 0 : RangeMin * 4 - 3;
    public int RangeMaxQuarters => RangeMax * 4;

    /// <summary>효과 범위 최대·최소(4분의 1칸).</summary>
    public int AreaMaxQuarters => AreaArg * 4;
    public int AreaMinQuarters => AreaMin * (4 * AreaMin - 3);
}

/// <summary>
/// 캐릭터 화면에 필요한 게임 표 묶음 — 텍스트(TXR), 직업·계열·아이템·어빌리티·work·수치(Num) — 와 능력치 식.
/// </summary>
/// <remarks>
/// 식은 <c>G3PartII.dll</c> 에서 옮겼다(옵시디안 분석-캐릭터·분석-전투). 파일 기본값 + 장비 보너스 + 장착 어빌리티(패시브) 보너스까지다.
/// 전투 유닛 쪽 버프(+0x4c8 …)는 넣지 않았다.
/// </remarks>
public sealed class GameDatabase
{
    public TxrTable Text { get; }
    public IReadOnlyDictionary<int, JobData> Jobs { get; }
    public IReadOnlyList<DepData> Deps { get; }
    public IReadOnlyDictionary<int, ItemData> Items { get; }
    public IReadOnlyDictionary<int, AbilityData> Abilities { get; }
    public IReadOnlyDictionary<int, WorkData> Works { get; private set; }
    public IReadOnlyDictionary<int, int> Num { get; }
    /// <summary><c>Dat/Sta.dat</c> — 상태이상 번호 → 아이콘·설명.</summary>
    public IReadOnlyDictionary<int, StatusData> Statuses { get; }
    /// <summary><c>Dat/Lev.dat</c> — 레벨마다 붙는 성장률(%). 색인은 레벨−1.</summary>
    public IReadOnlyList<LevelGrowth> LevelGrowth => _levelGrowth ??= WarOfGenesis.Assets.LevelGrowth.Parse(_files.Read("Dat", "Lev.dat"));

    /// <summary><c>Dat/0002.nch</c> — 파티 레벨 성장을 안 받는 Chr 번호들.</summary>
    public IReadOnlySet<int> LevelExempt => _levelExempt ??= WarOfGenesis.Assets.LevelGrowth.ParseExempt(_files.Read("Dat", "0002.nch"));

    private IReadOnlyList<LevelGrowth>? _levelGrowth;
    private HashSet<int>? _levelExempt;

    /// <summary>이 표들을 읽은 자료 묶음 — 다른 파일(Dmg.dat 등)을 더 읽을 때 쓴다.</summary>
    public GameFiles Files => _files;

    private readonly GameFiles _files;

    private GameDatabase(GameFiles files, TxrTable text, Dictionary<int, JobData> jobs, List<DepData> deps,
                         Dictionary<int, ItemData> items, Dictionary<int, AbilityData> abilities,
                         Dictionary<int, WorkData> works, Dictionary<int, int> num,
                         Dictionary<int, StatusData> statuses)
    {
        _files = files; Text = text; Jobs = jobs; Deps = deps; Items = items; Abilities = abilities; Works = works; Num = num;
        Statuses = statuses;
    }

    public static readonly int[] WorkFiles = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12];
    public static readonly int[] AbilityFiles = [12, 14, 15, 16, 17, 18, 19, 20, 26];

    public static GameDatabase Load(GameFiles files)
    {
        byte[] Need(string folder, string name) =>
            files.Read(folder, name) ?? throw new FileNotFoundException($"{folder}\\{name} 을(를) 못 찾았습니다.");

        var text = TxrTable.Parse(Need("TXR", "Txr.dat"));

        var jobs = new Dictionary<int, JobData>();
        byte[] d = Need("Dat", "Job.dat");
        for (int i = 0, n = U16(d, 2), o = 6; i < n; i++, o += 67)
            jobs[U16(d, o)] = new JobData(U16(d, o), Words(d, o + 7, 12), Words(d, o + 31, 11), Words(d, o + 53, 6), U16(d, o + 65),
                                          U16(d, o + 2), U16(d, o + 4), d[o + 6]);
        // 저장소 assets/data/jobs(계열 × 형마다 공통 어빌리티 목록 + 단계별 칸, JobBook)가 있으면 그것이 이긴다 — Job.dat 은 그 없을 때의 바탕.
        foreach (var job in JobBook.Load(files).SelectMany(JobBook.Expand)) jobs[job.Id] = job;

        var deps = new List<DepData>();
        d = Need("Dat", "Dep.dat");
        for (int i = 0, n = U16(d, 4), o = 6; i < n; i++, o += 33)
            deps.Add(new DepData(U16(d, o), U16(d, o + 2), d[o + 4],
                [.. Enumerable.Range(0, 7).Select(k => U16(d, o + 5 + 4 * k)).Where(v => v != 0)]));

        // 아이템 — 원본 Itm.dat 에 편집기가 고친 것(assets/data/items/*.json)을 얹는다.
        var items = ItemBook.LoadAll(files);

        // work — 저장소 assets/data/skills(어빌리티마다 공통 정의 + 레벨별 칸, SkillBook)가 있으면 거기서, 없으면(게임 폴더) .att 에서.
        var works = new Dictionary<int, WorkData>();
        var skills = SkillBook.Load(files);
        Part1SkillBook.AddTo(skills);   // 스킬 파일 없는 파트1 어빌리티도(파트1 폴더가 있으면)
        var descriptions = DescriptionsOf(skills);
        if (skills.Count > 0)
            foreach (var (id, record) in skills.SelectMany(SkillBook.Expand)) works[id] = ParseWork(record, 0);
        else
            foreach (int f in WorkFiles)
            {
                if (files.Read("Dat", $"{f:D4}.att") is not { } a) continue;
                for (int i = 0, n = U16(a, 2), o = 6; i < n; i++, o += 62) works[U16(a, o)] = ParseWork(a, o);
            }

        var abilities = new Dictionary<int, AbilityData>();
        foreach (int f in AbilityFiles)
        {
            if (files.Read("Abi", $"{f:D4}.abi") is not { } a) continue;
            for (int i = 0, n = U16(a, 2), o = 6; i < n; i++, o += 26)
                abilities[U16(a, o)] = new AbilityData(U16(a, o), U16(a, o + 2), U16(a, o + 4), [],
                                                       U16(a, o + 6), a[o + 8], U16(a, o + 9), a[o + 11], a[o + 12], U16(a, o + 24),
                                                       U16(a, o + 18), U16(a, o + 20), U16(a, o + 22));
        }
        // 파이널 버스터(90)의 선행 1 이 원본 .abi 에서 자기 자신(Lv10)이라 영영 못 배운다 — 게임 설명 글(TXR 2064 「엘레멘탈 버스터 lv10
        // (카운터 블레이드 lv10) 필요」)대로 엘레맨탈 버스터(80)로 바로잡는다(버그 리포트 #186).
        if (abilities.TryGetValue(90, out var finalBuster) && finalBuster.Prereq1 == 90) abilities[90] = finalBuster with { Prereq1 = 80 };
        AddNewAbilities(abilities, skills, text);
        foreach (var w in works.Values)
            if (w.AbilityId != 0 && w.Level != 0 && abilities.TryGetValue(w.AbilityId, out var ab))
                ab.WorkByLevel[w.Level] = w.Id;
        ApplyMaxLevels(abilities, skills);

        var num = new Dictionary<int, int>();
        d = Need("Dat", "Num.dat");
        for (int i = 0, n = U16(d, 2), o = 6; i < n; i++, o += 6)
            num[U16(d, o)] = BitConverter.ToInt32(d, o + 2);

        // 상태이상 표 — 머리 6바이트 + 18바이트 레코드. 아이콘(+2)은 Obs 0489 모션, 설명(+5)은 TXR 이다.
        var statuses = new Dictionary<int, StatusData>();
        d = Need("Dat", "Sta.dat");
        for (int i = 0, n = U16(d, 2), o = 6; i < n && o + 18 <= d.Length; i++, o += 18)
            statuses[U16(d, o)] = new StatusData(U16(d, o), U16(d, o + 2), U16(d, o + 5));

        return new GameDatabase(files, text, jobs, deps, items, abilities, works, num, statuses) { _descriptions = descriptions, _hidden = HiddenOf(skills) };
    }

    /// <summary>work 레코드 62바이트(<paramref name="o"/> 부터) 하나 — <c>.att</c> 에서도, <see cref="SkillBook.Expand"/> 가 펼친 것에서도 같은 식으로 읽는다.</summary>
    public static WorkData ParseWork(byte[] a, int o) =>
        new(U16(a, o), U16(a, o + 2), a[o + 4], a[o + 5], U16(a, o + 7), U16(a, o + 9),
            a[o + 16], a[o + 17], (short)U16(a, o + 22), a[o + 27], (short)U16(a, o + 37), a[o + 39], a[o + 40],
            U16(a, o + 41), U16(a, o + 43), U16(a, o + 45), U16(a, o + 47), a[o + 55], a[o + 56], a[o + 57],
            [.. new[] { 28, 31, 34 }.Select(k => (a[o + k], (short)U16(a, o + k + 1))).Where(p => p.Item1 != 0)],
            U16(a, o + 24), a[o + 26],
            a[o + 6], a[o + 12], a[o + 13], a[o + 14], a[o + 15], a[o + 19], a[o + 21], a[o + 49], a[o + 59], a[o + 54],
            a[o + 52], a[o + 53]);   // 맵 물들이기 방식·세기(메모리 +0x3a·+0x3b, ba-20 P2)

    /// <summary>스킬 파일이 덮어쓴 어빌리티 설명(어빌리티 번호 → 글). 비어 있으면 원본 TXR 을 쓴다.</summary>
    private Dictionary<int, string> _descriptions = [];

    /// <summary>
    /// 켜 둔 자료 모드 이름들(<c>assets/data/mods/이름</c>) — 게임이 모드 창의 값으로 채우고 <see cref="ReloadSkills"/> 로 반영한다.
    /// 편집기는 비워 둔다(바탕 자료만 고친다).
    /// </summary>
    public static HashSet<string> DataMods { get; } = [];

    private HashSet<int> _hidden = [];

    private static HashSet<int> HiddenOf(List<SkillFile> skills) => [.. skills.Where(s => s.Hidden && s.Ability > 0).Select(s => s.Ability)];

    /// <summary>없앤 어빌리티인가(스킬 파일의 <c>hidden</c>) — 이미 배운 인물의 목록에서 숨긴다. 적 · 사건이 쓰는 것은 막지 않는다.</summary>
    public bool IsHidden(int abilityId) => _hidden.Contains(abilityId);

    private static Dictionary<int, string> DescriptionsOf(List<SkillFile> skills) =>
        skills.Where(s => s.Ability > 0 && s.Description.Length > 0).GroupBy(s => s.Ability).ToDictionary(g => g.Key, g => g.First().Description);

    /// <summary>어빌리티 설명 — 스킬 파일의 <c>description</c> 이 있으면 그것, 없으면 원본(<c>.abi</c> <c>+0x1c</c> TXR).</summary>
    public string AbilityDescription(AbilityData ab) => _descriptions.TryGetValue(ab.Id, out var d) ? d : T(ab.DescriptionId);

    /// <summary>
    /// 스킬 파일(<c>assets/data/skills</c>)을 다시 읽어 work 표와 어빌리티의 레벨 → work 짝을 새로 채운다 — 편집기에서 고친 것을
    /// 게임을 끄지 않고 반영할 때 쓴다(게임 메뉴 개발 > 어빌리티 반영). 스킬 파일이 없으면(원본 .att) 아무것도 안 하고 0 을 돌려준다.
    /// </summary>
    public int ReloadSkills()
    {
        var skills = SkillBook.Load(_files);
        Part1SkillBook.AddTo(skills);
        if (skills.Count == 0) return 0;
        var works = new Dictionary<int, WorkData>();
        foreach (var (id, record) in skills.SelectMany(SkillBook.Expand)) works[id] = ParseWork(record, 0);
        if (Abilities is Dictionary<int, AbilityData> known) AddNewAbilities(known, skills, Text);
        foreach (var ab in Abilities.Values) ab.WorkByLevel.Clear();
        foreach (var w in works.Values)
            if (w.AbilityId != 0 && w.Level != 0 && Abilities.TryGetValue(w.AbilityId, out var ab))
                ab.WorkByLevel[w.Level] = w.Id;
        // 최대 레벨·아이콘 — 원본(.abi +4, +0x16/+0x18/+0x1a)으로 되돌린 뒤 스킬 파일의 덮어쓰기(maxLevel·icon*)를 얹는다.
        if (Abilities is Dictionary<int, AbilityData> abilities)
        {
            foreach (int f in AbilityFiles)
            {
                if (_files.Read("Abi", $"{f:D4}.abi") is not { } a) continue;
                for (int i = 0, n = U16(a, 2), o = 6; i < n; i++, o += 26)
                    if (abilities.TryGetValue(U16(a, o), out var ab))
                        abilities[ab.Id] = ab with { MaxLevel = U16(a, o + 4), IconSide = U16(a, o + 18), IconArea = U16(a, o + 20), IconKind = U16(a, o + 22) };
            }
            ApplyMaxLevels(abilities, skills);
        }
        Works = works;
        _descriptions = DescriptionsOf(skills);
        _hidden = HiddenOf(skills);
        // 체질(직업)별 배울 수 있는 어빌리티(assets/data/jobs)도 다시 읽는다 — 편집기에서 빼고 저장해도 게임을 켜 둔 채면
        // 어빌리티 반영이 직업을 안 읽어 그대로 배울 수 있게 보였다(사용자 보고: 체질에서 어빌리티 빼기가 안 된다).
        if (Jobs is Dictionary<int, JobData> jobs)
            foreach (var job in JobBook.Load(_files).SelectMany(JobBook.Expand)) jobs[job.Id] = job;
        return skills.Count;
    }

    /// <summary>
    /// 원본 <c>.abi</c> 에 없는 어빌리티 번호의 스킬 파일 — 그 파일의 이름으로 새 어빌리티를 만든다(전투 갈래 1). 파트1 의 검 기술
    /// (블리자드 스탐 20097 · 설화난영참 20099, 사용자 요청 menu-85)처럼 원본에 없던 것을 스킬 파일 하나로 더한다.
    /// 아이콘을 안 적었으면 <see cref="NewAbilityIconFrom"/> 의 것을 빌린다.
    /// </summary>
    private static void AddNewAbilities(Dictionary<int, AbilityData> abilities, List<SkillFile> skills, TxrTable text)
    {
        var icon = abilities.GetValueOrDefault(NewAbilityIconFrom);
        foreach (var s in skills)
            if (s.Ability > 0 && s.Name.Length > 0 && !abilities.ContainsKey(s.Ability))
                abilities[s.Ability] = new AbilityData(s.Ability, text.AddText(s.Name), (ushort)Math.Max(1, s.MaxLevel), [], Category: 1,
                                                       IconSide: icon?.IconSide ?? 0xFFFF, IconArea: icon?.IconArea ?? 0, IconKind: icon?.IconKind ?? 0);
    }

    /// <summary>새로 만든 어빌리티가 아이콘을 빌리는 어빌리티 — 나인 크루세이더(검 필살기).</summary>
    private const int NewAbilityIconFrom = 139;

    /// <summary>
    /// 스킬 파일의 <c>maxLevel</c>(0 이 아니면)·<c>iconSide/iconArea/iconKind</c>(−1 이 아니면)로 어빌리티를 덮는다 — <c>.abi</c> 파일은 안 고친다(사용자 요청).
    /// 편집기에서 레벨 줄을 지우면 maxLevel 이, 아이콘을 고르면 icon* 이 적힌다.
    /// </summary>
    private static void ApplyMaxLevels(Dictionary<int, AbilityData> abilities, List<SkillFile> skills)
    {
        foreach (var s in skills)
        {
            if (s.Ability <= 0 || !abilities.TryGetValue(s.Ability, out var ab)) continue;
            abilities[s.Ability] = ab with
            {
                MaxLevel = s.MaxLevel > 0 ? (ushort)s.MaxLevel : ab.MaxLevel,
                IconSide = s.IconSide >= 0 ? (ushort)s.IconSide : ab.IconSide,
                IconArea = s.IconArea >= 0 ? (ushort)s.IconArea : ab.IconArea,
                IconKind = s.IconKind >= 0 ? (ushort)s.IconKind : ab.IconKind,
            };
        }
    }

    public CharacterData? Character(int code)
    {
        // 파트1 인물(Chr 20000 + 파트1 번호) — 사용자의 파트1 폴더에서 읽어 파트2 꼴로 바꾼다. 자주 불리므로 한 번 만든 것을 둔다.
        if (code >= Part1Game.ChrBase)
        {
            lock (_part1Characters)
            {
                if (!_part1Characters.TryGetValue(code, out var made))
                {
                    var chr = Part1Chr.Load(code - Part1Game.ChrBase) is { } loaded ? Part1Growth?.Invoke(loaded) ?? loaded : null;
                    ushort nameId = (ushort)Math.Min(ushort.MaxValue, Part1Game.NameTextBase + code - Part1Game.ChrBase);
                    if (chr != null) _part1Names[nameId] = chr.Name;
                    // 기본 공격 — 인물 칸 9 의 Attack(없으면 무기 갈래의 것). 멀리 닿는 것(사거리 갈래 2 무기 사거리, 또는 값 > 8 — 활 · 총 · 마법사의 라이트닝볼츠)은
                    // 파트2 의 쏘는 기본 공격(work 6, 동작 9 = 파트1 동작 3 원거리)을, 나머지는 살라딘의 베기를 빌린다.
                    var weapon = chr != null && chr.Equipment[0] > 0 ? Part1Item.ById(_part1Items ??= Part1Item.LoadAll(), chr.Equipment[0]) : null;
                    int basic = chr is { BasicAttackId: > 0 } ? chr.BasicAttackId : Part1Weapon.BasicAttack(weapon);
                    bool ranged = Part1Attack.ById(_part1Attacks ??= Part1Attack.LoadAll(), basic) is { } ba && (ba.RangeKind is 2 or 4 || ba.RangeValue > 8);
                    made = chr?.ToCharacterData(ranged ? Part1ShootWork : Part1BasicWork, nameId);
                    // 파트1 어빌리티 가운데 이 게임에 기술 파일이 있는 것(assets/data/skills/200NN.json — 썬더스탐 · 헬 스트라이크 · 블리자드 스탐 …)은
                    // 어빌리티 20000 + 번호로 붙인다. 살라딘은 96 헬 스트라이크를 갖고 시작한다.
                    // 목록은 원본 0x1009dda0 대로 — 직업 0 이면 배운 것 모두 · 94 면 모든 어빌리티 · 그 밖은 <b>지금 직업이 가르치는</b> 14칸 가운데 배운 것만,
                    // 그중 갈래(Abi +0x24) 1·3·5(쓰는 기술 · 초필살기 제어 · 소환 능력)만. 레벨은 쓰는 레벨(Part1Chr.EffectiveLevel — 직업 최대로 막힘).
                    // 장비가 여는 어빌리티(보정 216~238 · 249 — 앤젤 블래스 → 블래스 · M.C.디바이스 → 새틀라이트 어택)는 직업과 상관없이 덧붙인다.
                    if (made != null && chr != null)
                    {
                        var abis = _part1Abis ??= Part1Ability.LoadAll();
                        IEnumerable<int> source = chr.JobId switch
                        {
                            0 => chr.Abilities.Where(a => a.Ability > 0).Select(a => a.Ability),
                            Part1Chr.AllAbilitiesJob => abis.Select(a => a.Id),
                            _ => Part1Job.ById(Part1Tables.Jobs, chr.JobId)?.Abilities.Select(a => a.Ability).Where(id => chr.AbilityLevel(id) >= 0) ?? [],
                        };
                        var own = source.Where(id => Part1Ability.ById(abis, id)?.Kind is 1 or 3 or 5).Distinct()
                                        .Select(id => (Ability: id, Level: Math.Max(1, chr.EffectiveLevel(id)))).ToList();
                        foreach (int id in chr.Equipment.Where(e => e > 0).Select(e => Part1Item.ById(_part1Items ??= Part1Item.LoadAll(), e)).OfType<Part1Item>()
                                                  .SelectMany(i => i.Bonuses).Select(b => Part1Bonus.UnlockedAbility(b.Code)).Where(id => id > 0))
                            if (!own.Any(a => a.Ability == id)) own.Add((id, Math.Max(1, chr.EffectiveLevel(id))));
                        Part1ItemSkills(own, chr.Equipment[0], chr.Equipment[2]);
                        made = made with { Abilities = [.. own.Where(a => Abilities.ContainsKey(Part1Game.ChrBase + a.Ability))
                                                              .Select(a => ((ushort)(Part1Game.ChrBase + a.Ability), (ushort)a.Level))] };
                    }
                    // 캐릭터 에디터 「외형」이 준 파트2 목소리 묶음(파트1 인물 레코드에는 목소리 칸이 없다 — menu-97).
                    if (made != null && Part1Voice?.Invoke(code) is ushort voice and > 0) made = made with { VoiceSet = voice };
                    // 파트2 인물 모습을 입혔으면(menu-100) 그 그림 · 얼굴 — 파트1 레코드 칸에는 파트2 번호를 못 넣어 따로 받는다.
                    if (made != null && Part1Part2Look?.Invoke(code) is var (p2Sprite, p2Face))
                    {
                        if (p2Sprite > 0) made = made with { SpriteId = p2Sprite };
                        if (p2Face > 0) made = made with { FaceId = p2Face };   // 초상만 바꾼 것(menu-101)
                    }
                    _part1Characters[code] = made;
                }
                return made;
            }
        }
        var c = CharacterData.Parse(code, _files.Read("Chr", $"{code:D4}.chr"));
        return c != null && CharacterEdits.TryGetValue(code, out var edit) ? edit(c) : c;
    }

    private readonly Dictionary<int, CharacterData?> _part1Characters = [];

    /// <summary>파트1 인물의 자란 모습(경험치 · 어빌리티 레벨)을 입힌다 — 게임이 진행에서 채운다. 바뀌면 <see cref="ForgetPart1Characters"/>.</summary>
    public Func<Part1Chr, Part1Chr>? Part1Growth { get; set; }

    /// <summary>파트1 인물(20000 + 파트1 번호)의 목소리 묶음(Dmg.dat 파트2 번호, 0 = 없음) — 게임이 진행에서 채운다. 바뀌면 <see cref="ForgetPart1Characters"/>.</summary>
    public Func<int, ushort>? Part1Voice { get; set; }

    /// <summary>파트1 인물이 입은 파트2 모습(그림 · 얼굴, 파트2 번호, 그림 0 = 없음) — 게임이 진행에서 채운다. 바뀌면 <see cref="ForgetPart1Characters"/>.</summary>
    public Func<int, (ushort Sprite, ushort Face)>? Part1Part2Look { get; set; }

    /// <summary>
    /// 파트1 글 한 줄(전투 제목 · 승패 조건 따위)에 글 번호를 준다 — 64000 위를 차례로 쓰고 같은 글은 같은 번호. <see cref="T"/> 가 돌려준다.
    /// </summary>
    public ushort Part1TextId(string text)
    {
        if (text.Length == 0) return 0;
        lock (_part1TextIds)
        {
            if (_part1TextIds.TryGetValue(text, out ushort id)) return id;
            if (_part1TextIds.Count >= ushort.MaxValue - Part1TextBase) return 0;
            id = (ushort)(Part1TextBase + _part1TextIds.Count);
            _part1TextIds[text] = id;
            _part1Names[id] = text;
            return id;
        }
    }

    private const int Part1TextBase = 64000;
    private readonly Dictionary<string, ushort> _part1TextIds = [];

    /// <summary>만들어 둔 파트1 인물을 버린다 — 자란 모습이 바뀌었을 때(레벨업 · 새 게임 · 이어 하기).</summary>
    public void ForgetPart1Characters()
    {
        lock (_part1Characters) _part1Characters.Clear();
    }

    /// <summary>
    /// 파트1 인물이 빌려 쓰는 기본 공격 — 파트2 살라딘(Chr 219)의 work 1. 파트1 기본 공격 연출을 옮기기 전까지의 자리.
    /// 번호를 박아 둔다 — 전에는 Chr 219 를 읽어 왔는데, 파트1 만 도는 판에는 Chr 자료가 없어 0 이 되어 근접 인물이 공격 범위도 공격도 없었다(사용자 제보).
    /// </summary>
    private const ushort Part1BasicWork = 1;

    /// <summary>파트1 의 활 · 총이 빌려 쓰는 쏘는 기본 공격 — 파트2 원거리 기본 work 6(동작 9).</summary>
    private const ushort Part1ShootWork = 6;
    private IReadOnlyList<Part1Item>? _part1Items;
    private IReadOnlyList<Part1Attack>? _part1Attacks;
    private IReadOnlyList<Part1Ability>? _part1Abis;

    /// <summary>
    /// 아이템이 주는 파트1 기술을 원본 규칙대로 단다 — 전투 목록(<c>0x10090c4b</c>)은 인물의 어빌리티 가운데 갈래(+0x24) 1 · 3 · 5 만 모으고(<c>0x1009dda0</c>),
    /// 갈래 3 「초필살기 제어」(120)는 갈래 2 어빌리티 가운데 <b>무기 칸(장비 0, 유닛 +0xea)</b>의 아이템이 +0x26 과 같은 첫 것 하나로
    /// (<c>0x10090c87</c>~<c>0x10090ce5</c> — 멸살지옥검 → 천지파열무 · 엑스칼리버 → 블리자드 스탐 · 지하드 → 지하드 …),
    /// 갈래 5 「소환 능력」(119)은 갈래 4 어빌리티 가운데 <b>몸 칸(장비 2, 유닛 +0xee)</b>의 옷과 같은 첫 것 하나로 바꾼다(<c>0x10090cea</c>~<c>0x10090d4c</c>).
    /// 그 기술은 배우지 않아도 레벨 1(<c>0x1009e020</c> 이 갈래 2 · 4 는 늘 1). 그래서 갈래 2 · 4 를 직접 배워 둔 것(버몬트의 96 · 97 · 바이올라의 109)은 목록에 안 나오고,
    /// 120 · 119 가 있어도 그 무기 · 옷이 없으면 없다. 갈래 1 기술(필살 6연사 · 새틀라이트 어택 · 6연사 …)은 배운 대로 그대로 나온다.
    /// </summary>
    private void Part1ItemSkills(List<(int Ability, int Level)> own, int weaponItem, int bodyItem)
    {
        var abis = _part1Abis ??= Part1Ability.LoadAll();
        own.RemoveAll(a => Part1Ability.ById(abis, a.Ability)?.Kind is 2 or 4);
        void Grant(int gate, int kind, int item)
        {
            if (item <= 0 || !own.Any(a => a.Ability == gate)) return;
            if (abis.FirstOrDefault(a => a.Kind == kind && a.ItemId == item) is { } skill) own.Add((skill.Id, 1));
        }
        Grant(FinisherAbility, 2, weaponItem);
        Grant(SummonAbility, 4, bodyItem);
    }

    /// <summary>파트1 「초필살기 제어」(Abi 120, 갈래 3) · 「소환 능력」(Abi 119, 갈래 5).</summary>
    public const int FinisherAbility = 120, SummonAbility = 119;

    /// <summary>인물 덮어쓰기 폴더(<c>assets/data/chr-edits/NNNN.json</c>) — 원본 <c>.chr</c> 은 그대로 둔다.</summary>
    public const string CharacterEditFolder = "chr-edits";

    private Dictionary<int, Func<CharacterData, CharacterData>>? _characterEdits;

    /// <summary>
    /// 인물 덮어쓰기 — <c>{ "code": 577, "faceId": 229 }</c> 처럼 바꿀 칸만 적는다(<c>faceId</c> 얼굴 Obs · <c>spriteId</c> 몸 그림 Obs).
    /// Fld 0239 의 구룡방원(Chr 577)은 원본 자료부터 얼굴이 나탈리 초상(Obs 0974)이라 대사에 나탈리가 떴다 — 다른 구룡방원(435~437)처럼 229 로 둔다(사용자 요청 mo-5).
    /// </summary>
    private Dictionary<int, Func<CharacterData, CharacterData>> CharacterEdits => _characterEdits ??= LoadCharacterEdits(_files);

    private static Dictionary<int, Func<CharacterData, CharacterData>> LoadCharacterEdits(GameFiles files)
    {
        var edits = new Dictionary<int, Func<CharacterData, CharacterData>>();
        IReadOnlyDictionary<string, long> names;
        try { names = files.List(CharacterEditFolder, ".json"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return edits; }
        foreach (var name in names.Keys)
        {
            try
            {
                if (files.Read(CharacterEditFolder, name) is not { } b
                    || System.Text.Json.Nodes.JsonNode.Parse(System.Text.Encoding.UTF8.GetString(b)) is not System.Text.Json.Nodes.JsonObject o
                    || o["code"]?.GetValue<int>() is not int code) continue;
                int? face = o["faceId"]?.GetValue<int>(), sprite = o["spriteId"]?.GetValue<int>();
                // "abilities": [{ "id": 3, "level": 2 }, …] — 적으면 그 인물의 어빌리티 목록을 <b>통째로</b> 이것으로 바꾼다(편집기 캐릭터 스탯 > 어빌리티 편집).
                (ushort Ability, ushort Level)[]? abilities = o["abilities"] is System.Text.Json.Nodes.JsonArray list
                    ? [.. list.OfType<System.Text.Json.Nodes.JsonObject>()
                              .Select(a => ((ushort)(a["id"]?.GetValue<int>() ?? 0), (ushort)Math.Max(1, a["level"]?.GetValue<int>() ?? 1)))
                              .Where(a => a.Item1 != 0)]
                    : null;
                edits[code] = c => c with
                {
                    FaceId = face is int f ? (ushort)f : c.FaceId,
                    SpriteId = sprite is int s ? (ushort)s : c.SpriteId,
                    Abilities = abilities ?? c.Abilities,
                };
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        }
        return edits;
    }

    public string T(ushort id) => id >= Part1Game.NameTextBase && _part1Names.TryGetValue(id, out var part1) ? part1 : Text.TextOf(id);

    /// <summary>파트1 인물 이름(글 번호 <see cref="Part1Game.NameTextBase"/> + 파트1 번호) — 파트2 글 표에 없어 인물을 만들 때 적어 둔다.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ushort, string> _part1Names = new();

    // ── 이름 ─────────────────────────────────────────────────────────────────

    /// <summary>체질 이름: 0 무속성(162), 1~5 = TXR 151~155(에텔체·맨탈체·아스트럴체·코절체·메텔체).</summary>
    public string BodyName(byte body) => body switch
    {
        0 => T(162),
        >= 1 and <= 5 => T((ushort)(150 + body)),
        _ => "",
    };

    /// <summary>직업 이름 = Job[직업].이름[체질].</summary>
    public string JobName(CharacterData c) =>
        Jobs.TryGetValue(c.JobId, out var j) && c.Body < 6 ? T(j.NamesByBody[c.Body]) : "";

    /// <summary>계열 이름 = 직업 번호를 품은 Dep 레코드의 이름.</summary>
    public string FamilyName(CharacterData c) =>
        Deps.FirstOrDefault(d => d.Jobs.Contains(c.JobId)) is { } dep ? T(dep.NameId) : "";

    // ── 능력치 식 ────────────────────────────────────────────────────────────

    public int N(int index) => Num.GetValueOrDefault(index);

    /// <summary>장비 보너스 합(<c>0x10032c60</c>): 아이템 (능력치 번호, 값) 짝 중 그 번호. 0x30 HP, 0x1f PSY, 0x1e DEX, 0x21 TP, 0x25 SOUL.</summary>
    public int EquipBonus(CharacterData c, int stat) =>
        c.Items.Where(i => i != 0 && Items.ContainsKey(i)).SelectMany(i => Items[i].Bonuses).Where(b => b.Stat == stat).Sum(b => b.Value)
        + PassiveBonus(c, stat);

    /// <summary>장착 어빌리티 보너스 <c>0x10032af0</c> — 칸마다 그 어빌리티 지금 레벨 work 의 (능력치, 값) 짝을 더한다.</summary>
    public int PassiveBonus(CharacterData c, int stat)
    {
        int sum = 0;
        // 직업이 연 칸까지만 더한다(0x10032af0 — 직업 37 은 3칸, 아니면 Dep 의 칸 수). 전직으로 칸이 줄면 남은 칸의 것은 안 먹는다(ba-20 C6).
        foreach (ushort id in c.Passives.Take(PassiveSlotCount(c)))
        {
            if (id == 0 || !Abilities.TryGetValue(id, out var ab) || !ab.TryWorkAt(c.AbilityLevel(id), out int wid)
                || !Works.TryGetValue(wid, out var w)) continue;
            sum += w.Bonuses.Where(b => b.Stat == stat).Sum(b => b.Value);
        }
        return sum;
    }

    /// <summary>장착 어빌리티 칸 수 = 직업이 든 Dep 레코드 파일 4바이트(1~3). 직업 37 은 늘 3.</summary>
    public int PassiveSlotCount(CharacterData c) =>
        c.JobId == 37 ? 3 : Math.Clamp((int)(Deps.FirstOrDefault(d => d.Jobs.Contains(c.JobId))?.Tier ?? 1), 1, 3);

    /// <summary>
    /// 아이템을 끼울 수 있는 칸(<c>0x10032d70</c>/<c>0x10032cc0</c>): 0 무기 = 캐릭터 무기 종류와 같을 때, 1 갑옷 = 종류 2,
    /// 2 목걸이 = 6, 3 반지 = 5, 4 벨트 = 4, 5 신발 = 3. 캡슐(7)은 못 낀다.
    /// </summary>
    public bool FitsSlot(CharacterData c, ItemData item, int slot) => slot switch
    {
        0 => item.Type == WeaponTypeOf(c),
        1 => item.Type == 2,
        2 => item.Type == 6,
        3 => item.Type == 5,
        4 => item.Type == 4,
        5 => item.Type == 3,
        _ => false,
    };

    /// <summary>
    /// 무기 칸에 낄 종류. .chr 파일 39 가 0 인데 무기를 들고 있으면(제이슨 0062 가 일반 검을 들고 0) 든 무기 종류를 쓴다 —
    /// 원본은 저장 파일의 캐릭터 기록(CChr+0x4a)을 쓰므로 .chr 값이 비어 있을 수 있다(가설).
    /// </summary>
    public int WeaponTypeOf(CharacterData c) =>
        c.WeaponType == 0 && c.Items[0] != 0 && Items.TryGetValue(c.Items[0], out var w) ? w.Type : c.WeaponType;

    /// <summary>그 레벨 work 의 EXP(+0x30) — Status 화면 빨간 숫자. 최대 레벨이거나 work 가 없으면 0.</summary>
    /// <summary>레벨 <paramref name="level"/> → +1 로 올리는(0 이면 배우는) EXP — <b>올라갈 레벨</b> work 의 <c>+0x30</c>(<c>0x10032450</c> → <c>0x10035604</c>, ba-15). 전에는 지금 레벨 work 를 써서 한 단계 어긋났다.</summary>
    public int AbilityExpCost(AbilityData ab, int level) =>
        level < ab.MaxLevel && ab.WorkByLevel.TryGetValue(level + 1, out int wid) && Works.TryGetValue(wid, out var w) ? w.ExpCost : 0;

    /// <summary>
    /// 배울 수 있는 어빌리티(<c>0x100324e0</c>) — 직업 어빌리티 목록 중 아직 안 배웠고, 선행 어빌리티 두 개의 레벨 조건을 채운 것.
    /// </summary>
    public IEnumerable<AbilityData> Learnable(CharacterData c)
    {
        if (!Jobs.TryGetValue(c.JobId, out var job)) yield break;
        foreach (ushort id in job.AbilityList)
        {
            if (id == 0 || c.HasAbility(id) || !Abilities.TryGetValue(id, out var ab)) continue;
            if (ab.Prereq1 != 0 && c.AbilityLevel(ab.Prereq1) < ab.Prereq1Level) continue;
            if (ab.Prereq2 != 0 && c.AbilityLevel(ab.Prereq2) < ab.Prereq2Level) continue;
            yield return ab;
        }
    }

    /// <summary>
    /// 쓰러뜨렸을 때 받는 경험치(<c>0x10033020</c>) = Num[14] + Num[15] × (쓰러뜨린 적 레벨 − 내 레벨), Num[16]~Num[17] 로 자른다.
    /// </summary>
    /// <param name="bonusPercent">상태 11(경험치 증가) 값% — 자르기 <b>앞</b>에 더한다(<c>0x10072285</c>~).</param>
    /// <remarks>장비의 경험치 %(보정 42)는 여기 넣지 않는다 — 자른 뒤에 <see cref="WithEquipExp"/> 로 더한다.</remarks>
    public int ExpForKill(CharacterData killer, int targetLevel, int bonusPercent = 0)
    {
        int exp = N(14) + N(15) * (targetLevel - killer.Level);
        if (bonusPercent > 0) exp += exp * bonusPercent / 100;
        return Math.Clamp(exp, N(16), N(17));
    }

    /// <summary>
    /// 장비·장착 어빌리티의 경험치 %(보정 42, 바운서 EXP. 따위 +20)를 얹은 경험치. 원본은 이 번호를 안 읽어 이 게임이 따로 먹이는 것이라
    /// <b>상한(Num 17)·하한으로 자른 뒤</b>에 더한다 — 자르기 앞에 더하던 때는 레벨 차가 크면(상한 100 · 하한 10) 보정이 다 깎여
    /// 「EXP 장비가 경험치를 더 안 준다」는 말을 들었다(menu-86). 도움(버프) 경험치에도 똑같이 든다.
    /// </summary>
    public int WithEquipExp(CharacterData c, int exp) => EquipBonus(c, ItemBook.ExpStat) is > 0 and var pct ? exp + exp * pct / 100 : exp;

    /// <summary>
    /// 레벨업(<c>0x100318d0</c>) — 쌓인 경험치 ÷ 100 이 새 레벨. 오름 = 직업 성장률% × <b>기본값</b> / 100 × 오른 레벨 수(난수 없음).
    /// TP 는 CTP 에서 옮겨 온다(CTP 바닥 100). HP·현재 TP 회복은 없다. 오른 능력치 목록을 <paramref name="gains"/> 로 준다.
    /// </summary>
    /// <remarks>
    /// 기본값은 <b>불러올 때 값</b>(.chr 파일 — TP 는 Load 끝에서 <c>CChr+0x26</c> 에 복사해 둔 것, 분석-캐릭터 an-3)이라 레벨마다
    /// <b>같은 양씩</b> 오른다. 예전에는 지금 능력치를 넣어 레벨이 오를수록 복리로 불어났다 — 살라딘 Lv35 에 PSY 986·ATK 1906(사용자 보고).
    /// </remarks>
    public CharacterData LevelUp(CharacterData c, out List<(string Stat, int Amount)> gains)
    {
        gains = [];
        int level = Math.Max(1, c.CumExp / 100);
        int d = level - c.Level;
        if (d <= 0 || !Jobs.TryGetValue(c.JobId, out var job) || job.Growth.Length < 12) return c with { Level = (ushort)Math.Max(c.Level, level) };

        var b = Character(c.Code) ?? c;                   // 기본값 = .chr 처음 값
        int Grow(int index, int baseValue) => job.Growth[index] * baseValue / 100 * d;
        int lp = Grow(6, (int)b.Lp), tp = Grow(7, b.Tp), psy = Grow(9, b.Psy), dep = Grow(10, b.Dep), dex = Grow(11, b.Dex);

        int ctp = c.Ctp, gainTp = 0;
        if (ctp - tp >= 100) { gainTp = tp; ctp -= tp; }
        else if (ctp > 100) { gainTp = ctp - 100; ctp = 100; }

        if (lp > 0) gains.Add(("LP", lp));
        if (psy > 0) gains.Add(("PSY", psy));
        if (gainTp > 0) gains.Add(("TP", gainTp));
        if (dep > 0) gains.Add(("DEP", dep));
        if (dex > 0) gains.Add(("DEX", dex));

        return c with
        {
            Level = (ushort)level, Lp = c.Lp + (uint)lp, Psy = (ushort)(c.Psy + psy), Tp = (ushort)(c.Tp + gainTp),
            Ctp = (ushort)ctp, Dep = (ushort)(c.Dep + dep), Dex = (ushort)(c.Dex + dex),
        };
    }

    /// <summary>
    /// 레벨 맞추기(스크립트 805, <c>0x10031a50</c>) — Lev.dat 이 아니라 <b>계열 1·2·3단계 Dep 의 직업 성장률 합</b>으로 기본값에서 다시 센다:
    /// Lv&lt;30 은 1단계 평균 × 레벨, &lt;60 은 1단계 30레벨 + 2단계 (레벨−30), 그 뒤는 3단계 (레벨−60)(1·2단계는 직업 다섯이라 /5, 3단계는 둘이라 /2).
    /// TP 는 <c>CTP −= ΔTP</c> 뒤 CTP 가 100 밑이면 그만큼 되돌린다. 레벨·누적 EXP 를 쓰고 남은 EXP 는 안 건드린다(ba-21 outer-rules 1절).
    /// </summary>
    public CharacterData SetLevel(CharacterData c, int level)
    {
        var dep = Deps.FirstOrDefault(d => d.Jobs.Contains(c.JobId));
        if (dep == null || level <= 0) return c;                     // CChr+0x14 == 0
        var b = Character(c.Code) ?? c;                              // 기본값(+0x20~+0x2a)
        int family = (dep.Id - 1) / 3;
        int S(int tier, int k) => Deps.FirstOrDefault(d => d.Id == 3 * family + tier)?.Jobs
            .Sum(j => Jobs.TryGetValue(j, out var job) && job.Growth.Length > k ? job.Growth[k] : 0) ?? 0;
        int D(int k, int v) =>
            level < 30 ? S(1, k) * level * v / 5 / 100
          : level < 60 ? S(1, k) * v * 30 / 5 / 100 + S(2, k) * (level - 30) * v / 5 / 100
                       : S(1, k) * v * 30 / 5 / 100 + S(2, k) * v * 30 / 5 / 100 + S(3, k) * (level - 60) * v / 2 / 100;
        // 성장 색인 6 LP · 7 TP · 9 PSY · 10 DEP · 11 DEX(LevelUp 과 같다)
        // TP 도 다른 능력치처럼 기본값에서 다시 세므로, 앞서 CTP 에서 옮겨 온 TP(지금 TP − 기본 TP)를 먼저 CTP 로 되돌려 놓고 뺀다.
        // 원본은 지금 CTP 에서 ΔTP 를 통째로 또 빼서, 이미 자란 인물에게 다시 쓰면 그 TP 가 사라졌다 — 캐릭터 에디터로 레벨을 몇 번 올리면
        // CTP 가 100 에 닿아 TP 가 .chr 처음 값(살라딘 170)으로 굳고, 그 뒤 레벨업도 CTP 가 없어 TP 를 못 올렸다(fg-116, 제보 #33).
        // 처음 쓰는 인물(TP = 기본 TP)은 원본과 똑같다.
        int ctp0 = c.Ctp + Math.Max(0, c.Tp - b.Tp);
        int dTp = D(7, b.Tp), tp = b.Tp + dTp, ctp = ctp0 - dTp;
        if (ctp < 100) { tp += ctp - 100; ctp = 100; }
        return c with
        {
            Level = (ushort)level, CumExp = level * 100,
            Lp = (uint)(b.Lp + D(6, (int)b.Lp)), Psy = (ushort)(b.Psy + D(9, b.Psy)),
            Dep = (ushort)(b.Dep + D(10, b.Dep)), Dex = (ushort)(b.Dex + D(11, b.Dex)),
            Tp = (ushort)Math.Max(1, tp), Ctp = (ushort)ctp,
        };
    }

    /// <summary>
    /// 잃어버린 TP 를 되돌린다 — 레벨업(<see cref="LevelUp"/>)과 레벨 맞추기(<see cref="SetLevel"/>)는 TP 를 CTP 에서 <b>옮길 뿐</b>이라
    /// TP + CTP 는 늘 .chr 처음 값의 합이다. 그보다 모자라면 고치기 전 <see cref="SetLevel"/> 이 자란 TP 를 지운 기록이다(fg-116, 제보 #33).
    /// CTP 가 바닥(100)에 닿아 있으면 모자란 만큼 TP 로, 아직 남아 있으면 CTP 로 돌려준다(그때는 지운 TP 만큼 CTP 가 덜 빠졌던 것이다).
    /// </summary>
    public CharacterData RestoreTpPool(CharacterData c)
    {
        if (Character(c.Code) is not { } b) return c;
        int lost = b.Tp + b.Ctp - (c.Tp + c.Ctp);
        if (lost <= 0) return c;
        return c.Ctp <= 100 ? c with { Tp = (ushort)(c.Tp + lost) } : c with { Ctp = (ushort)(c.Ctp + lost) };
    }

    /// <summary>DEP = 파일 DEP + 장비·패시브 보너스(0x20).</summary>
    public int Dep(CharacterData c) => c.Dep + EquipBonus(c, 0x20);

    /// <summary>갑옷 배율 <c>0x1007b020</c> = 장비 2칸(갑옷) 아이템 방어값(Itm 파일 +13).</summary>
    public int ArmorRate(CharacterData c) => c.Items[1] != 0 && Items.TryGetValue(c.Items[1], out var it) ? it.Defense : 0;

    /// <summary>
    /// 화면 최대 HP <c>0x1007ad60</c> = 내부 최대 HP(LP + 장비 0x30) × (Num[6] + 갑옷 배율) / Num[6].
    /// 죠안 LP 800 · 갑옷 100 → 1600 (게임 화면과 같음). 전투는 이 화면 값으로 셈한다 — 원본은 내부 HP 에서
    /// 피해 × 100/(100+갑옷) 을 빼지만 화면에 보이는 감소량은 거의 같다.
    /// </summary>
    /// <param name="innerBonus">상태 48(최대 HP 가감, 유닛 <c>+0x4ce</c>) — 원본은 <b>내부 최대 HP 에 더한 뒤</b> 갑옷 배율을 곱한다(ba-15).</param>
    public int MaxHp(CharacterData c, int innerBonus = 0)
    {
        int inner = (int)c.Lp + EquipBonus(c, 0x30) + innerBonus;
        int armor = ArmorRate(c);
        return armor == 0 || N(6) == 0 ? inner : inner * (armor + N(6)) / N(6);
    }
    public int Psy(CharacterData c) => c.Psy + EquipBonus(c, 0x1f);
    /// <summary>DEX <c>0x1007ae50</c> — 걸음 비용·ACR 에 쓰는 값(파일 DEX + 장비 보너스; 전투 버프·효과 1 은 뺌).</summary>
    public int Dex(CharacterData c) => c.Dex + EquipBonus(c, 0x1e);
    public int MaxTp(CharacterData c) => c.Tp + EquipBonus(c, 0x21);
    /// <summary>
    /// work 의 TP 비용 <c>0x10072610</c> = att+0x32 + att+0x2e × Num[43 + 3×체질] / 100 / Num[34] (체질 1~5, 무속성은 앞 항만).
    /// 효과 0x14 가감은 넣지 않았다.
    /// </summary>
    public int WorkTpCost(CharacterData c, int workId)
    {
        if (!Works.TryGetValue(workId, out var w)) return 0;
        int cost = w.TpBase;
        if (c.Body is >= 1 and <= 5 && N(34) != 0) cost += w.HpFactor * N(43 + 3 * c.Body) / 100 / N(34);
        return cost;
    }

    /// <summary>
    /// 그 work 을 쓰려면 있어야 하는 SOUL(<c>0x10072440</c>) = <c>+0x34</c> + 체질 덧붙임.
    /// 체질 덧붙임 = <c>+0x2e × Num[45+3(체질−1)]% ÷ Num[33]</c> — 체질마다 HP·SOUL·TP 로 나뉘는 비율이 다르다(분석-전투 ba-4).
    /// </summary>
    public int WorkSoulNeed(CharacterData c, int workId) =>
        !Works.TryGetValue(workId, out var w) ? 0 : w.SoulBase + BodyShare(c, w, 45, 33);

    /// <summary>
    /// 그 work 을 쓰고 <b>실제로 깎이는</b> SOUL(<c>0x10072510</c>) — <c>+0x36</c> 이 0 이면 바탕은 안 깎이고 체질 덧붙임만 깎인다.
    /// 그래서 사이클론(에텔)·포스트럴(코절) 체질은 SOUL 이 거의 안 줄고 HP·TP 로 낸다.
    /// </summary>
    /// <remarks>블리자드는 원본이 안 깎지만(+0x36 = 0) 소모 75 로 바꿨다(사용자 요청, 버그 리포트 #16, gm-skil-37). 필요 SOUL 은 그대로 100.</remarks>
    public int WorkSoulCost(CharacterData c, int workId) =>
        !Works.TryGetValue(workId, out var w) ? 0 : (w.AbilityId == BlizzardAbility ? BlizzardSoulSpend : w.SoulSpend != 0 ? w.SoulBase : 0) + BodyShare(c, w, 45, 33);

    private const int BlizzardAbility = 76, BlizzardSoulSpend = 75;

    /// <summary>그 work 을 쓰고 깎이는 HP(<c>0x100726e0</c>) — 바탕 없이 체질 덧붙임뿐이다.</summary>
    public int WorkHpCost(CharacterData c, int workId) =>
        !Works.TryGetValue(workId, out var w) ? 0 : BodyShare(c, w, 44, 41);

    /// <summary>체질 덧붙임 — <c>+0x2e × Num[표+3(체질−1)]% ÷ Num[나눗수]</c>.</summary>
    private int BodyShare(CharacterData c, WorkData w, int table, int divisor) => BodyShare(c.Body, w, table, divisor);

    private int BodyShare(int body, WorkData w, int table, int divisor) =>
        body is >= 1 and <= 5 && N(divisor) != 0 ? w.HpFactor * N(table + 3 * (body - 1)) / 100 / N(divisor) : 0;

    /// <summary>
    /// 체질 <paramref name="body"/>(0 무속성 · 1 에텔 … 5 메텔)인 인물이 그 work 에 무는 값 — 인물 없이 표로 볼 때 쓴다(어빌리티 도감).
    /// <see cref="WorkTpCost"/>·<see cref="WorkSoulNeed"/>·<see cref="WorkSoulCost"/>·<see cref="WorkHpCost"/> 와 같은 식이다.
    /// </summary>
    public (int Tp, int SoulNeed, int Soul, int Hp) WorkCostsFor(int body, WorkData w)
    {
        int soul = BodyShare(body, w, 45, 33);
        return (w.TpBase + BodyShare(body, w, 46, 34), w.SoulBase + soul, (w.SoulSpend != 0 ? w.SoulBase : 0) + soul, BodyShare(body, w, 44, 41));
    }

    /// <summary>이동 예산(상태 12 <c>0x10069cc9</c>) = 현재TP + min(0, CTP − 기본공격 TP 비용).</summary>
    public int MoveBudget(CharacterData c, int currentTp) => currentTp + Math.Min(0, c.Ctp - WorkTpCost(c, c.BasicWorkId));

    /// <summary>STP <c>0x1007acf0</c> = 최대 TP / TP 나눗수 — 시간 한 칸마다 차는 TP.</summary>
    public int Stp(CharacterData c) => c.TpDivisor == 0 ? 0 : MaxTp(c) / c.TpDivisor;
    public int SoulStart => N(20);
    public int MaxSoul(CharacterData c) => N(19) + EquipBonus(c, 0x25);

    /// <summary>ACR <c>0x1007ab90</c> = (2×CTP + 최대TP + 현재TP) / Num[9] + DEX / Num[8].</summary>
    public int Acr(CharacterData c, int currentTp) => (2 * c.Ctp + MaxTp(c) + currentTp) / N(9) + Dex(c) / N(8);

    /// <summary>
    /// ATK <c>0x1007ab20</c>·공격력 <c>0x1007aa90</c> = ((무기 공격 + Num[1]) × PSY / Num[25]) × (SOUL + Num[2]) × (Num[42] + work 위력) / Num[85].
    /// 화면 ATK 는 위력 0.
    /// </summary>
    /// <param name="weaponPercent">상태이상 <b>29(무기 공격력 %d 변화)</b> — 무기 공격력에만 먹는다(<c>0x1007afe5</c>).</param>
    public int Atk(CharacterData c, int soul, int workPower = 0, int weaponPercent = 0)
    {
        int weapon = c.Items[0] != 0 && Items.TryGetValue(c.Items[0], out var w) ? w.Attack : 0;
        if (weaponPercent != 0) weapon = Math.Max(0, weapon + weapon * weaponPercent / 100);
        int v = (weapon + N(1)) * Psy(c) / N(25);
        return v * (soul + N(2)) * (N(42) + workPower) / N(85);
    }

    /// <summary>RDP <c>0x1007abf0</c> — HP 가 가득이면 DEP 그대로다.</summary>
    public int RdpAtFullHp(CharacterData c) => Dep(c);

    /// <summary>RDP <c>0x1007abf0</c> = trunc(DEP × (1 + Num[39]% × (1 − HP/최대HP)²)) — HP 가 줄수록 단단해진다(0 이면 ×1.3).</summary>
    public int Rdp(CharacterData c, int hp, int maxHp)
    {
        double t = maxHp <= 0 ? 0 : 1.0 - (double)hp / maxHp;
        return (int)(Dep(c) * (t * N(39) * t * 0.01 + 1.0));
    }

    /// <summary>명중률 <c>0x1007b580</c>(%) = att+0x2c × 8/10 + 2 × (Num[7] + (공DEX − 방DEX)/Num[8] + (공TP − 방TP)/Num[9]) / 10.</summary>
    public int HitChance(CharacterData a, int attackerTp, CharacterData d, int defenderTp, WorkData w, int defenderStance = 0)
    {
        int s = (Dex(a) - Dex(d)) / N(8) + (attackerTp - defenderTp) / N(9) + N(7);
        int hit = w.Accuracy * 8 / 10 + s * 2 / 10;
        if (defenderStance == 2) hit -= Dex(d) / N(10);   // 회피 자세(work 515)
        return hit;
    }

    /// <summary>
    /// 한 번의 판정 <c>0x1007b6f0</c>. 반환: (양, 결과 1 회복 / 2 맞음 / 3 빗나감, 치명).
    /// 피해 = (Num[3] − RDP) × 공격력 / Num[3] → 흔들기 ±Num[22]/2 % → 치명(rand%100 ≤ att+0x2d) × Num[23]/100.
    /// 회복 = 최대 HP × 위력 / 100. 자세(방어·회피)는 넣었고 상태이상 보정은 뺐다.
    /// <paramref name="hitBonus"/> 는 명중률에 더하는 몫(% — 원본에 없다, 타이밍 명중).
    /// </summary>
    public (int Amount, int Result, bool Critical) Resolve(Random rng, CharacterData a, int aTp, int aSoul,
                                                          CharacterData d, int dTp, int dHp, int dMaxHp, WorkData w, int defenderStance = 0,
                                                          int attackerWeaponPercent = 0, int hitBonus = 0)
    {
        if (w.IsHeal) return (dMaxHp * w.Power / 100, 1, false);
        if (!w.IsDamage) return (0, 2, false);
        if (rng.Next(100) >= HitChance(a, aTp, d, dTp, w, defenderStance) + hitBonus) return (0, 3, false);

        int dmg = (N(3) - Rdp(d, dHp, dMaxHp)) * Atk(a, aSoul, w.Power, attackerWeaponPercent) / N(3);
        // 방어 자세(work 516): (DEX/Num11 + Num12)% 로 한 번 더 깎인다.
        if (defenderStance == 1 && Dex(d) / N(11) + N(12) > rng.Next(100)) dmg = (N(3) - Rdp(d, dHp, dMaxHp)) * dmg / N(3);
        int v = dmg * N(22) / 100;
        if (v > 0) dmg += rng.Next(v) - dmg * N(22) / 200;
        bool crit = rng.Next(100) <= w.Critical;
        if (crit) dmg = dmg * N(23) / 100;
        return (dmg, 2, crit);
    }

    /// <summary>무기 종류 이름(장비 1번 칸 아이템 종류).</summary>
    public static string WeaponTypeName(byte type) => type switch
    {
        0 => "VES", 8 => "Ribbon", 9 => "Yoyo", 10 => "Camera", 11 => "Claw", 12 => "Gun",
        13 => "Cigar", 14 => "Sword", 15 => "Great Sword", 17 => "Poison", 19 => "Weapon", _ => "",
    };

    private static ushort U16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
    private static ushort[] Words(byte[] b, int o, int n) => [.. Enumerable.Range(0, n).Select(i => U16(b, o + 2 * i))];
}
