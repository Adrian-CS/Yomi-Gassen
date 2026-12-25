// Capturas de pantalla en los tres idiomas. Con el juego en marcha: node docs/media/capturas.js
const { chromium, devices } = require('playwright');
const { readings, languages, toRomaji, flickFor, wait } = require('./comun');

const url = process.env.YOMI_URL || 'http://localhost:8080';

async function capture(browser, code, { locale, names }) {
  const shot = (page, name) => page.screenshot({ path: `${__dirname}/${name}-${code}.png` });
  const desktop = await (await browser.newContext({ locale, viewport: { width: 1000, height: 760 }, deviceScaleFactor: 2 })).newPage();
  const phone = await (await browser.newContext({ ...devices['iPhone 13'], locale })).newPage();
  for (const [page, name] of [[desktop, names[0]], [phone, names[1]]]) {
    await page.goto(url);
    await page.fill('#name', name);
  }

  await desktop.click('form.join >> nth=0 >> button');
  await desktop.selectOption('.settings select >> nth=2', '5');
  for (const bot of [0, 1, 2]) await desktop.click(`.bots button >> nth=${bot}`);
  await phone.fill('#code', await desktop.innerText('.code.big'));
  await phone.click('form.join >> nth=1 >> button');
  await phone.click('button.primary.big');
  await desktop.click('button.primary.big:enabled');

  for (let round = 1; round <= 5; round++) {
    const word = await desktop.innerText('.round .word');
    const reading = readings[word];
    if (round === 1 && await phone.locator('button.link').isVisible()) await phone.click('button.link');
    await wait(2500);
    await desktop.fill('.answer input', toRomaji(reading.slice(0, -1)));
    if (round === 2) await shot(desktop, 'ronda');
    if (round === 2) {
      for (const kana of reading.slice(0, -1)) {
        const { key, direction, modifiers } = flickFor(kana);
        const box = await phone.locator(`.kb-key[aria-label="${key}"]`).boundingBox();
        const [x, y] = [box.x + box.width / 2, box.y + box.height / 2];
        const [dx, dy] = [[0, 0], [-40, 0], [0, -40], [40, 0], [0, 40]][direction];
        await phone.mouse.move(x, y);
        await phone.mouse.down();
        await phone.mouse.move(x + dx, y + dy);
        await phone.mouse.up();
        for (let i = 0; i < modifiers; i++) await phone.locator('.kb-key[aria-label="小゛゜"]').dispatchEvent('pointerdown', { pointerId: 9 })
          .then(() => phone.locator('.kb-key[aria-label="小゛゜"]').dispatchEvent('pointerup', { pointerId: 9 }));
      }
      await shot(phone, 'movil');
    }
    await desktop.fill('.answer input', toRomaji(reading));
    await desktop.press('.answer input', 'Enter');
    await desktop.waitForSelector('.round .reading, .standings', { timeout: 20000 });
    if (round < 5) await desktop.waitForFunction(w => document.querySelector('.round .word')?.textContent !== w, word);
  }

  await desktop.waitForSelector('.standings');
  await shot(desktop, 'resultado');
  await wait(2500);
  await desktop.click('.panel a[href^="repeticion/"]');
  await desktop.waitForSelector('.replay');
  await wait(4500);
  await desktop.click('.controls button.primary');
  await shot(desktop, 'repeticion');
}

(async () => {
  const browser = await chromium.launch();
  await Promise.all(Object.entries(languages).map(([code, language]) => capture(browser, code, language)));
  await browser.close();
})().catch(e => { console.error(e); process.exit(1); });
