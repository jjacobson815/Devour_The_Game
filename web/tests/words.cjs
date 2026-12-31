// The big announcements and the short notes are read in full, and lie under nothing: node web/tests/words.cjs
// The words come out of the page itself, so that a new announcement is looked at too. What is measured is what the game draws.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path'), { did, finish } = require('./finish.cjs');
(async () => {
  let html = fs.readFileSync(process.argv[2] || path.join(__dirname, '..', 'index.html'), 'utf8'); const swap = (a, b) => { if (!html.includes(a)) throw new Error('Hook not found, update tests/words.cjs: ' + a.slice(0, 50)); html = html.replace(a, () => b); };
  const Q = "'((?:[^'\\\\]|\\\\.)*)'", clean = s => s.replace(/\\'/g, "'"), all = (re, f) => [...html.matchAll(new RegExp(re, 'g'))].map(f), news = [...all(`(?:announce|farBare)\\(s, ${Q}, ${Q}`, m => [clean(m[1]), clean(m[2])]), ...all(`\\[${Q}, ${Q}\\]`, m => [clean(m[1]), clean(m[2])]).filter(([a]) => html.match(/const TIDE_SAYS = \{[^]*?\};/)[0].includes(a))];
  // Those that the game puts together while it runs
  for (const [name, now] of all(`name: ${Q}, [^\\n]*?now: ${Q}`, m => [m[1], m[2]])) news.push([name + '!', now], [name + ' comes next', 'When this one ends'], [name + ' is over', 'You reached Size 4'], [name + ' is over', '']);
  news.push(['Fully grown!', 'Sever the last anchors, then swallow the Leviathan'], ['Fully grown!', 'Now swallow the Leviathan'], ['It splits in two!', 'Grow to full, then swallow both halves'], ['It splits in two!', 'Swallow both halves']);
  if (news.length < 25) throw new Error('Only ' + news.length + ' announcements found, update tests/words.cjs');
  // The short notes: every text between quotes that is handed to showToast or tell. Those put together from names are made in the page, below
  const notes = [...new Set([...all('showToast\\(([^;]*?)\\);', m => [...m[1].matchAll(new RegExp(Q, 'g'))].map(q => clean(q[1]))).flat(), ...all(`tell\\(s, '\\w+', ${Q}`, m => clean(m[1])), ...all(`RIDE: ${Q}`, m => clean(m[1]))])].filter(q => q.length > 9);
  if (notes.length < 25) throw new Error('Only ' + notes.length + ' notes found, update tests/words.cjs');
  swap('  // Boot\n  resize();', '  window.N = { get s() { return state }, update, render, restartGame, announce, showToast, LEVELS, POWERS, T: TUNING };\n  // Boot\n  resize();'); swap('requestAnimationFrame(loop);\n})();', '})();');
  const bad = [], check = (what, ok, more) => { did(); console.log(ok ? 'ok  ' : 'BAD ', what, more === undefined ? '' : JSON.stringify(more).slice(0, 700)); if (!ok) bad.push(what); };
  const browser = await chromium.launch();
  const open = async (w, h, phone) => { const page = await browser.newPage({ viewport: { width: w, height: h }, ...phone ? { hasTouch: true, isMobile: true } : {} }); page.on('pageerror', e => bad.push(e.message)); await page.route('**/three.min.js', r => r.abort()); await page.setContent(html);
    await page.evaluate(() => { document.head.insertAdjacentHTML('beforeend', '<style>* { transition: none !important; animation: none !important; }</style>');
      // every text drawn, with its box on the screen
      const C = CanvasRenderingContext2D.prototype, was = C.fillText; window.got = []; C.fillText = function (t, x, y) { const m = this.getTransform(), d = Math.min(2, devicePixelRatio), w = this.measureText(t).width * m.a / d, f = parseFloat(this.font.match(/([\d.]+)px/)[1]) * m.a / d, X = (m.e + x * m.a) / d, Y = (m.f + y * m.d) / d; got.push({ t: String(t), left: X - w / 2, right: X + w / 2, top: Y - f / 2, bottom: Y + f / 2 }); return was.apply(this, arguments); }; });
    return page; };
  // Each announcement at Size 1 and grown, with an effect running and without, just as it springs up and at rest
  const look = (page, news, bank) => page.evaluate(([news, bank]) => { const out = { looked: 0, under: [], off: [], cut: [], small: [] };
    for (const grown of [false, true]) for (const timed of [false, true]) { N.restartGame(false, 'deep'); const s = N.s, p = s.player; s.opening = null; s.objects = []; s.schools = []; s.streams = []; s.bank = { ...bank }; if (grown) { p.tier = 4; p.mass = s.steps[3] + 1; } for (let i = 0; i < 200; i++) N.update(1 / 60); if (timed) s.power = { key: 'time', left: 9 }; N.update(1 / 60);
      const slots = [...document.querySelectorAll('#powerTray .slot, #powerTray kbd')].filter(e => getComputedStyle(e).visibility !== 'hidden').map(e => e.getBoundingClientRect()).filter(r => r.width);
      for (const [a, b] of news) for (const left of [2.95, 2]) { N.announce(s, a, b, '#fff', 3); s.news.left = left; got.length = 0; N.render(); const at = `${a} / ${b}${grown ? ', grown' : ''}${timed ? ', clock' : ''}`; out.looked++;
        // the lines that make up the title, and then those of the rest, one after the other
        let i = 0; const lines = [], take = q => { for (let from = 0; from < got.length; from++) { let t = got[from].t, j = from; while (t.length < q.length && j + 1 < got.length) t += ' ' + got[++j].t; if (t === q) { lines.push(...got.slice(from, j + 1)); return true; } } return false; };
        if (!take(a) || b && !take(b)) { out.cut.push(at); continue; }
        for (const r of lines) { if (r.left < 0 || r.right > innerWidth || r.top < 0 || r.bottom > innerHeight) out.off.push([at, Math.round(r.left), Math.round(r.right), Math.round(r.bottom)]); if (r.bottom - r.top < 14) out.small.push(at); for (const k of slots) if (Math.min(r.right, k.right) > Math.max(r.left, k.left) && Math.min(r.bottom, k.bottom) > Math.max(r.top, k.top)) { out.under.push([at, r.t]); break; } } }
    } return out; }, [news, bank]);
  const ALL = { horizon: 1, time: 1, surge: 1 };
  for (const [w, h, phone] of [[667, 375, true], [740, 360, true], [844, 390, true], [800, 600, false]]) { const page = await open(w, h, phone), r = await look(page, news, ALL);
    check(`${phone ? 'phone held sideways' : 'small PC window'}, ${w}x${h}: with all three power-ups kept, no announcement runs under a button or off the screen (${news.length} announcements)`, r.looked === news.length * 8 && !r.under.length && !r.off.length && !r.cut.length && !r.small.length, { looked: r.looked, under: r.under.length, off: r.off.length, cut: r.cut.length, small: r.small.length, first: [...r.under, ...r.off, ...r.cut, ...r.small].slice(0, 4) });
    // the same phone with a notch, turned about while it is on: the buttons move, though the picture keeps its size
    if (phone) { const cdp = await page.context().newCDPSession(page), seen = []; for (const [left, right] of [[44, 0], [0, 44], [59, 59], [0, 0]]) { await cdp.send('Emulation.setSafeAreaInsetsOverride', { insets: { left, right, top: 0, bottom: left + right ? 21 : 0 } }); await page.waitForTimeout(80); const q = await look(page, news, ALL); seen.push([left + ',' + right, q.looked, q.under.length, q.off.length, q.cut.length, q.small.length]); }
      check(`phone held sideways, ${w}x${h}: the same with a notch on the left, on the right and on both sides, one after the other`, seen.every(q => q[1] === news.length * 8 && !q[2] && !q[3] && !q[4] && !q[5]), seen); }
    await page.close(); }
  // Narrow phones: nothing leaves the screen, and the longest is still there in full
  for (const [w, h] of [[320, 568], [360, 640], [390, 844], [412, 915]]) { const page = await open(w, h, true);
    for (const bank of [{}, ALL]) { const r = await look(page, news, bank); check(`phone, ${w} wide: every announcement is wholly on the screen${bank.time ? ', and clear of the kept power-ups' : ''}`, r.looked === news.length * 8 && !r.under.length && !r.off.length && !r.cut.length && !r.small.length, { looked: r.looked, under: r.under.length, off: r.off.length, cut: r.cut.length, small: r.small.length, first: [...r.under, ...r.off, ...r.cut].slice(0, 4) }); }
    const r = await page.evaluate(notes => { N.restartGame(false, 'deep'); N.s.opening = null; N.update(1 / 60); const L = Object.values(N.LEVELS), P = Object.values(N.POWERS), list = [...notes, ...L.flatMap(l => [`Anchor severed! 5 left on the ${l.boss}`, `${l.boss} weakened! Swallow it whole!`, `${l.boss} weakened! Now grow to full`, `${l.name} reset`, ...l.tierNames.map((t, i) => `Size ${i + 1} · ${t} Unlocked!`)]), ...P.flatMap(p => [`${p.name} is still going`, `${p.name} drifted away`, `${p.name} faded away`])], off = [];
      let most = 0; const e = document.getElementById('toast'); for (const t of list) { N.showToast(t); const b = e.getBoundingClientRect(), range = document.createRange(); range.selectNodeContents(e); const words = [...range.getClientRects()]; most = Math.max(most, new Set(words.map(q => Math.round(q.top))).size); if (e.textContent !== t || !(b.width > 40) || b.left < 0 || b.right > innerWidth || b.top < 0 || b.bottom > innerHeight || words.some(q => q.left < b.left || q.right > b.right || q.bottom > b.bottom) || parseFloat(getComputedStyle(e).fontSize) < 13) off.push([t, Math.round(b.left), Math.round(b.right)]); }
      return { looked: list.length, most, off }; }, notes);
    check(`phone, ${w} wide: every short note is wholly on the screen, in two lines at most`, r.looked > 80 && !r.off.length && r.most <= 2, r); await page.close(); }
  await browser.close(); if (bad.length) console.error('Failed', bad); finish(bad);
})();
