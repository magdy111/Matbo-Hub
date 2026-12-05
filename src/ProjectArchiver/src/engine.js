'use strict';
const fs = require('fs'), fsp = fs.promises, path = require('path'), zlib = require('zlib'), crypto = require('crypto');
const yazl = require('yazl'), yauzl = require('yauzl');
const { parse, walk, child } = require('./xml');

const FORMAT = 1;
const winPath = p => /^[A-Za-z]:[\\/]|^\\\\/.test(p);
const baseName = p => winPath(p) ? p.split(/[\\/]/).pop() : path.basename(p);
const escXml = s => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

async function readProject(file) {
  const buf = await fsp.readFile(file);
  const gz = buf[0] === 0x1f && buf[1] === 0x8b;
  return { xml: (gz ? zlib.gunzipSync(buf) : buf).toString('utf8'), gz };
}

// Which Media objects do the sequences actually reach? Walk ObjectRef/ObjectURef links
// from every Sequence; fall back to "all media" when the file has no sequence.
function findMedia(xml) {
  const root = parse(xml);
  const byId = new Map(), byUid = new Map(), medias = [], seqs = [];
  for (const e of walk(root)) {
    if (e.attrs.ObjectUID) byUid.set(e.attrs.ObjectUID, e);
    if (e.attrs.ObjectID) byId.set(e.attrs.ObjectID, e);
    if (e.name === 'Media' && e.attrs.ObjectUID) medias.push(e);
    if (e.name === 'Sequence' && (e.attrs.ObjectUID || e.attrs.ObjectID)) seqs.push(e);
  }
  const mediaPath = m => {
    const f = child(m, 'ActualMediaFilePath') || child(m, 'FilePath');
    return f && f.text.trim();
  };
  const reached = new Set(), seen = new Set(), stack = [...seqs];
  while (stack.length) {
    const e = stack.pop();
    if (seen.has(e)) continue; seen.add(e);
    if (e.name === 'Media') reached.add(e);
    for (const x of walk(e)) {
      if (x.attrs.ObjectURef && byUid.has(x.attrs.ObjectURef)) stack.push(byUid.get(x.attrs.ObjectURef));
      if (x.attrs.ObjectRef && byId.has(x.attrs.ObjectRef)) stack.push(byId.get(x.attrs.ObjectRef));
      if (x !== e && x.attrs.ObjectUID && x.name === 'Media') reached.add(x);
    }
  }
  const usedMode = seqs.length > 0;
  const used = usedMode ? medias.filter(m => reached.has(m)) : medias;
  const all = medias.map(mediaPath).filter(Boolean);
  const uniq = new Map();
  for (const m of used) { const p = mediaPath(m); if (p && /[\\/]/.test(p)) uniq.set(p, m); }
  return { used: [...uniq.keys()], totalInProject: new Set(all).size, sequences: seqs.length, usedMode };
}

async function scan(projectFile, opts = {}) {
  const { xml } = await readProject(projectFile);
  const f = findMedia(xml);
  const exists = opts.exists || (async p => { try { return (await fsp.stat(p)).isFile() ? (await fsp.stat(p)).size : false; } catch { return false; } });
  const files = [];
  let bytes = 0, missing = 0;
  for (const p of f.used) {
    const sz = await exists(p);
    if (sz === false) { missing++; files.push({ path: p, name: baseName(p), size: 0, missing: true }); }
    else { bytes += sz; files.push({ path: p, name: baseName(p), size: sz, missing: false }); }
  }
  return { project: projectFile, sequences: f.sequences, usedMode: f.usedMode, used: f.used.length, notUsed: Math.max(0, f.totalInProject - f.used.length),
    missing, bytes, files, estimateSeconds: Math.round(bytes / (opts.mbps || 300) / 1e6) };
}

function hashFile(file) {
  return new Promise((res, rej) => {
    const h = crypto.createHash('sha256');
    fs.createReadStream(file).on('data', d => h.update(d)).on('end', () => res(h.digest('hex'))).on('error', rej);
  });
}

async function freeBytes(dir) { try { const s = await fsp.statfs(dir); return s.bavail * s.bsize; } catch { return Infinity; } }

