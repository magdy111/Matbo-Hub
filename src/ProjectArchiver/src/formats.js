'use strict';
// One adapter per editing app. Each knows how to list the media a project uses and,
// where it is proven, how to rewrite stored paths. Nothing here writes a project it cannot read back.
const fsp = require('fs').promises, zlib = require('zlib'), yauzl = require('yauzl');
const { parse, walk, child } = require('./xml');
const escXml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
const isPath = p => /[\\/]/.test(p) && !/^\d+$/.test(p);

// ---------- Premiere Pro (.prproj) ----------
function premiereScan(bytes) {
  const gz = bytes[0] === 0x1f && bytes[1] === 0x8b;
  const xml = (gz ? zlib.gunzipSync(bytes) : bytes).toString('utf8');
  const root = parse(xml);
  const byId = new Map(), byUid = new Map(), medias = [], seqs = [];
  for (const e of walk(root)) {
    if (e.attrs.ObjectUID) byUid.set(e.attrs.ObjectUID, e);
    if (e.attrs.ObjectID) byId.set(e.attrs.ObjectID, e);
    if (e.name === 'Media' && e.attrs.ObjectUID) medias.push(e);
    if (e.name === 'Sequence' && (e.attrs.ObjectUID || e.attrs.ObjectID)) seqs.push(e);
  }
  const mp = m => { const f = child(m, 'ActualMediaFilePath') || child(m, 'FilePath'); return f && f.text.trim(); };
  const reached = new Set(), seen = new Set(), stack = [...seqs];
  while (stack.length) {
    const e = stack.pop(); if (seen.has(e)) continue; seen.add(e);
    if (e.name === 'Media') reached.add(e);
    for (const x of walk(e)) {
      if (x.attrs.ObjectURef && byUid.has(x.attrs.ObjectURef)) stack.push(byUid.get(x.attrs.ObjectURef));
      if (x.attrs.ObjectRef && byId.has(x.attrs.ObjectRef)) stack.push(byId.get(x.attrs.ObjectRef));
      if (x !== e && x.attrs.ObjectUID && x.name === 'Media') reached.add(x);
    }
  }
  const used = seqs.length ? medias.filter(m => reached.has(m)) : medias;
  const u = new Set(); for (const m of used) { const p = mp(m); if (p && isPath(p)) u.add(p); }
  const all = new Set(medias.map(mp).filter(p => p && isPath(p)));
  return { used: [...u], total: all.size, groups: seqs.length, unsupported: [], relink: 'full' };
}
function premiereRewrite(bytes, map) {
  const gz = bytes[0] === 0x1f && bytes[1] === 0x8b;
  let xml = (gz ? zlib.gunzipSync(bytes) : bytes).toString('utf8');
  for (const [o, n] of map) { xml = xml.split(escXml(o)).join(escXml(n)); if (o.includes('\\')) xml = xml.split(escXml(o.replace(/\\/g, '/'))).join(escXml(n)); }
  return gz ? zlib.gzipSync(Buffer.from(xml, 'utf8')) : Buffer.from(xml, 'utf8');
}

