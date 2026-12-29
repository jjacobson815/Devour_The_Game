// Checks the checker: runs a copy of all.cjs on made-up tests that fail in every way we know of. Only the good one may pass. Needs no browser.
const { spawnSync } = require('child_process'), fs = require('fs'), os = require('os'), path = require('path');
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'accretion-probe-')), dir = path.join(root, 'web', 'tests'); fs.mkdirSync(dir, { recursive: true });
for (const f of ['all.cjs', 'finish.cjs']) fs.copyFileSync(path.join(__dirname, f), path.join(dir, f));
fs.writeFileSync(path.join(dir, 'three-from-disk.cjs'), '');
const names = fs.readdirSync(__dirname).filter(f => f.endsWith('.cjs') && !['all.cjs', 'all.probe.cjs', 'finish.cjs', 'players.cjs', 'three-from-disk.cjs'].includes(f));
const start = "const { did, finish } = require('./finish.cjs'); const many = () => { for (let i = 0; i < 999; i++) did(); };\n", good = start + 'many(); finish([]);';
const put = (f, text) => fs.writeFileSync(path.join(dir, f), text), env = { ...process.env }; delete env.GITHUB_ACTIONS; delete env.ACCRETION_RECORD;
let bad = 0; const probe = (what, passes, set, args = ['bank'], undo = () => {}) => {
  for (const f of names) put(f, good); set(); const r = spawnSync(process.execPath, [path.join(dir, 'all.cjs'), ...args], { encoding: 'utf8', env, timeout: 60e3 }); undo();
  const said = /^All \d+ passed$/m.test(r.stdout), ok = passes ? r.status === 0 && said : r.status === 1 && !said; console.log(ok ? 'ok  ' : 'BAD ', what); if (!ok) { bad++; console.log(r.status, r.stdout, r.stderr); }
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
probe('a name that does not exist', false, () => {}, ['nothing']);
fs.rmSync(root, { recursive: true, force: true }); console.log(bad ? bad + ' bad' : 'All good'); process.exit(bad ? 1 : 0);
