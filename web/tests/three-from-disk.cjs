// Loaded before each test by all.cjs: hands the pages three.js r128 from the npm package, so that no test depends on the network.
const pw = require('playwright'), fs = require('fs'), path = require('path');
const body = fs.readFileSync(path.join(path.dirname(require.resolve('three/package.json')), 'build', 'three.min.js'), 'utf8'), launch = pw.chromium.launch.bind(pw.chromium);
pw.chromium.launch = async how => {
  const browser = await launch(how), open = browser.newPage.bind(browser);
  browser.newPage = async (...a) => { const page = await open(...a); await page.route('**/three.min.js', r => r.fulfill({ body, contentType: 'text/javascript' })); return page; }; // a test that turns it off adds its own route, which wins
  return browser;
};
