'use strict';
const http = require('http'), fs = require('fs'), path = require('path');
const E = require('./engine');
function start(opts = {}) {
  const pick = opts.pick || (async () => null);
  let events = [], clients = new Set(), job = null;
  const emit = ev => { events.push(ev); if (events.length > 200) events.shift(); for (const c of clients) c.write('data: ' + JSON.stringify(ev) + '\n\n'); };
  const body = req => new Promise(r => { let b = ''; req.on('data', d => b += d); req.on('end', () => r(b ? JSON.parse(b) : {})); });
  const send = (res, code, o) => { res.writeHead(code, { 'content-type': 'application/json; charset=utf-8' }); res.end(JSON.stringify(o)); };
  const run = (fn) => { if (job) return false; job = fn().then(r => emit({ phase: 'done', result: r }), e => emit({ phase: 'error', code: e.code || 'ERR', message: e.message, need: e.need, entry: e.entry })).finally(() => { job = null; }); return true; };
  const srv = http.createServer(async (req, res) => {
    try {
      const u = req.url.split('?')[0];
      if (u === '/' ) { res.writeHead(200, { 'content-type': 'text/html; charset=utf-8' }); return res.end(fs.readFileSync(path.join(__dirname, '..', 'ui', 'index.html'))); }
      if (u === '/events') { res.writeHead(200, { 'content-type': 'text/event-stream', 'cache-control': 'no-cache' }); clients.add(res); req.on('close', () => clients.delete(res)); return; }
      if (u === '/api/pick') { const b = await body(req); return send(res, 200, { path: await pick(b.kind) }); }
      if (u === '/api/scan') { const b = await body(req); try { return send(res, 200, await E.scan(b.project)); } catch (e) { return send(res, 400, { error: e.code || e.message }); } }
      if (u === '/api/archive') { const b = await body(req); events = []; return send(res, 200, { started: run(() => E.archive(b.project, b.out, { verify: b.verify !== false, progress: emit })) }); }
      if (u === '/api/restore') { const b = await body(req); events = []; return send(res, 200, { started: run(() => E.restore(b.zip, b.dest, { onConflict: b.onConflict || 'ask', progress: emit })) }); }
      if (u === '/api/inspect') { const b = await body(req); try { const { z, man } = await (async () => { const m = await require('./engine').__readManifest(b.zip); return m; })(); z.close(); return send(res, 200, { project: man.project, files: man.media.length, missing: man.missing.length, created: man.created, bytes: man.media.reduce((a, m) => a + m.size, 0) }); } catch (e) { return send(res, 400, { error: e.code || e.message }); } }
      res.writeHead(404); res.end();
    } catch (e) { send(res, 500, { error: e.message }); }
  });
  return new Promise(r => srv.listen(opts.port || 0, '127.0.0.1', () => r({ srv, port: srv.address().port })));
}
module.exports = { start };
if (require.main === module) start({ port: +process.env.PORT || 4777 }).then(s => console.log('http://127.0.0.1:' + s.port));
