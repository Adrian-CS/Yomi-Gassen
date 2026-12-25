// Graba el vídeo del portfolio. Con el juego en marcha y ffmpeg instalado: node docs/media/video.js es|en|ja
// Una sola página muestra a los dos jugadores: el ordenador entra por localhost y el móvil por 127.0.0.1,
// que para el navegador son sitios distintos y por tanto identidades distintas.
const fs = require('fs');
const http = require('http');
const os = require('os');
const path = require('path');
const { execFileSync } = require('child_process');
const { chromium } = require('playwright');
const { readings, languages, toRomaji, flickFor, wait } = require('./comun');

const code = process.argv[2] || 'es';
const port = process.env.YOMI_PORT || 8080;
const { locale, names } = languages[code];
const captions = {
  es: ['Crea una sala y añade bots', 'Un amigo entra desde el móvil', 'En el ordenador se escribe en rōmaji y se convierte en kana',
    'En el móvil, con el teclado flick', 'Fin de la partida', 'Partida rápida: puntúa para la clasificación', 'Tu nivel sube o baja con cada partida',
    'Clasificación por temporada, semana y amigos', 'Tu perfil, con estadísticas e historial', 'Cualquier partida se puede volver a ver'],
  en: ['Create a room and add some bots', 'A friend joins from their phone', 'On desktop, type rōmaji and watch it turn into kana',
    'On mobile, use the flick keyboard', 'End of the match', 'Quick match: ranked play', 'Your rating changes after every match',
    'Leaderboards by season, week and friends', 'Your profile, with stats and match history', 'Watch any match again'],
  ja: ['部屋を作ってボットを追加', '友だちはスマホから参加', 'パソコンではローマ字入力がかなに変わる', 'スマホではフリック入力', '対戦終了',
    'クイックマッチはランキング対象', '対戦のたびにレートが変動', 'シーズン・週間・フレンドのランキング', 'プロフィールで戦績と履歴を確認', '対戦はいつでもリプレイできる'],
}[code];

const stage = `<!DOCTYPE html><meta charset="utf-8"><style>
  body { margin: 0; width: 1280px; height: 720px; overflow: hidden; background: #0d211b; font-family: system-ui, 'Noto Sans JP', sans-serif; }
  #caption { height: 76px; line-height: 76px; text-align: center; color: #f0c75e; font-size: 30px; font-weight: 700; }
  iframe { position: absolute; border: 0; background: #17362c; transform-origin: 0 0; transition: left .6s; }
  #pc { left: 240px; top: 80px; width: 1000px; height: 775px; transform: scale(.8); border-radius: 12px; }
  #movil { left: 1300px; top: 80px; width: 390px; height: 775px; transform: scale(.8); border-radius: 36px; }
  .dos #pc { left: 40px; } .dos #movil { left: 904px; }
  #dedo { position: absolute; width: 26px; height: 26px; margin: -13px; border-radius: 50%; background: #f0c75eaa; border: 2px solid #fff;
    left: 1270px; top: 700px; transition: left .25s, top .25s; pointer-events: none; }
</style><div id="caption"></div><iframe id="pc" src="http://localhost:${port}/"></iframe>
<iframe id="movil" src="http://127.0.0.1:${port}/"></iframe><div id="dedo"></div>`;