// ---------- After Effects (.aep, RIFX) ----------
function riffParse(b, o, end) {
  const out = [];
  while (o + 8 <= end) {
    const t = b.toString('latin1', o, o + 4), sz = b.readUInt32BE(o + 4);
    if (t === 'RIFX' || t === 'LIST') out.push({ t, kind: b.toString('latin1', o + 8, o + 12), kids: riffParse(b, o + 12, Math.min(end, o + 8 + sz)) });
    else out.push({ t, data: b.subarray(o + 8, o + 8 + sz) });
    o += 8 + sz + (sz & 1);
  }
  return out;
}
function riffSer(items) {
  const parts = [];
  for (const it of items) {
    const body = it.kids ? Buffer.concat([Buffer.from(it.kind, 'latin1'), riffSer(it.kids)]) : it.data;
    const h = Buffer.alloc(8); h.write(it.t, 0, 'latin1'); h.writeUInt32BE(body.length, 4);
    parts.push(h, body); if (body.length & 1) parts.push(Buffer.alloc(1));
  }
  return Buffer.concat(parts);
}
function* riffWalk(items) { for (const it of items) { yield it; if (it.kids) yield* riffWalk(it.kids); } }
const lst = (it, kind) => (it.kids || []).filter(k => k.t === 'LIST' && k.kind === kind);
function aepFootage(top) {
  const items = [...riffWalk(top)].filter(x => x.t === 'LIST' && x.kind === 'Item');
  const foot = new Map(), comps = [], sources = new Set();
  for (const it of items) {
    const idta = (it.kids || []).find(k => k.t === 'idta'); if (!idta) continue;
    const type = idta.data.readUInt16BE(0), id = idta.data.readUInt32BE(0x10);
    if (type === 7) {
      for (const pin of lst(it, 'Pin ')) for (const als of lst(pin, 'Als2')) {
        const a = als.kids.find(k => k.t === 'alas'); if (!a) continue;
        let j; try { j = JSON.parse(a.data.toString('utf8')); } catch { continue; }
        const ai = pin.kids.indexOf(als), nx = pin.kids[ai + 1], extra = !!(nx && ((nx.t === 'Utf8') || (nx.t === 'LIST' && nx.kind === 'StVc')));
        if (!foot.has(id)) foot.set(id, []);
        foot.get(id).push({ chunk: a, json: j, seq: !!(j.target_is_folder || extra) });
      }
    } else if (type === 4) comps.push(it);
  }
  for (const c of comps) for (const l of lst(c, 'Layr')) { const ld = l.kids.find(k => k.t === 'ldta'); if (ld && ld.data.length >= 0x2c) sources.add(ld.data.readUInt32BE(0x28)); }
  return { foot, comps: comps.length, sources };
}
function aepScan(bytes) {
  const top = riffParse(bytes, 0, bytes.length);
  const { foot, comps, sources } = aepFootage(top[0].kids);
  const used = new Set(), all = new Set(), unsupported = [];
  for (const [id, list] of foot) for (const f of list) {
    const p = f.json.fullpath; if (!p) continue;
    if (f.seq) { if (sources.has(id)) unsupported.push({ path: p, reason: 'sequence' }); continue; }
    all.add(p); if (sources.has(id)) used.add(p);
  }
  return { used: [...used], total: all.size, groups: comps, unsupported, relink: 'full' };
}
function aepRewrite(bytes, map) {
  const top = riffParse(bytes, 0, bytes.length);
  const { foot } = aepFootage(top[0].kids);
  for (const list of foot.values()) for (const f of list) {
    if (f.seq || !f.json.fullpath || !map.has(f.json.fullpath)) continue;
    f.json.fullpath = map.get(f.json.fullpath);
    f.chunk.data = Buffer.from(JSON.stringify(f.json), 'utf8');
  }
  const body = riffSer(top[0].kids);
  const h = Buffer.alloc(12); h.write('RIFX', 0, 'latin1'); h.writeUInt32BE(body.length + 4, 4); h.write(top[0].kind, 8, 'latin1');
  const oldLen = 8 + bytes.readUInt32BE(4) + (bytes.readUInt32BE(4) & 1);
  return Buffer.concat([h, body, bytes.subarray(oldLen)]);
}

// ---------- After Effects XML (.aepx): paths are text. Beta: no real .aepx was available to test. ----------
function aepxVariants(p) { return [...new Set([p, p.replace(/\\/g, '\\\\'), escXml(p), escXml(p.replace(/\\/g, '\\\\'))])]; }
function aepxScan(bytes) {
  const s = bytes.toString('utf8'), found = new Set();
  for (const m of s.matchAll(/"fullpath"\s*:\s*"((?:[^"\\]|\\.)*)"/g)) { try { found.add(JSON.parse('"' + m[1] + '"')); } catch {} }
  for (const m of s.matchAll(/fullpath="([^"]*)"/g)) found.add(m[1].replace(/&amp;/g, '&'));
  const used = [...found].filter(isPath);
  return { used, total: used.length, groups: 0, unsupported: [], relink: 'text', totalIsUsed: true };
}
function aepxRewrite(bytes, map) {
  let s = bytes.toString('utf8');
  for (const [o, n] of map) { const a = aepxVariants(o), b = aepxVariants(n); a.forEach((v, i) => { s = s.split(v).join(b[i]); }); }
  return Buffer.from(s, 'utf8');
}

