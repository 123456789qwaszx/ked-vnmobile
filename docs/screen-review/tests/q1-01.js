// Q1-01 수정본 1 — 인계 문서의 통과 기준을 화면 크기별로 확인한다.
const { chromium } = require('playwright');
const path = require('path');
const URL = 'file://' + path.resolve(process.argv[2]);
const SENT = '미안. 다음 버스는 없어. 그러니까 지금 말해. 듣고 있을게.';
const out = [];
const ok = (mode, r, name, pass, info) => out.push({ mode, r, name, pass: !!pass, info });

async function open(b, mode) {
  // mode: {w, coarse, full}
  const ctx = await b.newContext(mode.frame ? { viewport: { width: 1200, height: 1000 } } : { viewport: { width: mode.w, height: mode.h || 800 }, hasTouch: !!mode.coarse, isMobile: !!mode.coarse });
  const p = await ctx.newPage();
  p.errs = []; p.on('pageerror', e => p.errs.push(String(e))); p.on('console', m => { if (m.type() === 'error') p.errs.push(m.text()); });
  await p.goto(URL); await p.waitForSelector('#scr .tx'); await p.waitForTimeout(500);
  if (!mode.frame) { await p.click('#gofull'); await p.waitForTimeout(100); }
  return { ctx, p };
}
const S = p => p.evaluate(() => { const s = window.__ked.S(); return { screen: s.screen, ep: s.ep, focus: s.focus, kb: s.kb, caret: s.caret, ret: s.ret && { ep: s.ret.ep, focus: s.ret.focus }, save: s.save.mode + ':' + s.save.n, sheet: s.sheet, stgList: s.stgList, recent: s.recent.slice(), menu: s.menu }; });
const tapTx = async (p, id) => { await p.click(`#scr .tx[data-id="${id}"]`); await p.waitForTimeout(60); };
const setCaret = async (p, s, e) => { await p.evaluate(([s, e]) => { const el = document.querySelector('#scr .ln.cur .tx'); const w = document.createTreeWalker(el, NodeFilter.SHOW_TEXT); let t, a = null, b = null, n = 0; while ((t = w.nextNode())) { if (!a && s <= n + t.length) a = [t, s - n]; if (!b && e <= n + t.length) b = [t, e - n]; n += t.length; } const r = document.createRange(); r.setStart(a[0], a[1]); r.setEnd(b[0], b[1]); const g = getSelection(); g.removeAllRanges(); g.addRange(r); }, [s, e == null ? s : e]); await p.waitForTimeout(60); };
const sel = p => p.evaluate(() => { const g = getSelection(); const el = document.querySelector('#scr .ln.cur .tx'); if (!el || !g.rangeCount || !el.contains(g.anchorNode)) return null; const r = g.getRangeAt(0); const pre = document.createRange(); pre.selectNodeContents(el); pre.setEnd(r.startContainer, r.startOffset); return { s: pre.toString().length, text: g.toString(), focused: document.activeElement === el }; });
const curText = p => p.evaluate(() => { const el = document.querySelector('#scr .ln.cur .tx'); return el ? el.textContent : null; });
const caretVisible = p => p.evaluate(() => { const g = getSelection(); if (!g.rangeCount) return false; const r = document.createRange(); r.setStart(g.focusNode, g.focusOffset); r.collapse(true); const rc = r.getClientRects()[0] || g.focusNode.parentElement.getBoundingClientRect(); const b = document.querySelector('#scr .body').getBoundingClientRect(); return rc.top >= b.top - 1 && rc.bottom <= b.bottom + 1; });
const setBox = (p, id, on) => p.evaluate(([id, on]) => { const b = document.getElementById(id); b.checked = on; b.dispatchEvent(new Event('change', { bubbles: true })); }, [id, on]);
const sysBack = async p => { if (await p.isVisible('#fullbar')) await p.click('#sysfull'); else await p.click('#sysback'); };
const act = (p, a, extra = '') => p.click(`#scr [data-act="${a}"]${extra}`);
const stgFrame = p => p.frames().find(f => f !== p.mainFrame());
const F = (p, a) => stgFrame(p).click(`[data-a="${a}"]`);
const FS = p => stgFrame(p).evaluate(() => ({ idx, line: lines[idx] && lines[idx].id, id, frame, filter: filter.slice(), layer, inList, origin, result, mode, lost: lines.filter(l => l.cs.some(c => c.lost)).map(l => l.id), cs12: (lines.find(l => l.id === 'm12') || { cs: [] }).cs.map(c => [c.t, c.a, c.d]) }));
const newLine = async (p) => { await tapTx(p, 'm14'); await act(p, 'newline'); await p.waitForTimeout(60); await p.keyboard.insertText(SENT); await p.waitForTimeout(60); };
const marks = p => p.evaluate(() => [...document.querySelectorAll('#scr .ln')].map(r => ({ id: r.dataset.id, dot: !!r.querySelector('.dotb'), chip: !!r.querySelector('.chipw') })).filter(x => x.dot || x.chip));

