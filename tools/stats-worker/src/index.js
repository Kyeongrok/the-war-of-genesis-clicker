// 전투 통계를 받는 Cloudflare Worker — 게임(duel-dx/System/BattleStats.cs)이 전투가 끝날 때 요약 한 덩이를 보낸다.
//
//   POST /v1/battle   전투 한 판의 어빌리티 셈(skills)을 D1 의 skill_reports 에 판 하나 한 줄(JSON)로 넣는다. 같은 report 번호는 한 번만 들어간다(다시 보내도 안 겹친다).
//                     play {p1, p2, first} 가 있으면 플레이 시간(초)을 play_days 의 그날 줄에 더한다.
//   GET  /v1/top      어빌리티별 합계(쓴 횟수 · 피해 · 처치) — 모은 것 전체의 집계만 낸다.
//   GET  /dashboard   대시보드 페이지(dashboard.js) — /v1/dashboard 에서 어빌리티 · 인물 집계를 받아 그린다. 지금은 누구나 볼 수 있다.
//   POST /v1/bug      버그 리포트 한 건(게임의 「버그 리포트」 창, duel-dx/System/BugReport.cs) — {id} 를 돌려준다. 설치마다 한 시간에 10 건까지.
//   GET  /v1/bugs?since=<id>&status=new        받은 버그 리포트(관리자만 — Authorization: Bearer <BUG_ADMIN_KEY>)
//   POST /v1/bugs/<id>/status {status, note, reply}   버그 리포트의 상태를 바꾼다(관리자만) — reply 는 보낸 사람에게 보이는 답(창세기전3만)
//   GET  /v1/bugs/mine?install=<id>            그 설치가 보낸 창세기전3 리포트의 상태 · 답(게임의 「내 리포트」, 키 없이)
//                                              둘 다 ?game=fd2 면 용의기사2 리메이크의 리포트(fd2-remake D1 — 받는 곳은 fd2-remake/tools/bug-worker)
//                                              ?game=games 면 게임 앱(mobile-games)의 리포트(mobile-games D1 — 받는 곳은 mobile/tools/bug-worker)
//                                              ?game=mc 면 마그나카르타 패치판의 리포트(이 D1 의 mc_bug_reports — POST /v1/bug?game=mc 로 받는다)
//   GET  /v1/fd2/summary                       용의기사2 탭의 집계 — 리포트를 상태 · 버전 · 기기 · 화면 · 날짜별로 센 것(관리자만)
//
// 누가 보냈는지는 설치할 때 만든 무작위 번호(install)뿐이다. IP 는 적지 않는다.

import { DASHBOARD_HTML } from './dashboard.js';
import { ABILITIES, CHARACTERS } from './names.js';

const MAX_BODY = 64 * 1024, MAX_SKILLS = 300, MAX_PLAY = 24 * 3600;   // 한 번에 받는 플레이 시간은 하루까지

// 한국 날짜(YYYY-MM-DD) — ago 일 전.
const koreanDay = (ago = 0) => new Date(Date.now() + 9 * 3600_000 - ago * 86400_000).toISOString().slice(0, 10);

