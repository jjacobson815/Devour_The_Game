// Runs every test of the web game with one command, and fails if any of them fails.
// Usage: node web/tests/all.cjs [name ...]     all of them, or only the named ones (node web/tests/all.cjs chase embers)
// Needs: npm install --no-save playwright@1.63.0 three@0.128.0 && npx playwright install chromium ; Python 3 with numpy and pillow for the first check.
// It makes the two extra pages itself. The recordings are not in the repository: without them, short made-up tones stand in for them.
const { spawn } = require('child_process'), fs = require('fs'), os = require('os'), path = require('path');
const HERE = __dirname, WEB = path.join(HERE, '..'), PY = process.env.PYTHON || (process.platform === 'win32' ? 'python' : 'python3'), tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-tests-'));
const PAGE = path.join(WEB, 'index.html'), HOST = path.join(tmp, 'host.html'), SOUND = path.join(tmp, 'sound.html'), LIMIT = 15 * 60e3;
// How many checks each test makes at least (it says so at its end, see finish.cjs), and the arguments it gets. A test that is not on this list fails the run, so that a new one can't be forgotten.
const TESTS = { arrows: [14], bank: [43], bench: [32], library: [76], mix: [27], challenge: [20], chase: [26], covered: [12], details: [81], drawn: [21, '--prove'], embers: [40], endcard: [35, '--prove'], ending: [4, HOST], far: [75], firstsight: [6], hole: [23], host: [5], movement: [51], opening: [11], play: [16], restless: [39, '--prove'], signs: [26], sound: [46, SOUND], tide: [5], water: [6], words: [41] };
const PROBES = 29; // as many as all.probe.cjs makes
const HELPERS = ['all', 'all.probe', 'finish', 'players', 'three-from-disk'], ALONE = ['covered', 'signs', 'hole', 'endcard', 'sound', 'bench', 'library', 'drawn', 'firstsight', 'restless']; // sound, bench and covered wait on the real clock, and the two that draw need the whole machine for their pictures, and signs, hole, endcard and restless play several games at a time, so they run by themselves
const file = n => [path.join(HERE, n + '.cjs'), path.join(HERE, n, n + '.cjs')].find(f => fs.existsSync(f)); // a test may have a folder of its own

const run = (cmd, args, how = {}) => new Promise(done => {
  const t = Date.now(), p = spawn(cmd, args, { cwd: path.join(WEB, '..'), ...how }); let out = '', late = false;
  const clock = setTimeout(() => { late = true; p.kill('SIGKILL'); }, LIMIT); p.stdout.on('data', d => out += d); p.stderr.on('data', d => out += d);
  p.on('error', e => { clearTimeout(clock); done({ ok: false, out: String(e), sec: 0 }); });
  p.on('close', code => { clearTimeout(clock); done({ ok: code === 0 && !late, out: late ? out + '\nStopped after 15 minutes' : out, sec: (Date.now() - t) / 1000 }); });
});
// A second and a half of a quiet tone, as a WAV file in base64
const tone = hz => { const rate = 22050, n = rate * 1.5, b = Buffer.alloc(44 + n * 2); b.write('RIFF', 0); b.writeUInt32LE(36 + n * 2, 4); b.write('WAVEfmt ', 8); b.writeUInt32LE(16, 16); b.writeUInt16LE(1, 20); b.writeUInt16LE(1, 22); b.writeUInt32LE(rate, 24); b.writeUInt32LE(rate * 2, 28); b.writeUInt16LE(2, 32); b.writeUInt16LE(16, 34); b.write('data', 36); b.writeUInt32LE(n * 2, 40); for (let i = 0; i < n; i++) b.writeInt16LE(Math.sin(i / rate * 6.283 * hz) * 3000, 44 + i * 2); return b.toString('base64'); };