(async () => {
  const frames = fs.mkdtempSync(path.join(os.tmpdir(), 'yomi-video-'));
  const browser = await chromium.launch();
  const page = await (await browser.newContext({ locale, viewport: { width: 1280, height: 720 } })).newPage();
  const server = http.createServer((_, response) => response.setHeader('Content-Type', 'text/html').end(stage)).listen(0, '127.0.0.1');
  await new Promise(resolve => server.once('listening', resolve));
  await page.goto(`http://127.0.0.1:${server.address().port}/`);
  const pc = page.frameLocator('#pc');
  const phone = page.frameLocator('#movil');
  await Promise.all([pc, phone].map(f => f.locator('#name').waitFor({ timeout: 60000 })));

  // Cada fotograma llega con su hora; los tramos sin interés se aceleran al montar.
  const taken = [];
  const speeds = [];
  const cdp = await page.context().newCDPSession(page);
  cdp.on('Page.screencastFrame', ({ data, metadata, sessionId }) => {
    const file = path.join(frames, `${String(taken.length).padStart(6, '0')}.jpg`);
    fs.writeFileSync(file, Buffer.from(data, 'base64'));
    taken.push({ file, at: metadata.timestamp });
    cdp.send('Page.screencastFrameAck', { sessionId }).catch(() => {});
  });
  await cdp.send('Page.startScreencast', { format: 'jpeg', quality: 92 });

  const speed = value => speeds.push({ at: Date.now() / 1000, value });
  const say = i => page.evaluate(text => { document.getElementById('caption').textContent = text; }, captions[i]);
  const point = (x, y) => page.evaluate(([left, top]) => Object.assign(document.getElementById('dedo').style, { left: `${left}px`, top: `${top}px` }), [x, y]);
  const center = async locator => {
    await locator.scrollIntoViewIfNeeded();
    const box = await locator.boundingBox();
    return [box.x + box.width / 2, box.y + box.height / 2];
  };
  const tap = async locator => {
    await locator.waitFor();
    await point(...await center(locator));
    await wait(350);
    await locator.click();
  };

  async function solveOnDesktop(reading, delay = 110) {
    const input = pc.locator('.answer input');
    await input.pressSequentially(toRomaji(reading), { delay });
    await wait(delay * 3);
    await input.press('Enter');
  }

  async function solveOnPhone(reading, pause = 130) {
    if (await phone.locator('.answer button.link').isVisible()) await phone.locator('.answer button.link').click();
    for (const kana of reading) {
      const { key, direction, modifiers } = flickFor(kana);
      const [x, y] = await center(phone.locator(`.kb-key[aria-label="${key}"]`));
      const [dx, dy] = [[0, 0], [-34, 0], [0, -34], [34, 0], [0, 34]][direction];
      await point(x, y);
      await page.mouse.move(x, y);
      await page.mouse.down();
      await page.mouse.move(x + dx, y + dy);
      await point(x + dx, y + dy);
      await wait(pause);
      await page.mouse.up();
      for (let i = 0; i < modifiers; i++) await phone.locator('.kb-key[aria-label="小゛゜"]').click();
    }
    await phone.locator('.kb-key.enter').click();
  }

  /** Espera la siguiente ronda y devuelve la lectura de su palabra. */
  let last = '';
  async function nextRound() {
    const word = pc.locator('.round .word');
    for (;;) {
      if (await pc.locator('.standings').isVisible()) return null;
      const meta = await word.isVisible() ? await pc.locator('.round .meta').innerText() : '';
      if (meta && meta !== last && !await pc.locator('.round .reading').isVisible()) {
        last = meta;
        return readings[await word.innerText()];
      }
      await wait(100);
    }
  }

  // 1. Sala con bots y un amigo desde el móvil.
  await say(0);
  await wait(1200);
  await tap(pc.locator('#name'));
  await pc.locator('#name').pressSequentially(names[0], { delay: 120 });
  await tap(pc.locator('form.join').nth(0).locator('button'));
  for (const bot of [0, 1, 2]) await tap(pc.locator('.bots button').nth(bot));
  await pc.locator('.settings select').nth(2).selectOption('5');
  await pc.locator('.settings select').nth(5).selectOption('2');
  await wait(800);
  await page.evaluate(() => document.body.classList.add('dos'));
  await say(1);
  await wait(900);
  await phone.locator('#name').fill(names[1]);
  await phone.locator('#code').pressSequentially(await pc.locator('.code.big').innerText(), { delay: 80 });
  await tap(phone.locator('form.join').nth(1).locator('button'));
  await tap(phone.locator('button.primary.big'));
  await tap(pc.locator('button.primary.big:enabled'));

  // 2 y 3. Dos rondas desde el ordenador y las demás desde el móvil.
  await say(2);
  for (let round = 1, reading; (reading = await nextRound()); round++) {
    speed(1);
    if (round === 3) await say(3);
    await wait(500);
    if (round < 3) {
      await solveOnDesktop(reading);
      await solveOnPhone(reading);
    } else {
      await solveOnPhone(reading, 200);
      await solveOnDesktop(reading, 60);
    }

    // Lo que falta hasta la siguiente ronda no tiene interés.
    await point(872, 690);
    await wait(700);
    speed(3);
  }

  speed(1);

  // 4. Resultado, partida clasificatoria y clasificación.
  await say(4);
  await wait(3000);
  await say(5);
  await phone.locator('.brand').click();
  await tap(pc.locator('.brand'));
  await phone.locator('form button[type=submit].primary').click();
  await tap(pc.locator('form button[type=submit].primary'));
  speed(6);
  last = '';
  for (let round = 1, reading; (reading = await nextRound()); round++) {
    await wait(300);
    if (round % 4 === 0) {
      await solveOnPhone(reading, 60);
      await solveOnDesktop(reading, 40);
    } else {
      await solveOnDesktop(reading, 40);
      await solveOnPhone(reading, 60);
    }
  }
  await pc.locator('.standings .up, .standings .down').first().waitFor({ timeout: 20000 });
  speed(1);
  await point(872, 690);
  await say(6);
  await wait(3500);
  speed(1000); // corte: la clasificación se refresca una vez por minuto
  for (;;) {
    const board = await (await page.request.get(`http://127.0.0.1:${port}/api/leaderboards/season`)).json();
    if (board.rows.length >= 2) break;
    await wait(1000);
  }
  speed(1);
  await say(7);
  await tap(pc.locator('nav a').nth(0));
  await pc.locator('table a').nth(1).waitFor();
  await wait(3000);
  await say(8);
  await tap(pc.locator('nav a').nth(1));
  await wait(2500);

  // 5. Repetición.
  await say(9);
  await tap(pc.locator('.matches a[href^="repeticion/"]').first());
  await pc.locator('.replay').waitFor();
  await wait(4000);
  await tap(pc.locator('.controls button').nth(3));
  await wait(3000);
  await tap(pc.locator('.controls button').nth(2));
  await wait(4000);
  await cdp.send('Page.stopScreencast');
  await browser.close();
  server.close();

  // Segundos de vídeo entre dos instantes, contando los tramos acelerados.
  const elapsed = (from, to) => [{ at: 0, value: 1 }, ...speeds].reduce((total, { at, value }, i, all) => {
    const overlap = Math.min(to, all[i + 1]?.at ?? Infinity) - Math.max(from, at);
    return total + Math.max(0, overlap) / value;
  }, 0);
  const list = taken.map(({ file, at }, i) =>
    `file '${file}'\nduration ${elapsed(at, taken[i + 1]?.at ?? at + 1).toFixed(4)}`).join('\n');
  fs.writeFileSync(path.join(frames, 'lista.txt'), list);
  execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-f', 'concat', '-safe', '0', '-i', path.join(frames, 'lista.txt'),
    '-vf', 'fps=25,format=yuv420p', '-c:v', 'libx264', '-crf', '26', '-preset', 'slow', '-movflags', '+faststart',
    path.join(__dirname, `yomi-gassen-${code}.mp4`)]);
  fs.rmSync(frames, { recursive: true });
})().catch(e => { console.error(e); process.exit(1); });
