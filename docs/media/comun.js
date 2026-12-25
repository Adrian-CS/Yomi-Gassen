// Lo que comparten las capturas y el vídeo: lecturas, rōmaji, gestos del teclado flick y textos.
const fs = require('fs');
const path = require('path');

const readings = Object.fromEntries(fs.readFileSync(path.join(__dirname, '../../data/words-sample.jsonl'), 'utf8')
  .trim().split('\n').map(line => JSON.parse(line)).reverse()
  .map(w => [w.Surface, w.Readings[0].replace(/[ァ-ヶ]/g, c => String.fromCharCode(c.charCodeAt(0) - 0x60))]));

const languages = {
  es: { locale: 'es-ES', names: ['Ana', 'Leo'] },
  en: { locale: 'en-US', names: ['Emma', 'Noah'] },
  ja: { locale: 'ja-JP', names: ['はるか', 'ゆうと'] },
};

const rows = {
  あ: 'a i u e o', か: 'ka ki ku ke ko', さ: 'sa shi su se so', た: 'ta chi tsu te to', な: 'na ni nu ne no',
  は: 'ha hi fu he ho', ま: 'ma mi mu me mo', ら: 'ra ri ru re ro', が: 'ga gi gu ge go', ざ: 'za ji zu ze zo',
  だ: 'da di du de do', ば: 'ba bi bu be bo', ぱ: 'pa pi pu pe po',
};
const kanaRows = ['あいうえお', 'かきくけこ', 'さしすせそ', 'たちつてと', 'なにぬねの', 'はひふへほ', 'まみむめも', 'らりるれろ',
  'がぎぐげご', 'ざじずぜぞ', 'だぢづでど', 'ばびぶべぼ', 'ぱぴぷぺぽ'];
const syllables = { や: 'ya', ゆ: 'yu', よ: 'yo', わ: 'wa', を: 'wo', ー: '-' };
for (const row of kanaRows) [...row].forEach((kana, i) => { syllables[kana] = rows[row[0]].split(' ')[i]; });

function toRomaji(kana) {
  let text = '';
  for (let i = 0; i < kana.length; i++) {
    const [c, next] = [kana[i], kana[i + 1]];
    const small = 'ゃゅょ'.indexOf(next);
    if (c === 'っ') text += toRomaji(kana.slice(i + 1))[0];
    else if (c === 'ん') text += 'あいうえおやゆよ'.includes(next || '-') ? "n'" : 'n';
    else if (next && small >= 0) {
      const base = syllables[c].slice(0, -1);
      text += base + (/^(sh|ch|j)$/.test(base) ? '' : 'y') + 'auo'[small];
      i++;
    } else text += syllables[c];
  }
  return text;
}

const flickKeys = ['あいうえお', 'かきくけこ', 'さしすせそ', 'たちつてと', 'なにぬねの', 'はひふへほ', 'まみむめも', 'や ゆ よ', 'らりるれろ', 'わをんー '];
const cycles = ['やゃ', 'ゆゅ', 'よょ', 'かが', 'きぎ', 'くぐ', 'けげ', 'こご', 'さざ', 'しじ', 'すず', 'せぜ', 'そぞ', 'ただ', 'ちぢ', 'つっづ',
  'てで', 'とど', 'はばぱ', 'ひびぴ', 'ふぶぷ', 'へべぺ', 'ほぼぽ'];

/** Tecla, dirección (toque, izquierda, arriba, derecha, abajo) y pulsaciones de 小゛゜. */
function flickFor(kana) {
  const cycle = cycles.find(c => c.includes(kana));
  const base = cycle ? cycle[0] : kana;
  const key = flickKeys.find(k => k.includes(base));
  return { key: key[0], direction: key.indexOf(base), modifiers: cycle ? cycle.indexOf(kana) : 0 };
}

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

module.exports = { readings, languages, toRomaji, flickFor, wait };