async function archive(projectFile, outZip, opts = {}) {
  const progress = opts.progress || (() => {});
  const sc = await scan(projectFile);
  const need = sc.bytes + 1e6;
  const free = await freeBytes(path.dirname(path.resolve(outZip)));
  if (free < need) throw Object.assign(new Error('NO_SPACE'), { code: 'NO_SPACE', need, free });
  const { xml, gz } = await readProject(projectFile);
  const tmp = outZip + '.part';
  const zip = new yazl.ZipFile();
  const out = fs.createWriteStream(tmp);
  const done = new Promise((res, rej) => { out.on('close', res); out.on('error', rej); zip.outputStream.on('error', rej); });
  zip.outputStream.pipe(out);
  const projName = path.basename(projectFile);
  const manifest = { format: FORMAT, project: projName, projectGz: gz, created: new Date().toISOString(), media: [], missing: [] };
  let done_ = 0;
  const ok = sc.files.filter(f => !f.missing);
  for (const f of sc.files.filter(f => f.missing)) manifest.missing.push(f.path);
  let n = 0;
  for (const f of ok) {
    n++;
    const entry = 'media/' + String(n).padStart(4, '0') + '/' + f.name;
    const sha = await hashFile(f.path);
    manifest.media.push({ original: f.path, entry, size: f.size, sha256: sha });
    zip.addFile(f.path, entry, { compress: false, forceZip64Format: f.size > 0xf0000000 });
    done_ += f.size;
    progress({ phase: 'archive', index: n, total: ok.length, name: f.name, bytes: done_, totalBytes: sc.bytes });
  }
  zip.addBuffer(Buffer.from(xml, 'utf8'), 'project/' + projName + '.xml', { compress: true });
  zip.addBuffer(Buffer.from(JSON.stringify(manifest, null, 1)), 'manifest.json');
  zip.addBuffer(Buffer.from(reportText(manifest)), 'report.txt');
  zip.end();
  await done;
  await fsp.rename(tmp, outZip);
  let verified = null;
  if (opts.verify !== false) verified = await verify(outZip, progress);
  return { zip: outZip, files: ok.length, missing: manifest.missing, bytes: (await fsp.stat(outZip)).size, verified };
}
function reportText(m) {
  return `Project: ${m.project}\nFiles: ${m.media.length}\nMissing: ${m.missing.length}\n` + m.missing.map(p => '  ' + p).join('\n') + '\n';
}

function openZip(file) {
  return new Promise((res, rej) => yauzl.open(file, { lazyEntries: true, autoClose: false }, (e, z) => e ? rej(e) : res(z)));
}
function entries(z) {
  return new Promise((res, rej) => { const l = []; z.on('entry', e => { l.push(e); z.readEntry(); }); z.on('end', () => res(l)); z.on('error', rej); z.readEntry(); });
}
const streamOf = (z, e) => new Promise((res, rej) => z.openReadStream(e, (er, s) => er ? rej(er) : res(s)));
async function readEntry(z, e) { const s = await streamOf(z, e), c = []; for await (const d of s) c.push(d); return Buffer.concat(c); }

async function readManifest(zipFile) {
  const z = await openZip(zipFile); const es = await entries(z);
  const m = es.find(e => e.fileName === 'manifest.json');
  if (!m) { z.close(); throw Object.assign(new Error('NOT_AN_ARCHIVE'), { code: 'NOT_AN_ARCHIVE' }); }
  const man = JSON.parse((await readEntry(z, m)).toString());
  return { z, es, man };
}

async function verify(zipFile, progress = () => {}) {
  const { z, es, man } = await readManifest(zipFile);
  const bad = [];
  let i = 0;
  for (const m of man.media) {
    const e = es.find(x => x.fileName === m.entry);
    i++;
    if (!e) { bad.push(m.entry); continue; }
    const h = crypto.createHash('sha256');
    for await (const d of await streamOf(z, e)) h.update(d);
    if (h.digest('hex') !== m.sha256) bad.push(m.entry);
    progress({ phase: 'verify', index: i, total: man.media.length, name: m.entry });
  }
  z.close();
  return { ok: bad.length === 0, bad, checked: man.media.length };
}

