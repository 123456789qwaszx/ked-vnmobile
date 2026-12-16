// 터치 기기에서 키보드가 올라와 보이는 높이가 줄어드는 것을 창 높이를 줄여 흉내 낸다.
const { chromium } = require('playwright'); const path = require('path');
(async () => { const b = await chromium.launch(); const res = [];
 for (const w of [320, 360, 412]) { const ctx = await b.newContext({ viewport: { width: w, height: 800 }, hasTouch: true, isMobile: true }); const p = await ctx.newPage();
  await p.goto('file://' + path.resolve(process.argv[2])); await p.waitForSelector('#scr .tx'); await p.click('#gofull');
  const tops = () => p.evaluate(() => { const b = document.querySelector('#scr .body'); return [...document.querySelectorAll('#scr .ln')].map(r => Math.round(r.getBoundingClientRect().top - b.getBoundingClientRect().top + b.scrollTop)); });
  const t0 = await tops();
  await p.tap('#scr .tx[data-id="m12"]'); await p.setViewportSize({ width: w, height: 480 }); await p.waitForTimeout(900);
  const t1 = await tops();
  res.push({ w, ...(await p.evaluate(() => { const bar = document.getElementById('bar'), r = bar.getBoundingClientRect(), d = document.getElementById('dev').getBoundingClientRect(); const g = getSelection(); const cr = g.rangeCount ? g.getRangeAt(0).getClientRects()[0] : null; return { place: bar.parentNode.id, barBottom: Math.round(r.bottom), devH: Math.round(d.height), vv: Math.round(visualViewport.height), hidden: bar.hidden, caretAboveBar: cr ? cr.bottom <= r.top : null, cls: bar.className, lft: bar.querySelector('.lft').scrollWidth - bar.querySelector('.lft').clientWidth }; })), shift: t1.map((v, i) => v - t0[i]) });
  await ctx.close(); }
 console.log(JSON.stringify(res)); await b.close(); })();
