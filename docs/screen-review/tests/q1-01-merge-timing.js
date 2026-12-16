// 결정 D9 — 쓰는 도중에는 멈춰도 합치지 않고, 그 줄을 떠날 때 합친다.
const { chromium } = require('playwright'); const path = require('path');
(async () => { const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1200, height: 1000 } });
  await p.goto('file://' + path.resolve(process.argv[2])); await p.waitForSelector('#scr .tx'); await p.waitForTimeout(600);
  const chips = () => p.evaluate(() => [...document.querySelectorAll('#scr .ln')].filter(r => r.querySelector('.chipw')).map(r => r.dataset.id));
  const before = await chips();
  // 10번째 줄의 「놓치면」에 자리 연출이 걸려 있다. 그 낱말을 지운다.
  await p.click('#scr .tx[data-id="m10"]');
  await p.evaluate(() => { const el = document.querySelector('#scr .tx[data-id="m10"]'); el.textContent = '이번 거 첫차까지 기다려야 해.'; el.dispatchEvent(new InputEvent('input', { bubbles: true })); });
  await p.waitForTimeout(1300); const paused = await chips(); const save = await p.textContent('#savechip');
  // 다시 써 넣으면 아무 일도 없어야 한다.
  await p.evaluate(() => { const el = document.querySelector('#scr .tx[data-id="m10"]'); el.textContent = '이번 거 놓치면 첫차까지 기다려야 해.'; el.dispatchEvent(new InputEvent('input', { bubbles: true })); });
  await p.click('#scr .tx[data-id="m11"]'); await p.waitForTimeout(400); const rewritten = await chips();
  // 이번에는 지운 채로 그 줄을 떠난다.
  await p.click('#scr .tx[data-id="m10"]');
  await p.evaluate(() => { const el = document.querySelector('#scr .tx[data-id="m10"]'); el.textContent = '이번 거 첫차까지 기다려야 해.'; el.dispatchEvent(new InputEvent('input', { bubbles: true })); });
  await p.click('#scr .tx[data-id="m11"]'); await p.waitForTimeout(400); const left = await chips();
  const out = { before, paused, save, rewritten, left,
    pass: !paused.includes('m10') && /기기에 저장됨/.test(save) && !rewritten.includes('m10') && left.includes('m10') };
  console.log(JSON.stringify(out)); await b.close(); process.exit(out.pass ? 0 : 1); })();