// Restore. Never overwrites silently: a differing file at the destination is a conflict.
// onConflict: 'ask' (default: write nothing, return the conflicts), 'replace', 'keep-both'.
async function restore(zipFile, destDir, opts = {}) {
  const progress = opts.progress || (() => {});
  const policy = opts.onConflict || 'ask';
  const { z, es, man } = await readManifest(zipFile);
  const mediaDir = path.join(destDir, 'Media');
  const plan = [], conflicts = [];
  for (const m of man.media) {
    const target = path.join(mediaDir, m.entry.split('/')[1], baseName(m.original));
    let state = 'new';
    try {
      const st = await fsp.stat(target);
      state = (st.size === m.size && await hashFile(target) === m.sha256) ? 'same' : 'conflict';
    } catch {}
    plan.push({ m, target, state });
    if (state === 'conflict') conflicts.push(target);
  }
  const projTarget = path.join(destDir, man.project);
  let projConflict = false;
  try { await fsp.stat(projTarget); projConflict = true; } catch {}
  if (projConflict) conflicts.push(projTarget);
  const need = plan.filter(p => p.state !== 'same').reduce((a, p) => a + p.m.size, 0);
  await fsp.mkdir(destDir, { recursive: true });
  if (await freeBytes(destDir) < need + 1e6) { z.close(); throw Object.assign(new Error('NO_SPACE'), { code: 'NO_SPACE', need }); }
  if (conflicts.length && policy === 'ask') { z.close(); return { status: 'conflicts', conflicts, written: 0 }; }
  const suffix = t => { const p = path.parse(t); let k = 1, c; do { c = path.join(p.dir, `${p.name} (${k++})${p.ext}`); } while (fs.existsSync(c)); return c; };
  let written = 0, skipped = 0, i = 0;
  const finalPaths = new Map();
  for (const p of plan) {
    i++;
    let t = p.target;
    if (p.state === 'same') { skipped++; finalPaths.set(p.m.original, t); progress({ phase: 'restore', index: i, total: plan.length, name: p.m.entry, skipped: true }); continue; }
    if (p.state === 'conflict' && policy === 'keep-both') t = suffix(t);
    await fsp.mkdir(path.dirname(t), { recursive: true });
    const e = es.find(x => x.fileName === p.m.entry);
    const h = crypto.createHash('sha256');
    const s = await streamOf(z, e), part = t + '.part', w = fs.createWriteStream(part);
    await new Promise((res, rej) => { s.on('data', d => h.update(d)); s.pipe(w); w.on('finish', res); w.on('error', rej); s.on('error', rej); });
    if (h.digest('hex') !== p.m.sha256) { await fsp.rm(part, { force: true }); z.close(); throw Object.assign(new Error('CORRUPT'), { code: 'CORRUPT', entry: p.m.entry }); }
    await fsp.rename(part, t); written++; finalPaths.set(p.m.original, t);
    progress({ phase: 'restore', index: i, total: plan.length, name: p.m.entry });
  }
  // Relink: rewrite every stored path to the restored one.
  const pe = es.find(x => x.fileName === 'project/' + man.project + '.xml');
  let xml = (await readEntry(z, pe)).toString('utf8');
  for (const [orig, now] of finalPaths) {
    const winNow = process.platform === 'win32' ? now : now;
    xml = xml.split(escXml(orig)).join(escXml(winNow));
    if (orig.includes('\\')) xml = xml.split(escXml(orig.replace(/\\/g, '/'))).join(escXml(winNow));
  }
  let outProj = projTarget;
  if (projConflict && policy === 'keep-both') outProj = suffix(projTarget);
  await fsp.writeFile(outProj, man.projectGz ? zlib.gzipSync(Buffer.from(xml, 'utf8')) : xml);
  z.close();
  return { status: 'done', project: outProj, written, skipped, missing: man.missing };
}

module.exports = { scan, archive, verify, restore, findMedia, readProject, __readManifest: readManifest };
