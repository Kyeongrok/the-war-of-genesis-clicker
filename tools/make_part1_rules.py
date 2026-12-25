"""파트1 능력치 · 전투 배치 자료를 게임에 싣는 묶음으로 만든다 — WarOfGenesis.Assets/Part1RuleData.zip.

  python tools/make_part1_rules.py <파트1 폴더>

싣는 것: Chars/*.chr(인물) · Dats/*.dat(기술 · 아이템 · 직업 · AI 표) · Btls/*.btl(전투 배치 · 사건).
대사 글(.dlg)은 싣지 않고, 같은 판인지 견줄 해시만 dlg.txt 에 적는다. 낱장이 먼저, 없으면 묶음(.idx/.pak)에서 — 게임이 읽는 차례와 같다.
그림 · 소리 · 맵 · 대사는 늘 사용자의 원본 폴더에서 읽는다.
"""
import hashlib, os, struct, sys, zipfile

root = sys.argv[1]
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "WarOfGenesis.Assets", "Part1RuleData.zip")


def files(folder):
    base, found = os.path.join(root, folder), {}
    idx = os.path.join(base, folder + ".idx")
    if os.path.exists(idx):
        b = open(idx, "rb").read()
        for i in range(struct.unpack_from("<i", b)[0]):
            o = 4 + i * 30
            name, pak = (b[s:s + n].split(b"\0")[0].decode("ascii") for s, n in ((o, 9), (o + 9, 13)))
            start, end = struct.unpack_from("<II", b, o + 22)
            with open(os.path.join(base, pak), "rb") as f:
                f.seek(start)
                found[name.lower()] = f.read(end - start + 1)
    for name in os.listdir(base):
        found[name.lower()] = open(os.path.join(base, name), "rb").read() if name.lower().endswith((".chr", ".dat", ".btl", ".dlg")) else b""
    return found


entries, dlg = {}, []
for folder, ext in (("Chars", ".chr"), ("Dats", ".dat"), ("Btls", ".btl")):
    for name, data in files(folder).items():
        if name.endswith(ext):
            entries[f"{folder}/{name}".lower()] = data
        elif name.endswith(".dlg"):
            dlg.append(f"{name} {hashlib.sha256(data).hexdigest()}")
entries["dlg.txt"] = "\n".join(sorted(dlg)).encode()

with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for name in sorted(entries):
        info = zipfile.ZipInfo(name, (2000, 1, 1, 0, 0, 0))   # 때를 붙박아 같은 자료면 같은 묶음이 나온다
        info.compress_type = zipfile.ZIP_DEFLATED
        z.writestr(info, entries[name])
print(len(entries), "files", os.path.getsize(out), "bytes")
