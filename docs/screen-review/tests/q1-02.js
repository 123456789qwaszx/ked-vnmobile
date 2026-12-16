// Q1-02 수정본을 혼자 띄워 계획서의 과제와 뒤로 가기를 확인한다.
const { chromium } = require('playwright');
const path = require('path');
const URL = 'file://' + path.resolve(process.argv[2]);
const A = (p, a) => p.click(`[data-a="${a}"]`);
(async () => {
  const b = await chromium.launch();
  const res = [];
  for (const w of [320, 360, 412]) {
    const ctx = await b.newContext({ viewport: { width: w, height: 800 } });
    const p = await ctx.newPage();
    const errs = []; p.on('pageerror', e => errs.push(String(e))); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
    await p.goto(URL); await p.waitForSelector('#head .head');
    const st = () => p.evaluate(() => ({ lines: lines.map(l => ({ n: l.n, lost: isLost(l), cs: l.cs.map(c => [cat(c.t), c.a, c.d, time(c)]) })), idx, id, frame, filter: filter.slice(), layer, inList, origin, result, undo: undo.length }));
    const r = { w };
    r.init = (await st()).lines.filter(l => l.lost).map(l => l.n);
    await A(p, 'lost'); await A(p, 'fix:1');
    await A(p, 'add'); await A(p, 'new:1');
    await A(p, 'filter'); await A(p, 'solo');
    for (let i = 0; i < 3; i++) await A(p, 'change:d:1');
    let s = await st(); const l12 = s.lines.find(l => l.n === 12);
    r.cmds12 = l12.cs; r.lostAfter = s.lines.filter(l => l.lost).map(l => l.n); r.frame = s.frame; r.filter = s.filter;
    await p.click('#foot [data-a="check"]'); s = await st(); r.afterCheck = { layer: s.layer, result: s.result };
    await p.click('.sim [data-a="back"]'); s = await st();   // 기기의 뒤로 (안내 칸 단추) → Player만 닫힌다
    r.afterBack = { layer: s.layer, id: s.id, frame: s.frame, filter: s.filter };
    r.steps = await p.evaluate(() => progress());
    // 실패 → 다시 시도
    await p.evaluate(() => { document.getElementById('fail').checked = true; });
    await p.click('#foot [data-a="check"]'); s = await st(); r.fail = { layer: s.layer, ok: s.result.ok, normal: s.result.normal };
    await p.click('#overlay [data-a="retry"]'); s = await st(); r.retry = { layer: s.layer, ok: s.result.ok, f: s.result.f };
    await p.click('.sim [data-a="back"]');
    // 되돌리기 네 번(지연 3 + 필터는 이력 아님 + 추가 1) 뒤 한 번 더 → 박자와 딱지가 같이 돌아온다
    for (let i = 0; i < 5; i++) await p.click('#head [data-a="undo"]');
    s = await st(); r.undone = { lost: s.lines.filter(l => l.lost).map(l => l.n), cs12: s.lines.find(l => l.n === 12).cs };
    for (let i = 0; i < 5; i++) await p.click('#head [data-a="redo"]');
    // 그대로 두기: 13번째 줄
    await p.click('#head [data-a="list"]'); await p.click('#overlay [data-a="line:4"]');
    await A(p, 'lost'); await A(p, 'keep'); s = await st();
    r.keep13 = { lost: s.lines.filter(l => l.lost).map(l => l.n), cam: s.lines.find(l => l.n === 13).cs.find(c => c[0] === '카메라') };
    await p.click('#head [data-a="undo"]'); s = await st(); r.keep13undo = s.lines.filter(l => l.lost).map(l => l.n);
    // 위쪽 ← : 혼자일 때는 읽기 전용 대본, 한 번 더 누르면 닫힌다
    await p.click('#head [data-a="back"]'); s = await st(); r.topBack = s.layer;
    // 가로 넘침
    await p.evaluate(() => { layer = ''; draw(); });
    r.overflowX = await p.evaluate(() => [...document.querySelectorAll('#edit .tools,#edit .transport,#edit .inspect,#edit .foot,#edit .head,#edit .context')].filter(e => e.scrollWidth > e.clientWidth + 1).map(e => e.className));
    r.errs = errs;
    res.push(r); await ctx.close();
  }
  console.log(JSON.stringify(res, null, 1));
  await b.close();
})();
