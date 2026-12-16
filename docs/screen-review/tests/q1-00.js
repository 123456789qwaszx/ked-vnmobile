// Q1-00 수정본 1 — R01 · R08의 통과 기준.
const { chromium } = require('playwright'); const path = require('path');
const URL = 'file://' + path.resolve(process.argv[2]);
const SAMPLE = '잠깐, 내 말 좀 들어 봐.';
const out = []; const ok = (m, r, name, pass, info) => out.push({ m, r, name, pass: !!pass, info });
(async () => {
  const b = await chromium.launch();
  for (const mode of [{ name: '틀 360×800', frame: true }, { name: '320×800 가득', w: 320 }, { name: '360×800 가득', w: 360 }, { name: '412×800 가득', w: 412 }]) {
    const M = mode.name;
    const ctx = await b.newContext({ viewport: mode.frame ? { width: 1200, height: 1000 } : { width: mode.w, height: 800 } });
    const p = await ctx.newPage(); const errs = []; p.on('pageerror', e => errs.push(String(e))); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
    await p.goto(URL); await p.waitForSelector('#dev .row'); if (!mode.frame) await p.click('#gofull');
    const S = () => p.evaluate(() => { const s = window.__ked.S(); return { screen: s.screen, kb: s.kb, review: s.review, anchor: s.anchor, save: s.save.mode + ':' + s.save.n, merged: s.merged, sheet: s.sheet, panel: s.panel, mode: s.mode, player: s.player, sub: s.sub }; });
    const act = (a, x = '') => p.click(`#dev [data-act="${a}"]${x}`);
    const sysBack = async () => { if (await p.isVisible('#fullbar')) await p.click('#sysfull'); else await p.click('#sysback'); await p.waitForTimeout(40); };
    const chip = () => p.textContent('#savechip'); const meta = () => p.evaluate(() => (document.getElementById('m12') || {}).textContent);
    const stat = () => p.evaluate(() => { const e = document.getElementById('mergestat'); return e && !e.hidden ? e.textContent : null; });
    const reset = async () => { if (await p.isVisible('#fullbar')) await p.click('#exitfull'); await p.click('#reset'); if (!mode.frame) await p.click('#gofull'); };

    // R08 — 직접 치기
    await act('resume'); await p.click('#t12'); await p.keyboard.press('Control+A'); await p.keyboard.insertText(SAMPLE);
    const a1 = [await chip(), await meta(), await stat()]; await p.waitForTimeout(1050); const a2 = [await chip(), await meta(), await stat(), (await S()).review];
    await reset(); await act('resume'); await act('sample'); await p.waitForTimeout(30);
    const b1 = [await chip(), await meta(), await stat()]; await p.waitForTimeout(1050); const b2 = [await chip(), await meta(), await stat(), (await S()).review];
    ok(M, 'R08', '직접 치기와 예시 넣기가 같은 규칙으로 바뀐다', JSON.stringify(a1) === JSON.stringify(b1) && JSON.stringify(a2) === JSON.stringify(b2) && a1[0] === '● 쓰는 중' && a2[0] === '● 기기에 저장됨 · 대기 3' && /박자/.test(a2[1]) && /다시 볼 것 1/.test(a2[2]), { a1, a2, b1, b2 });
    // 멈추기 전에 넘어가면 바로 저장하고 합친다
    await reset(); await act('resume'); await p.click('#t12'); await p.keyboard.press('Control+A'); await p.keyboard.insertText(SAMPLE);
    await p.evaluate(() => { const t = document.getElementById('t12'); t.setSelectionRange(3, 3); });
    await act('tostaging'); let s = await S();
    const labels = await p.evaluate(() => [...document.querySelectorAll('#dev .acc button')].map(b => b.textContent));
    ok(M, 'R08', '화면을 넘기면 바로 저장하고 합친다. 선택지의 말', s.screen === 'staging' && s.review === 'beat' && s.sub === 'review' && /^pending/.test(s.save) && labels.join('|') === '글 끝에 그대로 두고 확인|박자 옮기기', { s, labels });
    // R01 — 연출에서 뒤로: 위쪽 ←와 기기의 뒤로, 커서 복원
    await act('toscript'); const c1 = await p.evaluate(() => { const t = document.getElementById('t12'); return { s: t.selectionStart, f: document.activeElement === t }; }); const s1 = (await S()).screen;
    await act('tostaging'); await sysBack(); const c2 = await p.evaluate(() => { const t = document.getElementById('t12'); return { s: t.selectionStart, f: document.activeElement === t }; }); const s2 = (await S()).screen;
    ok(M, 'R01', '연출 → 대본: 위쪽 ←와 기기의 뒤로가 같은 줄, 같은 커서', s1 === 'script' && s2 === 'script' && c1.s === 3 && c2.s === 3 && c1.f && c2.f, { c1, c2 });
    // 그대로 두기 · 되돌리기 · 옮기기
    await act('tostaging'); await act('confirm'); s = await S(); const k = { review: s.review, anchor: s.anchor };
    await act('undo'); s = await S(); const u = { review: s.review, anchor: s.anchor };
    await p.click('#dev .ab [data-act="toscript"]'); await act('tostaging'); await act('place'); await p.click('#dev [data-act="word"][data-i="1"]'); s = await S(); const mv = { review: s.review, anchor: s.anchor };
    await act('undo'); s = await S(); const u2 = { review: s.review, anchor: s.anchor };
    ok(M, 'R08', '그대로 두면 글 끝에 남고, 옮기면 낱말 앞으로. 둘 다 딱지가 풀리고 되돌리면 함께 돌아온다', k.review === false && k.anchor === null && u.review === 'beat' && u.anchor === null && mv.review === false && mv.anchor === 1 && u2.review === 'beat' && u2.anchor === null, { k, u, mv, u2 });
    await p.click('#dev [data-act="word"][data-i="1"]');
    // 재생 창
    await act('play'); s = await S(); const note = await p.textContent('#dev .sheet2 .shn');
    await act('playgo', '[data-from="line"]'); const pl = await S(); const rep = await p.textContent('#dev .pl .rep');
    await sysBack(); const afterPl = await S();
    ok(M, 'R01', '「이 줄부터」: 틀기 전에 알리고, 돌아오면 연출 화면 그대로', s.sheet === 'play' && /이어하기 저장을 덮는다/.test(note) && pl.screen === 'player' && pl.mode === 'play' && /12번째 줄부터 일반 재생/.test(rep) && afterPl.screen === 'staging' && afterPl.anchor === 1, { pl, afterPl });
    // 확인 실패
    await p.evaluate(() => { document.getElementById('fail').checked = true; }); await act('check'); s = await S();
    ok(M, 'R01', '확인 요청이 실패해도 일반 재생으로 넘어가지 않는다', s.screen === 'staging' && s.player && s.player.ok === false && !(await p.isVisible('#dev .pl')), s);
    await p.click('#dev .toast [data-act="check"]'); s = await S(); ok(M, '최종3', '다시 고르지 않고 재시도', s.screen === 'player' && s.mode === 'check' && s.player.ok, s);
    await sysBack();
    // 대본 → 홈 → 목록
    await p.click('#dev .ab [data-act="toscript"]'); await p.waitForTimeout(30);
    const lab = await p.getAttribute('#dev [data-act="up"]', 'aria-label'); const pla = await p.getAttribute('#dev [data-act="playmenu"]', 'aria-label');
    await act('up'); const h1 = (await S()).screen; await p.click('#dev .ab .ib'); const l1 = (await S()).screen; await act('resume');
    await sysBack(); const kb = await S(); await sysBack(); const h2 = (await S()).screen; await sysBack(); const l2 = (await S()).screen;
    ok(M, 'R01', '대본 → 홈 → 목록: 위쪽 ←와 기기의 뒤로가 같다 (기기의 뒤로는 키보드부터)', lab === '프로젝트 홈으로' && pla === '이 줄부터 재생' && h1 === 'home' && l1 === 'list' && kb.screen === 'script' && !kb.kb && h2 === 'home' && l2 === 'list', { lab, pla, h1, l1, kb, h2, l2 });
    // 대본의 ▶
    await act('resume'); await act('playmenu'); const two = await p.evaluate(() => [...document.querySelectorAll('#dev .sheet2 button')].map(b => b.textContent));
    await act('playgo', '[data-from="0"]'); const st = await S(); const rep2 = await p.textContent('#dev .pl .rep'); await sysBack(); const bk = await S();
    ok(M, 'R01', '대본의 ▶: 이 줄부터가 먼저, 처음부터 재생은 따로', two[0] === '12번째 줄부터 재생' && two[1] === '에피소드 처음부터 재생' && st.mode === 'start' && /처음부터 일반 재생/.test(rep2) && bk.screen === 'script', { two, st, bk });
    // B안: 패널이 열려 있으면 그것부터
    await p.evaluate(() => { document.activeElement && document.activeElement.blur(); }); if (await p.isVisible('#fullbar')) await p.click('#exitfull'); await p.click('#vB'); if (!mode.frame) await p.click('#gofull');
    await act('tostaging'); const pb = await S(); const lb = await p.getAttribute('#dev [data-act="up"]', 'aria-label'); await act('up'); const pc = await S();
    await act('tostaging'); await sysBack(); const pd = await S();
    ok(M, 'R01', 'B안: 패널이 열려 있으면 위쪽 ←도 기기의 뒤로도 패널부터 닫는다', pb.panel === 'half' && lb === '연출 패널 닫기' && pc.panel === 'closed' && pc.screen === 'script' && pd.panel === 'closed' && pd.screen === 'script', { pb, pc, pd });
    const ov = await p.evaluate(() => [...document.querySelectorAll('#dev .ab,#dev .acc')].filter(e => e.scrollWidth > e.clientWidth + 1).length);
    ok(M, '넘침', '위 막대와 아래 단추 줄에 가로 넘침 없음', ov === 0, ov);
    ok(M, '오류', '콘솔 오류 없음', errs.length === 0, errs);
    await ctx.close();
  }
  await b.close();
  const sum = {}; out.forEach(o => { sum[o.m] = sum[o.m] || [0, 0]; sum[o.m][o.pass ? 0 : 1]++; }); console.log('SUMMARY', JSON.stringify(sum));
  out.filter(o => !o.pass).forEach(f => console.log('FAIL', f.m, '|', f.r, '|', f.name, '|', (JSON.stringify(f.info) || '').slice(0, 700)));
  if (process.env.KED_RESULT) require('fs').writeFileSync(process.env.KED_RESULT, JSON.stringify(out, null, 1));
})().catch(e => { console.log('ERR', String(e).slice(0, 1500)); process.exit(1); });
