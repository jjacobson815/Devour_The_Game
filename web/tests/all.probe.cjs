// Checks the checker: runs a copy of all.cjs on made-up tests that fail in every way we know of. Only the good ones may pass. Needs no browser.
// all.cjs asks this file for the same proof as any test: its own record, with every probe made.
const { did, finish } = require('./finish.cjs');
const { spawnSync } = require('child_process'), fs = require('fs'), os = require('os'), path = require('path');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-probe-')), dir = path.join(root, 'web', 'tests'); fs.mkdirSync(dir, { recursive: true });
for (const f of ['all.cjs', 'finish.cjs']) fs.copyFileSync(path.join(__dirname, f), path.join(dir, f));
fs.writeFileSync(path.join(dir, 'three-from-disk.cjs'), '');
const names = fs.readdirSync(__dirname).filter(f => f.endsWith('.cjs') && !['all.cjs', 'all.probe.cjs', 'finish.cjs', 'players.cjs', 'three-from-disk.cjs'].includes(f));
const folders = fs.readdirSync(__dirname).filter(n => fs.existsSync(path.join(__dirname, n, n + '.cjs'))), inside = n => path.join(n, n + '.cjs'); // the tests with a folder of their own
const start = "const { did, finish } = require('./finish.cjs'); const many = () => { for (let i = 0; i < 999; i++) did(); };\n", good = start + 'many(); finish([]);';
// The rest of a made-up web folder, for runs of the whole command
const web = path.join(root, 'web'), py = (f, text) => fs.writeFileSync(path.join(web, f), text), html = 'page {/*TRACKS*/}', build = "import os\nopen(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'index.html'), 'w').write('" + html + "')\n";
fs.mkdirSync(path.join(web, 'sound', 'music'), { recursive: true }); py('index.html', html); py('host.py', "import sys\nopen(sys.argv[1], 'w').write('host')\n"); py('sound/music/tracks.json', '{"reef":{"layers":[{"file":"none.m4a","from":1,"vol":1}],"loop":[1,2],"scale":[42]}}');
const put = (f, text) => fs.writeFileSync(path.join(dir, f), text), env = { ...process.env }; delete env.GITHUB_ACTIONS; delete env.ACCRETION_RECORD;
let bad = 0; const probe = (what, passes, set, args = ['bank'], undo = () => {}) => {
  for (const f of names) put(f, good); for (const n of folders) { fs.mkdirSync(path.join(dir, n), { recursive: true }); put(inside(n), good.replace('./finish', '../finish')); } put('all.probe.cjs', good); py('pack.py', build); set(); const r = spawnSync(process.execPath, [path.join(dir, 'all.cjs'), ...args], { encoding: 'utf8', env, timeout: 60e3 }); undo();
  const said = /^All \d+ passed$/m.test(r.stdout), ok = passes ? r.status === 0 && said : r.status === 1 && !said; did(); console.log(ok ? 'ok  ' : 'BAD ', what); if (!ok) { bad++; console.log(r.status, r.stdout, r.stderr); }
};
probe('a good test passes', true, () => {});
probe('several good tests pass', true, () => {}, ['bank', 'far', 'tide']);
probe('one that waits for ever and never checks', false, () => put('bank.cjs', start + '(async () => { await new Promise(() => {}); many(); finish([]); })();'));
probe('one that stops after its checks but before its end', false, () => put('bank.cjs', start + "(async () => { many(); console.log('All good'); await new Promise(() => {}); finish([]); })();"));
probe('one that ends early as if all was well', false, () => put('bank.cjs', start + "many(); console.log('All good'); process.exit(0);"));
probe('one that prints a failure and ends well', false, () => put('bank.cjs', start + "many(); console.log('BAD   something'); finish([]);"));
probe('one whose faults are not in its exit code', false, () => put('bank.cjs', start + "many(); process.exit = () => {}; finish(['a fault']);"));
probe('one that makes no check', false, () => put('bank.cjs', start + 'finish([]);'));
probe('one that makes only its first check', false, () => put('bank.cjs', start + 'did(); finish([]);'));
probe('one with a fault', false, () => put('bank.cjs', start + "many(); finish(['a fault']);"));
probe('one that throws', false, () => put('bank.cjs', "throw new Error('no');"));
probe('one that is killed', false, () => put('bank.cjs', "process.kill(process.pid, 'SIGTERM'); setTimeout(() => {}, 9e3);"));
probe('one bad test among good ones', false, () => put('far.cjs', start + '(async () => { await new Promise(() => {}); })();'), ['bank', 'far', 'tide']);
probe('a new test that is not on the list', false, () => put('new.cjs', good), ['bank'], () => fs.rmSync(path.join(dir, 'new.cjs')));
probe('a test on the list that is gone', false, () => fs.rmSync(path.join(dir, 'tide.cjs')));
probe('a new test in a folder of its own that is not on the list', false, () => { fs.mkdirSync(path.join(dir, 'new')); put(inside('new'), good); }, ['bank'], () => fs.rmSync(path.join(dir, 'new'), { recursive: true }));
for (const n of folders) probe(`the whole command, where ${n}, a test in a folder of its own, finds a fault`, false, () => put(inside(n), start.replace('./finish', '../finish') + "many(); finish(['a fault']);"), []);
const twice = n => () => { put(n + '.cjs', good); put(inside(n), start.replace('./finish', '../finish') + "many(); finish(['a fault']);"); }, once = n => () => fs.rmSync(path.join(dir, n + '.cjs'));
probe('a test in a folder that finds a fault, hidden by a good one of the same name', false, twice(folders[0]), [folders[0]], once(folders[0]));
probe('the whole command, with a test hidden like that', false, twice(folders[0]), [], once(folders[0]));
probe('a name that does not exist', false, () => {}, ['nothing']);
probe('a test named twice', false, () => {}, ['bank', 'bank']);
probe('the whole command, all good', true, () => {}, []);
probe('the whole command, where this check of it waits for ever', false, () => put('all.probe.cjs', start + '(async () => { await new Promise(() => {}); many(); finish([]); })();'), []);
probe('the whole command, where this check of it stops partway', false, () => put('all.probe.cjs', start + 'did(); did(); finish([]);'), []);
probe('the whole command, where this check of it prints a failure and ends well', false, () => put('all.probe.cjs', start + "many(); console.log('BAD   something'); finish([]);"), []);
probe('the whole command, where the page is not what its sources build', false, () => py('pack.py', build.replace('page', 'other')), []);
probe('the whole command, where the build writes nothing', false, () => py('pack.py', ''), []);
const whole = fs.readFileSync(path.join(dir, 'all.cjs'), 'utf8'), end = '  const bad = results.filter('; if (whole.split(end).length !== 2) throw new Error('Hook not found, update web/tests/all.probe.cjs');
probe('the whole command, when it stops before its own end', false, () => put('all.cjs', whole.replace(end, () => '  await new Promise(() => {});\n' + end)), [], () => put('all.cjs', whole));
if (fs.readFileSync(path.join(web, 'index.html'), 'utf8') !== html) { bad++; console.log('BAD  the page was not put back'); }
fs.rmSync(root, { recursive: true, force: true }); console.log(bad ? bad + ' bad' : 'All good'); finish(bad);