const json = (body, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json; charset=utf-8' } });

const int = (v, max = 2_000_000_000) => (Number.isFinite(v) ? Math.max(0, Math.min(max, Math.trunc(v))) : 0);
const text = (v, max) => (typeof v === 'string' ? v.slice(0, max) : '');
const isId = (v) => typeof v === 'string' && /^[0-9a-f-]{32,36}$/i.test(v);

async function postBattle(request, env) {
  const raw = await request.text();
  if (raw.length > MAX_BODY) return json({ error: 'too large' }, 413);
  let b;
  try { b = JSON.parse(raw); } catch { return json({ error: 'bad json' }, 400); }
  if (!b || b.v !== 1 || !isId(b.report) || !Array.isArray(b.skills) || b.skills.length > MAX_SKILLS)
    return json({ error: 'bad report' }, 400);
  // 판 요약(battles 표 — 승패 · 턴 · 환경 · 켠 모드)은 받지 않는다(2026-12-15, 전송량을 줄이려고). 옛 판 게임이 실어 보내는 그 칸들은 버린다.
  // 판 하나를 skill_reports 의 한 줄(JSON 배열)로 넣는다 — 같은 report 를 다시 보내면(답을 못 받은 재전송) 기본 키가 막는다.
  const skills = b.skills
    .filter((s) => s && typeof s === 'object')
    .map((s) => [int(s.chr, 99999), int(s.ability, 99999), int(s.work, 99999), int(s.level, 99),
                 int(s.uses, 100000), int(s.hits, 100000), int(s.damage), int(s.kills, 100000), int(s.heal)]);
  if (!skills.length) return json({ ok: true });
  const add = env.DB.prepare('INSERT OR IGNORE INTO skill_reports (report, skills) VALUES (?, ?)').bind(b.report, JSON.stringify(skills));
  // 플레이 시간(게임이 지난번 보낸 뒤로 쌓은 초 — duel-dx/System/PlayClock.cs)은 하루 한 줄에 더하기만 한다. 판을 새로 넣었을 때만(changes() = 1) — 재전송은 안 겹친다.
  const p = b.play && typeof b.play === 'object' ? b.play : null, p1 = int(p?.p1, MAX_PLAY), p2 = int(p?.p2, MAX_PLAY), first = p?.first === true ? 1 : 0;
  const [r] = await env.DB.batch(p1 + p2 + first === 0 ? [add] : [add, env.DB.prepare(
    `INSERT INTO play_days (day, p1, p2, users) SELECT ?, ?, ?, ? WHERE changes() = 1
     ON CONFLICT (day) DO UPDATE SET p1 = p1 + excluded.p1, p2 = p2 + excluded.p2, users = users + excluded.users`).bind(koreanDay(), p1, p2, first)]);
  return r.meta.changes ? json({ ok: true }) : json({ ok: true, duplicate: true });
}

// 집계 결과를 잠깐 들고 있는다 — D1 은 훑은 줄을 모두 「읽은 줄」로 센다(하루 무료 500만 줄).
// 대시보드는 skill_reports 를(skill_rows 뷰로 풀어) 한 번 묶어 읽고, CACHE_MS 동안 cache 표의 한 줄로 돌려준다.
// workers.dev 에서는 Cache API 가 안 들으니 D1 의 작은 표에 둔다. 같은 isolate 안에서는 메모리에서 바로 준다.
// 통계는 몇 시간 늦어도 괜찮다 — 15분이던 때 하루 읽기 한도(500만 줄)를 넘었다(2026-10-31).
const CACHE_MS = 6 * 60 * 60 * 1000;
const memo = new Map();

async function cached(env, key, make) {
  const now = Date.now();
  const hit = memo.get(key);
  if (hit && now - hit.at < CACHE_MS) return hit.body;
  try {
    const row = await env.DB.prepare('SELECT at, body FROM cache WHERE key = ?').bind(key).first();
    if (row && now - row.at < CACHE_MS) { memo.set(key, row); return row.body; }
  } catch {
    await env.DB.exec('CREATE TABLE IF NOT EXISTS cache (key TEXT PRIMARY KEY, at INTEGER NOT NULL, body TEXT NOT NULL)');
  }
  const body = JSON.stringify(await make());
  await env.DB.prepare('INSERT OR REPLACE INTO cache (key, at, body) VALUES (?, ?, ?)').bind(key, now, body).run();
  memo.set(key, { at: now, body });
  return body;
}

const jsonText = (body) => new Response(body, { headers: { 'content-type': 'application/json; charset=utf-8' } });

async function getTop(env) {
  const { results } = await env.DB.prepare(
    `SELECT ability, work, SUM(uses) AS uses, SUM(hits) AS hits, SUM(damage) AS damage, SUM(kills) AS kills, SUM(heal) AS heal,
            COUNT(DISTINCT report) AS battles
     FROM skill_rows GROUP BY ability, work ORDER BY uses DESC LIMIT 200`).all();
  const total = await env.DB.prepare(`SELECT COUNT(*) AS battles FROM skill_reports`).first();
  return { total, skills: results };
}

// 대시보드 집계 — 어빌리티 · 인물 탭(모은 것 전체). 판 요약(battles)을 안 받게 되어 기간 · 버전 · 타키리온 거르기는 없다.
// 파트1 인물은 20000 + 번호라 어빌리티 순위를 파트1 · 파트2 로 나누는 것(menu-110)은 인물 번호로 가른다.
async function getDashboard(env) {
  const stat = `SUM(uses) AS uses, SUM(hits) AS hits, SUM(damage) AS damage, SUM(kills) AS kills, SUM(heal) AS heal, COUNT(DISTINCT report) AS battles`;
  const [abilities, chars, total] = await env.DB.batch([
    env.DB.prepare(`SELECT (chr >= 20000) AS p1, ability, work, ${stat} FROM skill_rows GROUP BY p1, ability, work`),
    env.DB.prepare(`SELECT chr, ability, work, ${stat} FROM skill_rows GROUP BY chr, ability, work`),
    env.DB.prepare(`SELECT COUNT(*) AS battles FROM skill_reports`),
  ]);
  return { total: total.results[0], abilities: abilities.results, chars: chars.results };
}

// 이름 표는 코드에 있으니 cache 표에 넣지 않고 내보낼 때 붙인다.
const NAMES = JSON.stringify({ abilities: ABILITIES, characters: CHARACTERS });

async function dashboard(env) {
  const body = await cached(env, 'dashboard8', () => getDashboard(env));
  return jsonText(body.slice(0, -1) + ',"names":' + NAMES + '}');
}

// ── 버그 리포트 ─────────────────────────────────────────────────────────────
// 게임이 보내는 꼴: { v: 1, install, version, text, context: {...}, shot? }. context 는 게임이 붙인 것(판 · OS · 화면 · 전투 · 난이도 · 모드 · 오류 기록 끝 ≤ 20KB).
// shot 은 고른 경우의 스크린샷(JPEG, base64) — 창세기전3 표에만 받아 bug_shots 에 SHOT_DAYS 일 둔다(용량만 먹으니 오래 안 둔다).
const BUG_MAX_BODY = 48 * 1024, BUG_MAX_TEXT = 8000, BUG_MAX_CONTEXT = 32 * 1024;
const BUG_MAX_SHOT = 560_000, SHOT_DAYS = 30;

// base64 JPEG → 바이트. 꼴이 틀리면 null(리포트는 그대로 받고 스샷만 버린다).
function shotBytes(s) {
  if (typeof s !== 'string' || s.length === 0 || s.length > BUG_MAX_SHOT || !/^[A-Za-z0-9+/]+={0,2}$/.test(s)) return null;
  let bin;
  try { bin = atob(s); } catch { return null; }
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  return bytes.length > 3 && bytes[0] === 0xff && bytes[1] === 0xd8 && bytes[2] === 0xff ? bytes : null;
}
const BUG_PER_HOUR = 10, BUG_ALL_PER_HOUR = 300;   // 설치 하나 · 모두 합쳐 한 시간에 받는 수

async function postBug(request, env, url) {
  const table = bugTable(url);
  const raw = await request.text();
  if (raw.length > BUG_MAX_BODY + BUG_MAX_SHOT) return json({ error: 'too large' }, 413);
  let b;
  try { b = JSON.parse(raw); } catch { return json({ error: 'bad json' }, 400); }
  if (!b || b.v !== 1 || !isId(b.install) || typeof b.text !== 'string') return json({ error: 'bad report' }, 400);
  const body = b.text.trim();
  if (!body) return json({ error: 'empty' }, 400);
  if (body.length > BUG_MAX_TEXT) return json({ error: 'text too long' }, 413);
  const ctx = b.context && typeof b.context === 'object' && !Array.isArray(b.context) ? b.context : {};
  if (JSON.stringify(ctx).length > BUG_MAX_CONTEXT) return json({ error: 'context too large' }, 413);
  if (raw.length - (typeof b.shot === 'string' ? b.shot.length : 0) > BUG_MAX_BODY) return json({ error: 'too large' }, 413);
  const shot = table === 'bug_reports' ? shotBytes(b.shot) : null;
  if (shot) ctx.shot = { bytes: shot.length, days: SHOT_DAYS };   // 목록 · bugs.ps1 이 「스샷 있음」 을 알게
  const context = JSON.stringify(ctx);

  // 막은 설치(migrations/0011_blocked_installs.sql) — 게임은 4xx 를 받으면 그 글을 지우고 다시 안 보낸다.
  if (await env.DB.prepare('SELECT 1 FROM blocked_installs WHERE install = ?').bind(b.install).first()) return json({ error: 'blocked' }, 403);

  const hourAgo = new Date(Date.now() - 3600_000).toISOString();
  const recent = await env.DB.prepare(
    `SELECT COUNT(*) AS n, SUM(install = ?) AS mine FROM ${table} WHERE created_at > ?`).bind(b.install, hourAgo).first();
  if ((recent?.mine ?? 0) >= BUG_PER_HOUR || (recent?.n ?? 0) >= BUG_ALL_PER_HOUR) return json({ error: 'rate limited' }, 429);

  const row = await env.DB.prepare(
    `INSERT INTO ${table} (created_at, version, install, text, context) VALUES (?, ?, ?, ?, ?) RETURNING id`)
    .bind(new Date().toISOString(), text(b.version, 32), b.install, body, context).first();
  if (shot) {
    const now = new Date();
    await env.DB.batch([
      env.DB.prepare('INSERT OR REPLACE INTO bug_shots (id, created_at, data) VALUES (?, ?, ?)').bind(row.id, now.toISOString(), shot),
      env.DB.prepare('DELETE FROM bug_shots WHERE created_at < ?').bind(new Date(now - SHOT_DAYS * 86400_000).toISOString()),
    ]);
  }
  return json({ ok: true, id: row.id });
}

// 관리자 열쇠 — worker 비밀(wrangler secret put BUG_ADMIN_KEY). 없으면 아무도 못 본다. 견줄 때 걸린 시간으로 새지 않게 끝까지 본다.
function isAdmin(request, env) {
  const key = env.BUG_ADMIN_KEY;
  const got = (request.headers.get('authorization') || '').replace(/^Bearer\s+/i, '');
  if (typeof key !== 'string' || key.length < 16 || got.length !== key.length) return false;
  let diff = 0;
  for (let i = 0; i < key.length; i++) diff |= key.charCodeAt(i) ^ got.charCodeAt(i);
  return diff === 0;
}

const STATUS = /^[a-z][a-z_-]{0,19}$/;

// 어느 게임의 리포트인가 — 번호는 게임마다 따로 센다.
const BUG_DBS = { fd2: 'FD2_DB', games: 'GAMES_DB' };
const bugDb = (url, env) => env[BUG_DBS[url.searchParams.get('game')] || 'DB'];
// 마그나카르타(?game=mc)는 이 D1 의 따로 된 표 — 번호를 창세기전3 와 따로 센다(migrations/0005_mc_bug_reports.sql).
const bugTable = (url) => (url.searchParams.get('game') === 'mc' ? 'mc_bug_reports' : 'bug_reports');
// 답(reply)은 창세기전3만 — 게임의 「내 리포트」가 그것만 읽는다.
const hasReply = (url) => !['fd2', 'mc', 'games'].includes(url.searchParams.get('game'));

async function listBugs(url, env) {
  const since = int(Number(url.searchParams.get('since') || 0));
  const status = url.searchParams.get('status') || 'new';
  const limit = Math.max(1, Math.min(200, int(Number(url.searchParams.get('limit') || 100))));
  if (status !== 'all' && !STATUS.test(status)) return json({ error: 'bad status' }, 400);
  // 답(reply)은 창세기전3 표에만 있다 — 용의기사2 표(fd2-remake D1)에는 그 칸이 없다.
  const cols = 'id, created_at, version, install, text, context, status, note' + (hasReply(url) ? ', reply' : '');
  const sql = `SELECT ${cols} FROM ${bugTable(url)} WHERE id > ?`
    + (status === 'all' ? '' : ' AND status = ?') + (url.searchParams.get('order') === 'desc' ? ' ORDER BY id DESC LIMIT ?' : ' ORDER BY id LIMIT ?');   // desc — 대시보드는 새 것부터
  const args = status === 'all' ? [since, limit] : [since, status, limit];
  const { results } = await bugDb(url, env).prepare(sql).bind(...args).all();
  const bugs = results.map((r) => {
    let context = {};
    try { context = JSON.parse(r.context); } catch { context = { raw: r.context }; }
    return { ...r, context };
  });
  return json({ bugs });
}

// 내 리포트 — 게임이 제 설치 번호로 자기가 보낸 리포트의 상태와 답을 본다(관리자 키 없이). 설치 번호는 무작위라 남의 것은 못 고른다.
// 글은 앞 300자만, 같이 온 것 · 관리자 메모(note)는 안 준다.
async function myBugs(url, env) {
  const install = url.searchParams.get('install');
  if (!isId(install)) return json({ error: 'bad install' }, 400);
  const { results } = await env.DB.prepare(
    `SELECT id, created_at, version, substr(text, 1, 300) AS text, status, reply FROM bug_reports WHERE install = ? ORDER BY id DESC LIMIT 50`)
    .bind(install).all();
  return json({ bugs: results });
}

// 스크린샷 한 장(관리자만) — 없거나 30일이 지나 지웠으면 404.
async function getBugShot(id, env) {
  const row = await env.DB.prepare('SELECT data FROM bug_shots WHERE id = ?').bind(id).first();
  if (!row) return json({ error: 'no shot' }, 404);
  return new Response(new Uint8Array(row.data), { headers: { 'content-type': 'image/jpeg', 'cache-control': 'private, max-age=3600' } });
}

async function setBugStatus(id, request, url, env) {
  let b;
  try { b = JSON.parse(await request.text()); } catch { return json({ error: 'bad json' }, 400); }
  if (!b || typeof b.status !== 'string' || !STATUS.test(b.status)) return json({ error: 'bad status' }, 400);
  const note = typeof b.note === 'string' ? b.note.slice(0, 2000) : null;
  // reply — 보낸 사람이 「내 리포트」에서 보는 답(창세기전3만). 빈 글이면 지운다, 없으면 그대로 둔다.
  const reply = typeof b.reply === 'string' ? b.reply.trim().slice(0, 2000) : null;
  if (reply !== null && !hasReply(url)) return json({ error: 'no reply for this game' }, 400);
  const done = reply === null
    ? await bugDb(url, env).prepare(`UPDATE ${bugTable(url)} SET status = ?, note = COALESCE(?, note) WHERE id = ?`).bind(b.status, note, id).run()
    : await env.DB.prepare(`UPDATE bug_reports SET status = ?, note = COALESCE(?, note), reply = NULLIF(?, '') WHERE id = ?`).bind(b.status, note, reply, id).run();
  if (!done.meta.changes) return json({ error: 'not found' }, 404);
  return json({ ok: true, id, status: b.status });
}

// 용의기사2 탭의 집계(관리자만) — fd2-remake D1 의 버그 리포트를 상태 · 버전 · 기기 · 화면(장)별로, 플레이 통계(plays)를 장 · 날짜 · 버전 · 기기별로 센다.
// 쿼리 11개가 bug_reports · plays 를 통째로 훑는다(D1 은 훑은 줄을 모두 읽은 줄로 센다) — 탭을 열 때마다 세지 않게 cached()(6시간)로 묵힌다.
async function fd2Summary(env) {
  const db = env.FD2_DB;
  const group = (expr) => db.prepare(
    `SELECT ${expr} AS k, COUNT(*) AS n, SUM(status = 'new') AS fresh, COUNT(DISTINCT install) AS installs FROM bug_reports GROUP BY k ORDER BY n DESC LIMIT 50`);
  const [total, status, version, platform, where, days] = await db.batch([
    db.prepare(`SELECT COUNT(*) AS n, SUM(status = 'new') AS fresh, SUM(status = 'fixed') AS fixed, COUNT(DISTINCT install) AS installs, MAX(created_at) AS last FROM bug_reports`),
    group('status'),
    group('version'),
    group(`json_extract(context, '$.platform')`),
    // 게임 화면이면 「N장」(전투 중이면 「N장 전투」), 아니면 화면 이름(Title · Load …)
    group(`CASE WHEN json_extract(context, '$.chapter') IS NOT NULL THEN json_extract(context, '$.chapter') || '장' || CASE WHEN json_extract(context, '$.battle') THEN ' 전투' ELSE '' END ELSE json_extract(context, '$.screen') END`),
    db.prepare(`SELECT substr(created_at, 1, 10) AS k, COUNT(*) AS n, COUNT(DISTINCT install) AS installs FROM bug_reports GROUP BY k ORDER BY k DESC LIMIT 60`),
  ]);
  // 플레이 통계(plays — fd2-remake 의 POST /v1/play, 전투 한 판에 한 줄) — result 는 win · lose · quit, chapter 0 은 프롤로그, how 는 new · load
  const DAY = `substr(COALESCE(started_at, received_at), 1, 10)`;
  const [pTotal, pChapter, pDays, pVersion, pPlatform] = await db.batch([
    db.prepare(`SELECT COUNT(DISTINCT install) AS installs, COUNT(*) AS plays, SUM(result = 'win') AS wins, SUM(result = 'lose') AS loses, SUM(result = 'quit') AS quits,
                       SUM(seconds) AS secSum, MAX(CASE WHEN result = 'win' THEN chapter END) AS maxChapter, MAX(received_at) AS last FROM plays`),
    db.prepare(`SELECT chapter AS k, SUM(result = 'win') AS wins, SUM(result = 'lose') AS loses, SUM(result = 'quit') AS quits, COUNT(DISTINCT install) AS installs,
                       SUM(platform = 'android') AS phone, AVG(CASE WHEN result = 'win' THEN turns END) AS turns, AVG(CASE WHEN result = 'win' THEN seconds END) AS seconds,
                       SUM(how = 'load') AS loads
                FROM plays GROUP BY chapter ORDER BY chapter`),
    db.prepare(`SELECT ${DAY} AS k, COUNT(DISTINCT install) AS installs, COUNT(*) AS plays, SUM(seconds) AS seconds FROM plays GROUP BY k ORDER BY k DESC LIMIT 60`),
    db.prepare(`SELECT version AS k, COUNT(DISTINCT install) AS installs, COUNT(*) AS plays, SUM(seconds) AS seconds FROM plays GROUP BY k ORDER BY MAX(id) DESC LIMIT 30`),
    db.prepare(`SELECT platform || CASE WHEN mobile_view = 1 AND platform <> 'android' THEN ' · 모바일 화면' ELSE '' END AS k, COUNT(DISTINCT install) AS installs,
                       COUNT(*) AS plays, SUM(seconds) AS seconds FROM plays GROUP BY k ORDER BY installs DESC`),
  ]);
  return { total: total.results[0], status: status.results, version: version.results, platform: platform.results, where: where.results, days: days.results,
    plays: { total: pTotal.results[0], chapters: pChapter.results, days: pDays.results, versions: pVersion.results, platforms: pPlatform.results } };
}

// 맨 위 오버뷰(관리자만) — 게임마다 플레이 시간(24시간 · 7일 · 30일 · 전체)과 버그 리포트 수(전체 · 새로 온 것).
// 용의기사2 는 전투 기록의 걸린 시간 합(cached() 6시간), 창세기전3 은 play_days(하루 한 줄이라 바로 읽는다 — 한국 날짜로 오늘 · 7일 · 30일, 파트별 초와 이용자 수). 리포트 수는 바로 센다.
async function overview(env) {
  const ago = (ms) => new Date(Date.now() - ms).toISOString();
  const day = ago(864e5), week = ago(7 * 864e5), month = ago(30 * 864e5);
  const sums = (db, table, at) => db.prepare(
    `SELECT COALESCE(SUM(CASE WHEN ${at} >= ? THEN seconds END), 0) AS day, COALESCE(SUM(CASE WHEN ${at} >= ? THEN seconds END), 0) AS week,
            COALESCE(SUM(CASE WHEN ${at} >= ? THEN seconds END), 0) AS month,
            COALESCE(SUM(seconds), 0) AS total FROM ${table}`).bind(day, week, month).first();
  const play = JSON.parse(await cached(env, 'overview-play3', async () => ({
    fd2: await sums(env.FD2_DB, 'plays', 'received_at'),
  })));
  const since = [koreanDay(), koreanDay(6), koreanDay(29), ''];
  const dowPlay = await env.DB.prepare(['day', 'week', 'month', 'total'].map((k) =>
    `SELECT '${k}' AS k, COALESCE(SUM(p1), 0) AS p1, COALESCE(SUM(p2), 0) AS p2, COALESCE(SUM(users), 0) AS users, COUNT(*) AS days FROM play_days WHERE day >= ?`).join(' UNION ALL ')).bind(...since).all();
  play.dow = Object.fromEntries(dowPlay.results.map(({ k, ...v }) => [k, v]));
  const count = (db, table) => db.prepare(`SELECT COUNT(*) AS total, COALESCE(SUM(status = 'new'), 0) AS fresh FROM ${table}`).first();
  const [dow, fd2, games] = await Promise.all([count(env.DB, 'bug_reports'), count(env.FD2_DB, 'bug_reports'), count(env.GAMES_DB, 'bug_reports')]);
  return json({ play, bugs: { dow, fd2, games } });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url), { pathname } = url;
    try {
      if (request.method === 'POST' && pathname === '/v1/battle') return await postBattle(request, env);
      if (request.method === 'GET' && pathname === '/v1/top') return jsonText(await cached(env, 'top', () => getTop(env)));
      if (request.method === 'GET' && pathname === '/v1/dashboard') return await dashboard(env);
      if (request.method === 'POST' && pathname === '/v1/bug') return await postBug(request, env, url);
      if (request.method === 'GET' && pathname === '/v1/fd2/summary') {
        if (!isAdmin(request, env)) return json({ error: 'unauthorized' }, 401);
        return jsonText(await cached(env, 'fd2-summary', () => fd2Summary(env)));
      }
      if (request.method === 'GET' && pathname === '/v1/overview') {
        if (!isAdmin(request, env)) return json({ error: 'unauthorized' }, 401);
        return await overview(env);
      }
      if (request.method === 'GET' && pathname === '/v1/bugs/mine') return await myBugs(url, env);
      if (pathname === '/v1/bugs' || pathname.startsWith('/v1/bugs/')) {
        if (!isAdmin(request, env)) return json({ error: 'unauthorized' }, 401);
        if (request.method === 'GET' && pathname === '/v1/bugs') return await listBugs(url, env);
        const shotOf = pathname.match(/^\/v1\/bugs\/(\d{1,12})\/shot$/);
        if (request.method === 'GET' && shotOf) return await getBugShot(Number(shotOf[1]), env);
        const m = pathname.match(/^\/v1\/bugs\/(\d{1,12})\/status$/);
        if (request.method === 'POST' && m) return await setBugStatus(Number(m[1]), request, url, env);
        return json({ error: 'not found' }, 404);
      }
      if (request.method === 'GET' && (pathname === '/dashboard' || pathname === '/'))
        return new Response(DASHBOARD_HTML, { headers: { 'content-type': 'text/html; charset=utf-8' } });
      return json({ error: 'not found' }, 404);
    } catch (e) {
      // wrangler tail 로 원인을 보게 남긴다 — D1 하루 읽기 한도가 차면 여기로 온다(code 7500).
      console.error(e && e.stack || e);
      return json({ error: 'server error' }, 500);
    }
  },
};