async function run(b, mode) {
  const M = mode.name;
  let { ctx, p } = await open(b, mode);

  // ── R02 쓰던 위치 ──
  await newLine(p); await setCaret(p, 3);
  await act(p, 'toc'); await act(p, 'goep', '[data-id="counter"]'); await p.waitForTimeout(60);
  let s = await S(p); ok(M, 'R02', '다른 에피소드로 감', s.ep === 'counter' && s.ret && s.ret.ep === 'makcha', s);
  await act(p, 'ret'); await p.waitForTimeout(80);
  const vis1 = await caretVisible(p); const sl1 = await sel(p);
  await p.keyboard.insertText('잠깐'); await p.waitForTimeout(60);
  let t = await curText(p);
  ok(M, 'R02', '목차 왕복 뒤 문장 가운데에 입력', t === '미안.잠깐 다음 버스는 없어. 그러니까 지금 말해. 듣고 있을게.', t);
  ok(M, 'R02', '돌아왔을 때 커서가 보이고 초점이 있다', vis1 && sl1 && sl1.focused && sl1.s === 3, { vis1, sl1 });
  // 범위 고르기: '다음 버스'
  const i0 = t.indexOf('다음 버스'); await setCaret(p, i0, i0 + 5);
  await act(p, 'toc'); await act(p, 'goep', '[data-id="counter"]'); await act(p, 'ret'); await p.waitForTimeout(80);
  let sl = await sel(p); ok(M, 'R02', '목차 왕복 뒤 고른 범위 유지', sl && sl.text === '다음 버스' && sl.s === i0, sl);
  // 대본 → 연출 → 대본 (범위)
  await act(p, 'tostaging'); await p.waitForTimeout(350);
  s = await S(p); let fs = await FS(p);
  ok(M, 'R07', '띠의 「연출 →」이 고른 줄의 연출 화면을 연다', s.screen === 'staging' && !fs.inList && fs.line === 'n1' && fs.origin === 'script', { s, fs });
  const addVisible = await stgFrame(p).evaluate(() => { const b = document.querySelector('.inspect [data-a="add"]'); const r = b && b.getBoundingClientRect(); return !!b && r.width > 0 && r.bottom <= innerHeight; });
  ok(M, 'R07', '연출이 없는 줄에서 「연출 추가」가 보인다', addVisible && fs.cs12.length === 3, addVisible);
  await stgFrame(p).click('#head [data-a="back"]'); await p.waitForTimeout(150);
  sl = await sel(p); s = await S(p);
  ok(M, 'R02', '연출 왕복 뒤 고른 범위 유지 (위쪽 ←)', s.screen === 'script' && sl && sl.text === '다음 버스' && sl.s === i0 && sl.focused, { s, sl });
  // 대본 → 연출 → 대본 (커서) — 기기의 뒤로
  await setCaret(p, 3); await act(p, 'tostaging'); await p.waitForTimeout(300);
  await sysBack(p); await p.waitForTimeout(150);
  await p.keyboard.insertText('음, '); await p.waitForTimeout(60); t = await curText(p);
  ok(M, 'R02', '연출 왕복 뒤 커서 자리에 입력 (기기의 뒤로)', t.startsWith('미안.음, 잠깐 다음'), t);
  ok(M, 'R01', '연출 상세: 위쪽 ←와 기기의 뒤로가 같은 곳(대본의 같은 줄)', (await S(p)).focus === 'n1' && (await S(p)).screen === 'script', await S(p));

  // ── R05 화자 바꾸기 ──
  await setCaret(p, 3); const before = await curText(p);
  const quick = async n => { await act(p, 'quick', `[data-sp="${n}"]`); await p.waitForTimeout(40); };
  const spk = () => p.evaluate(() => document.querySelector('#scr .ln.cur .spk .nm').textContent);
  const seq = [];
  await quick('유나'); seq.push([await spk(), await sel(p), (await S(p)).kb]);
  await quick('도현'); seq.push([await spk(), await sel(p), (await S(p)).kb]);
  ok(M, 'R05', '띠에서 유나 → 도현: 키보드와 커서 그대로', seq.every(x => x[1] && x[1].s === 3 && x[1].focused && x[2]) && seq[0][0] === '유나' && seq[1][0] === '도현', seq);
  await act(p, 'speaker', '.all'); await p.waitForTimeout(60);
  const pin = await p.evaluate(() => { const a = document.querySelector('#sppin .pinrow'), l = document.getElementById('splist'); return { pinned: !!a && a.getBoundingClientRect().bottom <= l.getBoundingClientRect().top + 1, text: a && a.textContent }; });
  await p.fill('#q', 'ㅁㅈ'); const pinStill = await p.evaluate(() => !!document.querySelector('#sppin .pinrow') && [...document.querySelectorAll('#splist .trow')].map(e => e.textContent.trim()));
  await p.click('#sppin .pinrow'); await p.waitForTimeout(80);
  const a3 = [await spk(), await sel(p), (await S(p)).kb];
  ok(M, 'R05', '전체 화자 창: 「지문」이 맨 위에 고정, 고르면 커서와 키보드 복원', pin.pinned && a3[0] === '지문' && a3[1] && a3[1].s === 3 && a3[1].focused && a3[2], { pin, pinStill, a3 });
  await act(p, 'speaker', '.all'); await p.fill('#q', 'ㅁㅈ'); await p.click('#splist [data-sp="민재"]'); await p.waitForTimeout(80);
  const a4 = [await spk(), await sel(p), await curText(p), (await S(p)).recent];
  ok(M, 'R05', '자음으로 찾은 다른 인물: 그 줄만 바뀌고 글은 그대로', a4[0] === '민재' && a4[1].s === 3 && a4[2] === before && a4[3][0] === '민재', a4);
  const others = await p.evaluate(() => [...document.querySelectorAll('#scr .ln')].map(r => r.querySelector('.spk .nm').textContent).join(','));
  ok(M, 'R05', '다른 줄의 화자와 연출 표시는 그대로', others.startsWith('지문,도현,유나,유나,도현,유나,민재') && (await marks(p)).length === 5, { others, m: await marks(p) });
  // 조합 중 Enter — 새 줄이 하나만
  const cdp = await ctx.newCDPSession(p);
  const rows0 = await p.locator('#scr .ln').count();
  await p.evaluate(() => { const el = document.querySelector('#scr .ln.cur .tx'); const r = document.createRange(); r.selectNodeContents(el); r.collapse(false); const g = getSelection(); g.removeAllRanges(); g.addRange(r); });
  await cdp.send('Input.imeSetComposition', { text: '한', selectionStart: 1, selectionEnd: 1 });
  await p.keyboard.press('Enter'); await p.waitForTimeout(120);
  const mid = await p.locator('#scr .ln').count();
  await cdp.send('Input.insertText', { text: '한' }); await p.waitForTimeout(400);
  const rows1 = await p.locator('#scr .ln').count();
  const prevText = await p.evaluate(() => { const r = document.querySelector('#scr .ln.cur'); return r.previousElementSibling.querySelector('.tx').textContent.slice(-3); });
  ok(M, 'R05', '조합 중 Enter: 조합이 끝난 뒤 새 줄 하나만, 조합하던 글자는 앞 줄에 남는다 (모의 조합)', mid === rows0 && rows1 - rows0 === 1 && /한$/.test(prevText), { rows0, mid, rows1, prevText });
  await ctx.close();

  // ── R01 뒤로 가기와 재생 ──
  ({ ctx, p } = await open(b, mode));
  const dest = async (how) => { await (how === 'top' ? p.click('#scr .ab .ib >> nth=0') : sysBack(p)); await p.waitForTimeout(80); return (await S(p)).screen; };
  const d1 = await dest('top'); const d2 = await dest('top'); await act(p, 'resumeproj');
  const e1 = await dest('sys'); await sysBack(p); const e2 = (await S(p)).screen; await act(p, 'resumeproj'); await p.waitForTimeout(60);
  ok(M, 'R01', '대본 → 홈 → 목록: 위쪽 ←와 기기의 뒤로가 같다', d1 === 'home' && d2 === 'list' && e1 === 'home' && e2 === 'list' && (await S(p)).screen === 'script', { d1, d2, e1, e2 });
  // 키보드가 열려 있으면 기기의 뒤로는 키보드부터
  await tapTx(p, 'm12'); await setCaret(p, 4);
  await sysBack(p); await p.waitForTimeout(80); s = await S(p);
  const k1 = s.screen === 'script' && !s.kb; await sysBack(p); await p.waitForTimeout(80);
  ok(M, 'R01', '기기의 뒤로: 키보드를 먼저 닫고, 다음에 홈', k1 && (await S(p)).screen === 'home', s);
  await act(p, 'resumeproj'); await p.waitForTimeout(60);
  // 목차가 열려 있을 때
  await tapTx(p, 'm12'); await setCaret(p, 4); await act(p, 'toc'); await sysBack(p); await p.waitForTimeout(80);
  const sA = await sel(p); await act(p, 'toc'); await act(p, 'closetoc'); await p.waitForTimeout(80); const sB = await sel(p);
  ok(M, 'R01', '목차: 닫으면 고르던 것이 그대로 (✕와 기기의 뒤로)', sA && sB && sA.s === 4 && sB.s === 4 && sA.focused && sB.focused, { sA, sB });
  // 다른 에피소드에 가 있을 때
  await act(p, 'toc'); await act(p, 'goep', '[data-id="counter"]'); const lab = await p.getAttribute('#scr [data-act="up"]', 'aria-label');
  await act(p, 'up'); await p.waitForTimeout(80); const r1 = await S(p); const r1s = await sel(p);
  await act(p, 'toc'); await act(p, 'goep', '[data-id="counter"]'); await sysBack(p); await p.waitForTimeout(80); const r2 = await S(p);
  ok(M, 'R01', '다른 에피소드에서: 둘 다 쓰던 곳으로 (표에 없는 출발점)', lab === '쓰던 곳으로' && r1.ep === 'makcha' && r2.ep === 'makcha' && r1.focus === 'm12' && r1s && r1s.s === 4, { lab, r1, r2, r1s });
  // ▶
  await sysBack(p); await p.waitForTimeout(60);       // 키보드 닫기
  await p.evaluate(() => { const s = window.__ked.S(); s.focus = null; s.caret = null; document.querySelectorAll('#scr .ln').forEach(r => r.classList.remove('cur')); });
  const pl = await p.getAttribute('#scr [data-act="playmenu"]', 'aria-label');
  await act(p, 'playmenu'); await p.waitForTimeout(60);
  const noSel = await p.evaluate(() => ({ dis: document.querySelector('#scr .sheet2 [data-from="line"]').disabled, warn: (document.querySelector('#scr .sheet2 .shn.warn') || {}).textContent, note: document.querySelector('#scr .sheet2 .shn').textContent, start: !!document.querySelector('#scr .sheet2 [data-from="0"]') }));
  ok(M, 'R01', '▶: 고른 줄이 없으면 줄을 고르라고 알린다. 처음부터 재생은 따로 있다', pl === '고른 줄부터 재생' && noSel.dis && /먼저/.test(noSel.warn) && noSel.start && /이어하기 저장을 덮는다/.test(noSel.note), { pl, noSel });
  await sysBack(p); await p.waitForTimeout(60);
  await tapTx(p, 'm12'); await setCaret(p, 4); await act(p, 'playmenu'); await p.waitForTimeout(60);
  const lbl = await p.textContent('#scr .sheet2 [data-from="line"]');
  await act(p, 'play', '[data-from="line"]'); await p.waitForTimeout(60); const ps = await S(p); const ptext = await p.textContent('#scr .pl .rep');
  await sysBack(p); await p.waitForTimeout(80); const back1 = await sel(p);
  ok(M, 'R01', '▶: 고른 줄부터 재생 → Player → 돌아오면 커서 그대로', lbl === '12번째 줄부터 재생' && ps.screen === 'player' && /12번째 줄부터/.test(ptext) && back1 && back1.s === 4 && back1.focused, { lbl, ps, ptext, back1 });

  // ── R07 연출로 가는 길 ──
  await sysBack(p); await p.waitForTimeout(60);
  await act(p, 'dot', '[data-id="m10"]'); await p.waitForTimeout(300); fs = await FS(p);
  ok(M, 'R07', '줄의 점 → 그 줄의 타임라인', (await S(p)).screen === 'staging' && fs.line === 'm10' && !fs.inList && fs.id != null, fs);
  await sysBack(p); await p.waitForTimeout(120);
  const dotBox = await p.evaluate(() => { const b = document.querySelector('#scr .dotb'); const a = getComputedStyle(b, '::after'); const r = b.getBoundingClientRect(); return { w: r.width + 14, h: r.height + 8, pos: a.position }; });
  ok(M, 'R07', '점의 누르는 자리가 둘레까지 넓다', dotBox.pos === 'absolute' && dotBox.w >= 32 && dotBox.h >= 30, dotBox);
  await act(p, 'chip', '[data-id="m12"]'); await p.waitForTimeout(300); fs = await FS(p);
  ok(M, 'R07', '「다시 볼 것 · 박자」 → 밀린 박자와 고칠 선택지', fs.line === 'm12' && fs.layer === 'lost', fs);
  const opts = await stgFrame(p).evaluate(() => [...document.querySelectorAll('#overlay .sheet button')].map(b => b.textContent.trim()).filter(Boolean));
  ok(M, 'R08', '선택지의 말: 「글 끝에 그대로 두고 확인」과 낱말들', opts.includes('글 끝에 그대로 두고 확인') && opts.some(o => /내/.test(o)), opts);
  // ── 최종 시험 2: 연출 왕복 ──
  await F(p, 'fix:1'); await F(p, 'add'); await F(p, 'new:1'); await F(p, 'filter'); await F(p, 'solo');
  for (let i = 0; i < 3; i++) await F(p, 'change:d:1');
  const tm = await stgFrame(p).evaluate(() => { const l = lines.find(x => x.id === 'm12'); const g = t => { const c = l.cs.find(c => c.t === t); return c && time(c); }; return { face: g(0), cam: g(1), frame }; });
  ok(M, '최종2', '표정 12f · 카메라 15f · 바늘 15f', tm.face === 12 && tm.cam === 15 && tm.frame === 15, tm);
  const before2 = await FS(p);
  await stgFrame(p).click('#foot [data-a="check"]'); await p.waitForTimeout(100); const chk = await FS(p);
  await sysBack(p); await p.waitForTimeout(100); const after2 = await FS(p);
  ok(M, '최종2', '이 시각 확인 → 편집으로: 카메라 선택 · 필터 · 바늘 그대로', chk.layer === 'player' && chk.result.ok && !chk.result.normal && chk.result.f === 15 && after2.layer === '' && after2.id === before2.id && after2.frame === 15 && after2.filter.join() === '1' && (await S(p)).screen === 'staging', { chk, after2 });
  // ── 최종 시험 3: Player 요청 실패 ──
  await setBox(p, 'pfail', true); await p.waitForTimeout(60);
  await stgFrame(p).click('#foot [data-a="check"]'); await p.waitForTimeout(100); const f1 = await FS(p);
  await stgFrame(p).click('#overlay [data-a="retry"]'); await p.waitForTimeout(100); const f2 = await FS(p);
  ok(M, '최종3', 'Player 요청 실패: 일반 재생으로 넘어가지 않고, 다시 고르지 않고 재시도', f1.layer === 'error' && !f1.result.ok && !f1.result.normal && f1.id === before2.id && f2.layer === 'player' && f2.result.ok && f2.result.f === 15, { f1, f2 });
  await sysBack(p); await p.waitForTimeout(80);
  // 대본으로
  await stgFrame(p).click('#head [data-a="back"]'); await p.waitForTimeout(200);
  let mk = await marks(p); s = await S(p);
  const m12 = mk.find(x => x.id === 'm12'), m13 = mk.find(x => x.id === 'm13');
  ok(M, 'R07', '박자를 옮기고 돌아오면 12번째 줄의 딱지만 사라지고 점은 남는다. 13번째 줄의 딱지는 그대로', s.screen === 'script' && m12 && m12.dot && !m12.chip && m13 && m13.chip && m13.dot, mk);
  ok(M, 'R08', '연출을 고치면 저장 표시가 「기기에 저장됨 · 대기 n」으로', /^pending:/.test(s.save) || /^synced/.test(s.save), s.save);
  // 다시 들어가면 그대로
  await act(p, 'dot', '[data-id="m12"]'); await p.waitForTimeout(300); const again = await FS(p);
  ok(M, '최종2', '대본에 다녀와 다시 들어가도 선택 · 필터 · 바늘 그대로', again.id === before2.id && again.frame === 15 && again.filter.join() === '1', again);
  // 되돌리면 딱지가 돌아온다
  for (let i = 0; i < 5; i++) await stgFrame(p).click('#head [data-a="undo"]');
  await stgFrame(p).click('#head [data-a="back"]'); await p.waitForTimeout(200); mk = await marks(p);
  ok(M, 'R08', '되돌리면 박자의 자리와 딱지가 함께 돌아온다', mk.find(x => x.id === 'm12').chip, mk);
  // 그대로 두기
  await act(p, 'chip', '[data-id="m13"]'); await p.waitForTimeout(300); await F(p, 'keep');
  const kept = await stgFrame(p).evaluate(() => { const c = lines.find(l => l.id === 'm13').cs.find(c => c.t === 1); return { a: c.a, lost: !!c.lost }; });
  await stgFrame(p).click('#head [data-a="back"]'); await p.waitForTimeout(200); mk = await marks(p);
  ok(M, 'R08', '그대로 두면 글 끝에 남고 딱지가 풀린다', kept.a === 'end' && !kept.lost && !mk.find(x => x.id === 'm13').chip && mk.find(x => x.id === 'm13').dot, { kept, mk });
  // 연출 탭 → 목록 → 줄 → 뒤로 → 목록
  await act(p, 'navstg'); await p.waitForTimeout(300); fs = await FS(p); s = await S(p);
  const navOn = await p.evaluate(() => { const n = document.querySelector('#scr .nav .on'); return n && n.textContent; });
  ok(M, 'R07', '아래 메뉴의 연출 → 이 에피소드의 연출 줄 목록', s.screen === 'staging' && fs.inList && s.stgList && navOn === '연출', { fs, navOn });
  await stgFrame(p).selectOption('#mode', 'kind'); await stgFrame(p).fill('#query', '유나'); await p.waitForTimeout(60);
  const listed = await stgFrame(p).evaluate(() => document.querySelectorAll('#lrows .lrow').length);
  await stgFrame(p).click('#lrows [data-a^="line:"]'); await p.waitForTimeout(150); const inDet = await FS(p);
  await stgFrame(p).click('#head [data-a="back"]'); await p.waitForTimeout(150); const backList = await FS(p);
  const kept2 = await stgFrame(p).evaluate(() => ({ q: document.getElementById('query').value, mode: document.getElementById('mode').value, n: document.querySelectorAll('#lrows .lrow').length }));
  ok(M, 'R01', '연출 목록에서 들어온 상세 → 찾기와 거르기를 지킨 목록으로', !inDet.inList && inDet.origin === 'list' && backList.inList && kept2.q === '유나' && kept2.mode === 'kind' && kept2.n === listed, { inDet, backList, kept2, listed });
  await stgFrame(p).click('#lrows [data-a^="line:"]'); await p.waitForTimeout(100); await sysBack(p); await p.waitForTimeout(100);
  ok(M, 'R01', '같은 출발점에서 기기의 뒤로도 목록으로', (await FS(p)).inList, await FS(p));
  await sysBack(p); await p.waitForTimeout(150);
  ok(M, 'R01', '연출 탭의 바탕에서 뒤로 → 프로젝트 홈', (await S(p)).screen === 'home', await S(p));
  ok(M, '오류', '콘솔 오류 없음', p.errs.length === 0, p.errs);
  await ctx.close();

  // ── R03 · R04 · R06 · R08 ──
  ({ ctx, p } = await open(b, mode));
  const rowsBefore = await p.evaluate(() => (() => { const b = document.querySelector('#scr .body'); return [...document.querySelectorAll('#scr .ln')].map(r => Math.round(r.getBoundingClientRect().top - b.getBoundingClientRect().top + b.scrollTop)); })());
  const hNot = await p.evaluate(() => [...document.querySelectorAll('#scr .ln')].map(r => Math.round(r.getBoundingClientRect().height)));
  await tapTx(p, 'm12'); await p.waitForTimeout(mode.coarse ? 900 : 100);
  const geo = () => p.evaluate(() => { const bar = document.getElementById('bar'), l = bar.querySelector('.lft'), d = document.getElementById('dev').getBoundingClientRect(), br = bar.getBoundingClientRect();
    const inside = q => { const e = bar.querySelector(q); if (!e) return null; const r = e.getBoundingClientRect(); return r.width > 0 && r.left >= br.left - 0.5 && r.right <= br.right + 0.5 && r.right <= d.right + 0.5 && r.left >= d.left - 0.5; };
    return { place: bar.parentNode.id === 'bot' ? '아래 고정' : '줄 아래', cls: bar.className, barOverflow: bar.scrollWidth - bar.clientWidth, lftOverflow: l.scrollWidth - l.clientWidth, all: inside('.all'), newline: inside('[data-act="newline"]'), staging: inside('[data-act="tostaging"]'), r1: inside('.r1'), r2: inside('.r2'), pageX: document.documentElement.scrollWidth - document.documentElement.clientWidth, topbar: (() => { const a = document.querySelector('#scr .ab'); return a.scrollWidth - a.clientWidth; })() }; });
  let g = await geo();
  ok(M, 'R03', '띠: 가로 넘침 없이 화자 · 다음 줄 · 연출이 온전히 보인다', g.barOverflow <= 0 && g.lftOverflow <= 1 && g.all && g.newline && g.staging && g.topbar <= 0, g);
  const rowsAfter = await p.evaluate(() => (() => { const b = document.querySelector('#scr .body'); return [...document.querySelectorAll('#scr .ln')].map(r => Math.round(r.getBoundingClientRect().top - b.getBoundingClientRect().top + b.scrollTop)); })());
  const sc0 = await p.evaluate(() => document.querySelector('#scr .body').scrollTop);
  const hSel = await p.evaluate(() => Math.round(document.querySelector('#scr .ln.cur').getBoundingClientRect().height - (document.querySelector('#scr .ln.cur .barhere').getBoundingClientRect().height)));
  const upTo = rowsBefore.slice(0, 4).map((v, i) => rowsAfter[i] - v);
  ok(M, 'R04', '줄을 골라도 그 줄과 윗줄이 밀리지 않고 높이가 같다', upTo.every(v => Math.abs(v) <= 1) && Math.abs(hSel - hNot[3]) <= 1, { hNot, hSel, upTo, sc0, place: g.place });
  const count = () => p.evaluate(() => { const br = document.querySelector('#scr .body').getBoundingClientRect(); return [...document.querySelectorAll('#scr .ln')].filter(e => { const r = e.getBoundingClientRect(); return r.top >= br.top - 1 && r.bottom <= br.bottom + 1; }).length; });
  const vis = { kbOpen: await count(), bodyOpen: await p.evaluate(() => Math.round(document.querySelector('#scr .body').getBoundingClientRect().height)), row: hNot[0] }; await sysBack(p); await p.waitForTimeout(80); vis.kbClosed = await count(); vis.bodyClosed = await p.evaluate(() => Math.round(document.querySelector('#scr .body').getBoundingClientRect().height));
  ok(M, 'R04', '온전히 보이는 줄 수 (원본 360×800: 키보드 열림 5 · 닫힘 6)', true, vis);
  const warnSeen = await p.evaluate(() => [...document.querySelectorAll('#scr .ln:not(.cur) .chipw')].length);
  ok(M, 'R04', '고르지 않은 줄에서도 경고 딱지가 보인다', warnSeen >= 1, warnSeen);
  // 긴 화자 이름 + 저장 실패 띠
  await tapTx(p, 'm12'); await act(p, 'speaker', '.all'); await p.click('#splist [data-sp="유나의 어머니"]'); await p.waitForTimeout(mode.coarse ? 900 : 100);
  await setBox(p, 'fail', true); await p.keyboard.insertText(' 제발.'); await p.waitForTimeout(1100);
  g = await geo(); const st = await S(p); const cv = await caretVisible(p); const txt = await curText(p);
  const strip = await p.evaluate(() => { const f = document.getElementById('failstrip'); return !f.hidden && f.getBoundingClientRect().height > 0; });
  ok(M, 'R03', '긴 화자 이름과 저장 실패 안내가 떠도 커서와 핵심 단추가 보인다', strip && cv && g.all && g.newline && g.staging && g.lftOverflow <= 1 && g.barOverflow <= 0, { g, cv, strip });
  ok(M, 'R08', '저장 못 함: 쓴 글이 남는다', /^failed/.test(st.save) && txt.includes(' 제발.'), { save: st.save, txt });
  await act(p, 'retry'); await p.waitForTimeout(100); const st2 = await S(p); const sl2 = await sel(p);
  ok(M, '최종3', '기기 저장 실패 → 다시 입력하지 않고 재시도', /^pending/.test(st2.save) && (await curText(p)) === txt && sl2 && sl2.focused, { save: st2.save, sl2 });
  // 저장 상태의 말
  const chip = () => p.textContent('#savechip');
  await p.keyboard.insertText('!'); const c1 = await chip(); await p.waitForTimeout(1000); const c2 = await chip(); await p.waitForTimeout(2400); const c3 = await chip();
  await setBox(p, 'off', true); await p.keyboard.insertText('?'); await p.waitForTimeout(1100); const c4 = await chip();
  ok(M, 'R08', '저장 표시 다섯 가지', c1 === '쓰는 중' && /^기기에 저장됨 · 대기 \d+$/.test(c2) && c3 === '서버와 같다' && /^오프라인 · 대기 \d+$/.test(c4), { c1, c2, c3, c4 });
  await setBox(p, 'off', false);
  // R06
  await act(p, 'toc'); await p.fill('#q', 'ㅍㅇㅈ');
  const rows = await p.evaluate(() => [...document.querySelectorAll('#toclist .trow')].map(e => e.textContent.trim()));
  await p.click('#toclist [data-id="umbrella"]'); await p.waitForTimeout(60); const u = await S(p);
  await act(p, 'toc'); await p.fill('#q', 'ㅍㅇㅈ'); await p.click('#toclist [data-id="counter"]'); await p.waitForTimeout(60); const c = await S(p);
  await act(p, 'toc'); await p.fill('#q', '계산대'); const rows2 = await p.evaluate(() => [...document.querySelectorAll('#toclist .trow')].map(e => e.textContent.trim()));
  await p.fill('#q', ''); const pinTxt = await p.textContent('#toclist .trow.pin'); await p.click('#toclist .trow.pin'); await p.waitForTimeout(80); const back = await S(p);
  ok(M, 'R06', '「ㅍㅇㅈ」으로 두 에피소드에 들어간다', rows.some(r => /계산대/.test(r)) && rows.some(r => /우산/.test(r)) && u.ep === 'umbrella' && c.ep === 'counter', rows);
  ok(M, 'R06', '「계산대」 찾기는 위의 길과 함께 보이고, 「쓰던 곳」 복귀가 된다', rows2.length === 3 && /계산대/.test(rows2[2]) && /막차 · 12번째 줄/.test(pinTxt) && back.ep === 'makcha' && back.focus === 'm12', { rows2, pinTxt, back });
  ok(M, '오류', '콘솔 오류 없음 (2)', p.errs.length === 0, p.errs);
  await ctx.close();
}

