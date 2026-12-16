// 원본 시안에서 인계 문서의 "재현됨" 셋을 다시 해 본다.
const { chromium } = require('playwright');
const path = require('path');
const ORIG = 'file://' + path.resolve(process.argv[2]);
const SENT = '미안. 다음 버스는 없어. 그러니까 지금 말해. 듣고 있을게.';
(async () => {
  const b = await chromium.launch();
  const out = {};
  // R02 — 고운 포인터(PC), 360×800 틀과 모의 키보드
  {
    const p = await b.newPage({ viewport: { width: 1200, height: 1000 } });
    await p.goto(ORIG); await p.waitForSelector('#dev .tx');
    await p.click('#dev .tx[data-id="m14"]');
    await p.click('#dev [data-act="newline"]');
    await p.keyboard.insertText(SENT);
    await p.keyboard.press('Home');
    for (let i = 0; i < 3; i++) await p.keyboard.press('ArrowRight');
    const before = await p.evaluate(() => { const g = getSelection(); return { off: g.anchorOffset, id: document.activeElement.dataset.id }; });
    await p.click('#dev [data-act="toc"]');
    await p.click('#dev [data-act="goep"][data-id="counter"]');
    await p.click('#dev [data-act="ret"]');
    await p.keyboard.insertText('잠깐');
    out.R02 = await p.evaluate((before) => {
      const el = document.querySelector('#dev .ln.cur .tx'), body = document.querySelector('#dev .body');
      const r = el.getBoundingClientRect(), br = body.getBoundingClientRect();
      return { caretBefore: before, textAfter: el.textContent, rowTop: Math.round(r.top - br.top), rowBottom: Math.round(r.bottom - br.top), bodyHeight: Math.round(br.height), rowVisible: r.top >= br.top && r.bottom <= br.bottom };
    }, before);
    // R04 기준 — 같은 화면에서 온전히 보이는 줄 수 (키보드 열림 / 닫힘)
    const count = () => p.evaluate(() => { const br = document.querySelector('#dev .body').getBoundingClientRect(); return [...document.querySelectorAll('#dev .ln')].filter(e => { const r = e.getBoundingClientRect(); return r.top >= br.top - 1 && r.bottom <= br.bottom + 1; }).length; });
    await p.click('#reset'); await p.click('#dev .tx[data-id="m12"]');
    out.R04 = { kbOpen: await count(), rowHeights: await p.evaluate(() => [...document.querySelectorAll('#dev .ln')].map(e => Math.round(e.getBoundingClientRect().height))) };
    await p.evaluate(() => document.activeElement.blur()); await p.waitForTimeout(50);
    out.R04.kbClosed = await count();
    // R06
    await p.click('#dev [data-act="toc"]');
    await p.fill('#q', 'ㅍㅇㅈ');
    out.R06 = await p.evaluate(() => [...document.querySelectorAll('#toclist .trow')].map(e => e.textContent.trim()));
    await p.close();
  }
  // R03 — 거친 포인터(폰), 화면 가득, 폭 셋
  out.R03 = {};
  for (const w of [320, 360, 412]) {
    const ctx = await b.newContext({ viewport: { width: w, height: 800 }, hasTouch: true, isMobile: true });
    const p = await ctx.newPage();
    await p.goto(ORIG); await p.waitForSelector('#dev .tx');
    await p.click('#gofull');
    await p.tap('#dev .tx[data-id="m12"]');
    await p.waitForTimeout(100);
    out.R03[w] = await p.evaluate(() => {
      const bar = document.getElementById('bar'), d = document.getElementById('dev').getBoundingClientRect();
      const btn = bar.querySelector('[data-act="tostaging"]').getBoundingClientRect(), br = bar.getBoundingClientRect();
      return { coarse: document.getElementById('dev').classList.contains('coarse'), barClient: bar.clientWidth, barScroll: bar.scrollWidth, overflow: bar.scrollWidth - bar.clientWidth, stagingRight: Math.round(btn.right), barRight: Math.round(br.right), devRight: Math.round(d.right), hiddenPx: Math.max(0, Math.round(btn.right - br.right)) };
    });
    await ctx.close();
  }
  console.log(JSON.stringify(out, null, 1));
  await b.close();
})();
