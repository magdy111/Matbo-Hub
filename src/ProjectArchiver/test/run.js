const fs=require('fs'),path=require('path'),os=require('os'),assert=require('assert');
const E=require('../src/engine'),mk=require('./make-sample');
(async()=>{
const t=fs.mkdtempSync(path.join(os.tmpdir(),'pa-'));const src=path.join(t,'src');
const s=mk(src);
let t0=Date.now();const sc=await E.scan(s.proj);
console.log('scan',{used:sc.used,notUsed:sc.notUsed,missing:sc.missing,bytes:sc.bytes,ms:Date.now()-t0});
assert.equal(sc.used,304);assert.equal(sc.notUsed,40);assert.equal(sc.missing,4);
const zip=path.join(t,'out.zip');t0=Date.now();
const a=await E.archive(s.proj,zip,{});console.log('archive',{files:a.files,missing:a.missing.length,bytes:a.bytes,verified:a.verified,ms:Date.now()-t0});
assert(a.verified.ok);assert.equal(a.files,300);
// restore to fresh dir
const d1=path.join(t,'restored');let r=await E.restore(zip,d1);console.log('restore',r.status,r.written,r.skipped);
const sc2=await E.scan(r.project);console.log('rescan restored',{used:sc2.used,missing:sc2.missing});
assert.equal(sc2.missing,4);assert.equal(sc2.used,304);
assert(sc2.files.filter(f=>!f.missing).every(f=>f.path.startsWith(d1)));
// restore again: identical files skipped, project exists -> conflict ask
r=await E.restore(zip,d1);console.log('again',r.status,r.conflicts);assert.equal(r.status,'conflicts');
// altered media file -> conflict, nothing written
const f=sc2.files.find(x=>!x.missing).path;fs.writeFileSync(f,'different');
r=await E.restore(zip,d1);assert.equal(r.status,'conflicts');assert(r.conflicts.includes(f));assert.equal(fs.readFileSync(f,'utf8'),'different');
r=await E.restore(zip,d1,{onConflict:'keep-both'});console.log('keep-both',r.status,r.written,r.skipped);assert.equal(fs.readFileSync(f,'utf8'),'different');
// corrupt archive detection
const buf=fs.readFileSync(zip);buf[5000]^=0xff;const bad=path.join(t,'bad.zip');fs.writeFileSync(bad,buf);
const v=await E.verify(bad);console.log('corrupt verify ok?',v.ok,v.bad.length);assert(!v.ok);
console.log('ALL PASS');
})().catch(e=>{console.error(e);process.exit(1)});