// ---------- DaVinci Resolve (.drp). Safe mode: read only, the project is never rewritten. ----------
function zipEntries(buf) {
  return new Promise((res, rej) => yauzl.fromBuffer(buf, { lazyEntries: true }, (e, z) => {
    if (e) return rej(e); const out = new Map();
    z.on('entry', en => { z.openReadStream(en, (er, s) => { if (er) return rej(er); const c = []; s.on('data', d => c.push(d)); s.on('end', () => { out.set(en.fileName, Buffer.concat(c)); z.readEntry(); }); }); });
    z.on('end', () => res(out)); z.readEntry();
  }));
}
function varint(b, o) { let r = 0, s = 0; for (;;) { const x = b[o++]; r += (x & 0x7f) * 2 ** s; if (!(x & 0x80)) break; s += 7; } return [r, o]; }
function drpClipPath(hex) {
  const b = Buffer.from(hex, 'hex');
  if (b.length < 10 || b.readUInt32BE(0) !== 2) return { skip: 'format' };
  const flag = b[8]; let body = b.subarray(9);
  if (flag === 0x81) { if (!zlib.zstdDecompressSync) return { skip: 'zstd' }; try { body = zlib.zstdDecompressSync(body); } catch { return { skip: 'zstd' }; } }
  else if (flag !== 0x80) return { skip: 'format' };
  let o = 0, dir = null, name = null;
  try { while (o < body.length) { const [tag, o2] = varint(body, o); o = o2; const f = tag >> 3, wt = tag & 7;
    if (wt === 2) { const [len, o3] = varint(body, o); o = o3; const v = body.subarray(o, o + len); o += len; if (f === 1 && dir === null) dir = v.toString('utf8'); else if (f === 2 && name === null) name = v.toString('utf8'); if (dir !== null && name !== null) break; }
    else if (wt === 0) { o = varint(body, o)[1]; } else if (wt === 1) o += 8; else if (wt === 5) o += 4; else break; } } catch { return { skip: 'format' }; }
  if (dir === null || name === null) return { skip: 'format' };
  return { path: dir.replace(/[\\/]+$/, '') + (dir.includes('\\') ? '\\' : '/') + name };
}
async function drpScan(bytes) {
  const z = await zipEntries(bytes);
  const timeline = new Set(), pool = new Set(); let unreadable = 0, seqs = 0;
  for (const [n, buf] of z) {
    if (!n.endsWith('.xml')) continue;
    const s = buf.toString('utf8');
    if (n.startsWith('SeqContainer/')) { seqs++; for (const m of s.matchAll(/<MediaFilePath>([^<]*)<\/MediaFilePath>/g)) { const p = m[1].replace(/&amp;/g, '&'); if (isPath(p)) timeline.add(p); } }
    if (n.startsWith('MediaPool/')) for (const m of s.matchAll(/<Clip>([0-9a-f]{20,})<\/Clip>/g)) { const r = drpClipPath(m[1]); if (r.path && isPath(r.path)) pool.add(r.path); else if (r.skip) unreadable++; }
  }
  const used = [...timeline], all = new Set([...timeline, ...pool]);
  return { used, total: all.size, groups: seqs, unsupported: [], relink: 'manual', unreadable };
}

function detect(bytes, name) {
  const ext = (name.match(/\.([^.]+)$/) || [])[1]?.toLowerCase();
  if (bytes.length > 4 && bytes.toString('latin1', 0, 4) === 'RIFX' && bytes.toString('latin1', 8, 12) === 'Egg!') return 'aep';
  if (bytes[0] === 0x50 && bytes[1] === 0x4b) return ext === 'drp' || ext === 'drt' ? 'drp' : null;
  if (bytes[0] === 0x1f && bytes[1] === 0x8b) { try { const h = zlib.gunzipSync(bytes.subarray(0, Math.min(bytes.length, 4e6)), { finishFlush: zlib.constants.Z_SYNC_FLUSH }).toString('utf8', 0, 600); if (/PremiereData/.test(h)) return 'prproj'; } catch {} return null; }
  const head = bytes.toString('utf8', 0, 1500);
  if (/<PremiereData/.test(head)) return 'prproj';
  if (/AfterEffectsProject|<AfterEffects/.test(head) || ext === 'aepx') return 'aepx';
  return null;
}
function versionOf(kind, bytes) {
  try {
    if (kind === 'prproj') { const gz = bytes[0] === 0x1f; const h = (gz ? zlib.gunzipSync(bytes.subarray(0, Math.min(bytes.length, 4e6)), { finishFlush: zlib.constants.Z_SYNC_FLUSH }) : bytes).toString('utf8', 0, 800); const m = /<PremiereData[^>]*Version="([^"]+)"/.exec(h); return m ? 'PremiereData ' + m[1] : 'unknown'; }
    if (kind === 'aep') { const top = riffParse(bytes, 0, Math.min(bytes.length, 4096)); const hd = (top[0].kids || []).find(k => k.t === 'head'); return hd ? 'head ' + Buffer.from(hd.data.subarray(0, 8)).toString('hex') : 'unknown'; }
    if (kind === 'aepx') return (/<AfterEffectsProject[^>]*>/.exec(bytes.toString('utf8', 0, 600)) || ['unknown'])[0].slice(0, 100);
  } catch {} return 'unknown';
}
async function drpVersion(bytes) { try { const z = await zipEntries(bytes); const p = z.get('project.xml'); const m = p && /DbAppVer="([^"]+)"\s+DbPrjVer="([^"]+)"/.exec(p.toString('utf8', 0, 400)); return m ? `Resolve ${m[1]} / project format ${m[2]}` : 'unknown'; } catch { return 'unknown'; } }
const ADAPTERS = {
  prproj: { label: 'Premiere Pro', scan: premiereScan, rewrite: premiereRewrite },
  aep: { label: 'After Effects', scan: aepScan, rewrite: aepRewrite },
  aepx: { label: 'After Effects (XML)', scan: aepxScan, rewrite: aepxRewrite },
  drp: { label: 'DaVinci Resolve', scan: drpScan, rewrite: null }
};
module.exports = { detect, versionOf, drpVersion, ADAPTERS, riffParse, riffSer };
