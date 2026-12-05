// The local API must answer only the app's own page, at its own address. A page reaching this machine
// under another name (DNS rebinding) sends no Origin on a plain GET, so only the Host header gives it away.
const fs = require('fs'), os = require('os'), path = require('path'), http = require('http'), assert = require('assert');
process.env.TR_DATA = fs.mkdtempSync(path.join(os.tmpdir(), 'guard-'));
const { start } = require('../src/server');
const ask = (port, p, headers) => new Promise((res, rej) => {
  const r = http.request({ host: '127.0.0.1', port, path: p, headers }, x => { let b = ''; x.on('data', c => b += c); x.on('end', () => res({ status: x.statusCode, body: b })); });
  r.on('error', rej); r.end();
});
(async () => {
  const s = await start({});
  const own = '127.0.0.1:' + s.port;
  const page = await ask(s.port, '/', { host: own });
  assert.equal(page.status, 200, 'own page on 127.0.0.1');
  assert(page.body.includes('__APP_TOKEN'), 'page carries the token');
  assert.equal((await ask(s.port, '/', { host: 'localhost:' + s.port })).status, 200, 'own page on localhost');
  const rebound = await ask(s.port, '/', { host: 'evil.example:' + s.port });
  assert.equal(rebound.status, 403, 'a page under another name is refused');
  assert(!rebound.body.includes(s.token), 'and does not get the token');
  assert.equal((await ask(s.port, '/', { host: 'evil.example' })).status, 403, 'a name with no port is refused');
  assert.equal((await ask(s.port, '/', { host: '127.0.0.1:1' })).status, 403, 'another port is refused');
  assert.equal((await ask(s.port, '/events', { host: own })).status, 403, 'events need the token');
  assert.equal((await ask(s.port, '/api/nothing', { host: own, 'x-app-token': s.token })).status !== 403, true, 'api with the token and the right host is let through');
  assert.equal((await ask(s.port, '/api/nothing', { host: own, 'x-app-token': s.token, origin: 'http://evil.example' })).status, 403, 'foreign origin refused');
  console.log('SERVER GUARD PASS');
  s.srv.close(); process.exit(0);
})().catch(e => { console.error('SERVER GUARD FAIL', e.message); process.exit(1); });
