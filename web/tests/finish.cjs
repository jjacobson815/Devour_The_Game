// How a test shows that it got to its end. all.cjs believes a test only when this record is there, so a test that stops halfway can't pass by accident.
// did(): call it for every check made. finish(faults): the last thing a test does. faults: a list, or a number.
const fs = require('fs'); let made = 0;
process.exitCode = 1; // until finish() says otherwise
exports.did = () => { made++; };
exports.finish = faults => {
  const n = typeof faults === 'number' ? faults : faults.length; console.log(`Finished: ${made} checks, ${n} faults`);
  if (process.env.ACCRETION_RECORD) fs.writeFileSync(process.env.ACCRETION_RECORD, JSON.stringify({ made, faults: n }));
  process.exit(n || !made ? 1 : 0);
};