process.exitCode = 1; // until the last line says otherwise: a run that stops halfway must not look like a pass
(async () => {
  const names = process.argv.slice(2).map(n => n.replace(/\.cjs$/, '')), there = [...fs.readdirSync(HERE).filter(f => f.endsWith('.cjs')).map(f => f.slice(0, -4)).filter(n => !HELPERS.includes(n)), ...fs.readdirSync(HERE).filter(n => fs.existsSync(path.join(HERE, n, n + '.cjs')))], results = [];
  // A name stands for one file only: with a file here and another in a folder of the same name, one of them would be left out without a word
  const stray = [...there.filter((n, i) => !TESTS[n] || there.indexOf(n) !== i), ...Object.keys(TESTS).filter(n => !there.includes(n)), ...names.filter((n, i) => !TESTS[n] || names.indexOf(n) !== i)];
  if (stray.length) { console.error('Not a known test, named twice, there twice (a file and a folder of the same name), or missing from the list in web/tests/all.cjs: ' + stray.join(', ')); process.exit(1); }
  const say = (name, r) => { results.push({ name, ...r }); console.log(`${r.ok ? 'PASS' : 'FAIL'}  ${name} (${r.more || ''}${r.sec.toFixed(0)} s)`); if (r.ok && process.env.GITHUB_ACTIONS) console.log(`::group::What ${name} said\n${r.out.trim()}\n::endgroup::`); if (!r.ok) console.log(r.out.trim().split('\n').slice(-60).map(l => '      ' + l.slice(0, 600)).join('\n')); };
  // Everything written in JavaScript passes only if it ended well, left its record, made all its checks, found no fault, and printed no line that says otherwise
  const prove = async (name, file, [least, ...args], first = []) => {
    const record = path.join(tmp, path.basename(file) + '.json'), r = await run(process.execPath, [...first, file, ...args], { env: { ...process.env, ACCRETION_RECORD: record } });
    let got = null; try { got = JSON.parse(fs.readFileSync(record, 'utf8')); } catch { /* it never got to its end */ }
    const why = !r.ok ? '' : !got ? 'It stopped before its end: no record from finish.cjs.' : got.faults !== 0 ? `It found ${got.faults} faults but ended as if all was well.` : !Number.isSafeInteger(got.made) || got.made < Math.max(1, least) ? `It made ${got.made} checks, and should make at least ${least}.` : /^\s*(BAD|FAIL|FAILED|Failed|DIFFERENT)\b/m.test(r.out) ? 'It printed a failure but ended as if all was well.' : null;
    say(name, { ...r, ok: r.ok && why === null, out: why ? r.out + '\n' + why : r.out, more: got ? got.made + ' checks, ' : '' });
  };
  // The players get index.html, so it must be what its sources build. pack.py writes in place, so the page is emptied first (a build that writes nothing is noticed) and put back whatever happens.
  if (!names.length) {
    const was = fs.readFileSync(PAGE); let r; try { fs.writeFileSync(PAGE, ''); r = await run(PY, [path.join(WEB, 'pack.py')]); if (r.ok && !fs.readFileSync(PAGE).equals(was)) r = { ...r, ok: false, out: 'web/index.html is not what web/pack.py builds from the sources. Run python web/pack.py and commit the page.' }; } finally { fs.writeFileSync(PAGE, was); }
    say('page matches its sources', r);
    await prove('this command reports every kind of failure', path.join(HERE, 'all.probe.cjs'), [PROBES]);
  }
  const want = names.length ? names : there;
  if (want.includes('ending')) { const r = await run(PY, [path.join(WEB, 'host.py'), HOST, '--chase']); if (!r.ok) say('host.py builds The Host on its own', r); }
  if (want.includes('sound')) {
    const music = path.join(WEB, 'sound', 'music'), T = JSON.parse(fs.readFileSync(path.join(music, 'tracks.json'), 'utf8')), all = Object.values(T).every(t => t.layers.every(q => fs.existsSync(path.join(music, q.file))));
    if (all) { const r = await run(PY, [path.join(WEB, 'sound', 'page.py'), SOUND]); if (!r.ok) say('page.py builds the page with sound', r); }
    else {
      const html = fs.readFileSync(PAGE, 'utf8'); if (html.split('{/*TRACKS*/}').length !== 2) throw new Error('Hook not found, update web/tests/all.cjs: TRACKS');
      Object.values(T).forEach((t, i) => { t.loop = [.2, 1.3]; t.layers = t.layers.map(q => ({ from: q.from, vol: q.vol, data: tone(220 + i * 40) })); });
      fs.writeFileSync(SOUND, html.replace('{/*TRACKS*/}', () => JSON.stringify(T))); console.log('sound: the recordings are not here, so made-up tones stand in for them');
    }
  }
  const one = n => prove(n, file(n), TESTS[n], ['-r', path.join(HERE, 'three-from-disk.cjs')]);
  // The longest go first, so that none is left over at the end while the other places stand empty (GitHub stops everything after 40 minutes)
  const slow = ['challenge', 'details', 'words', 'far', 'play', 'host', 'tide', 'chase', 'water', 'ending'], queue = want.filter(n => !ALONE.includes(n)).sort((a, b) => (slow.indexOf(a) + 1 || 99) - (slow.indexOf(b) + 1 || 99));
  await Promise.all(Array.from({ length: Math.max(1, Math.min(4, os.cpus().length - 1)) }, async () => { while (queue.length) await one(queue.shift()); }));
  for (const n of want.filter(n => ALONE.includes(n))) await one(n);
  fs.rmSync(tmp, { recursive: true, force: true });
  const bad = results.filter(r => !r.ok).map(r => r.name); console.log(bad.length ? `${bad.length} of ${results.length} failed: ${bad.join(', ')}` : `All ${results.length} passed`); process.exit(bad.length ? 1 : 0);
})();