(async () => {
  const b = await chromium.launch();
  const modes = [
    { name: '틀 360×800 (PC)', frame: true },
    { name: '320×800 가득', w: 320 }, { name: '360×800 가득', w: 360 }, { name: '412×800 가득', w: 412 },
    { name: '320×800 가득·터치', w: 320, coarse: true }, { name: '360×800 가득·터치', w: 360, coarse: true }, { name: '412×800 가득·터치', w: 412, coarse: true },
    { name: '360×640 가득', w: 360, h: 640 },
  ];
  const only = process.argv[3];
  for (const m of modes) { if (only && !m.name.includes(only)) continue; try { await run(b, m); } catch (e) { out.push({ mode: m.name, r: 'ERR', name: String(e).slice(0, 600), pass: false }); } }
  await b.close();
  const fails = out.filter(o => !o.pass);
  const sum = {}; out.forEach(o => { sum[o.mode] = sum[o.mode] || [0, 0]; sum[o.mode][o.pass ? 0 : 1]++; });
  console.log('SUMMARY', JSON.stringify(sum));
  fails.forEach(f => console.log('FAIL', f.mode, '|', f.r, '|', f.name, '|', (JSON.stringify(f.info) || '').slice(0, 900)));
  out.filter(o => /보이는 줄 수/.test(o.name) || /밀리지/.test(o.name)).forEach(o => console.log('INFO', o.mode, o.name, JSON.stringify(o.info)));
  if (process.env.KED_RESULT) require('fs').writeFileSync(process.env.KED_RESULT, JSON.stringify(out, null, 1));
})();
