const fs=require('fs'),path=require('path'),os=require('os'),assert=require('assert'),zlib=require('zlib'),yazl=require('yazl');
const E=require('../src/engine'),F=require('../src/formats');
const R=f=>path.join(__dirname,'real',f);
const t=fs.mkdtempSync(path.join(os.tmpdir(),'pf-'));
(async()=>{
// detection is by content, not name
for(const [f,k] of [['footage_not_missing.aep','aep'],['v43_2025.prproj','prproj'],['T_WAV16_48000_2ch-01.drp','drp']]){
  fs.copyFileSync(R(f),path.join(t,'noext'));assert.equal(F.detect(fs.readFileSync(path.join(t,'noext')),'noext.'+(k==='drp'?'drp':'bin')),k,f);}
// --- After Effects, real file written by AE
const aep=R('footage_not_missing.aep');
let s=await E.scan(aep);console.log('aep scan',s.app,'used',s.used,'missing',s.missing,s.files[0].path);
assert.equal(s.kind,'aep');assert.equal(s.used,1);assert.equal(s.missing,1);
const work=fs.mkdtempSync(path.join(os.tmpdir(),'pa-aep-'));process.chdir(work);
if(process.platform==='win32'){console.log('aep archive/restore: skipped on Windows (stored path is a literal stand-in)');}else{
fs.writeFileSync(s.files[0].path,Buffer.alloc(5000,7)); // the stored path is a literal name here; stands in for the real file
const proj=path.join(work,'footage_not_missing.aep');fs.copyFileSync(aep,proj);
let a=await E.archive(proj,path.join(work,'a.zip'),{});console.log('aep archive',a.files,a.verified);assert(a.verified.ok&&a.files===1);
let r=await E.restore(path.join(work,'a.zip'),path.join(work,'out'));console.log('aep restore',r.status,r.relink);
assert.equal(r.relink,'full');
assert(fs.readFileSync(r.original).equals(fs.readFileSync(aep)),'original must be byte-identical');
const rel=fs.readFileSync(r.project);const top=F.riffParse(rel,0,rel.length);
const js=[...(function*w(x){for(const i of x){yield i;if(i.kids)yield*w(i.kids)}})(top[0].kids)].filter(i=>i.t==='alas').map(i=>JSON.parse(i.data.toString()).fullpath);
console.log('aep relinked path',js);assert(js[0].startsWith(path.join(work,'out','Media')));
assert.equal(rel.length>0&&rel.toString('latin1',0,4),'RIFX');
fs.writeFileSync('/tmp/relinked-from-test.aep',rel);
// second restore: nothing overwritten without asking
r=await E.restore(path.join(work,'a.zip'),path.join(work,'out'));assert.equal(r.status,'conflicts');
}
// --- Resolve: real fixture is read, never rewritten
s=await E.scan(R('T_WAV16_48000_2ch-01.drp'));console.log('drp scan',s.app,s.used,s.notUsed,s.relink,s.files[0].path,'unreadable',s.unreadable);
assert.equal(s.kind,'drp');assert.equal(s.relink,'manual');assert.equal(s.used,1);
// a project of our own making in the same shape, to run the whole flow
const pb=(f,v)=>Buffer.concat([Buffer.from([f<<3|2,v.length]),v]);
const dir=path.join(work,'rmedia');fs.mkdirSync(dir);fs.writeFileSync(path.join(dir,'clip A.mov'),Buffer.alloc(3000,1));
const pbuf=Buffer.concat([pb(1,Buffer.from(dir)),pb(2,Buffer.from('clip A.mov'))]);
const blob=Buffer.concat([Buffer.from([0,0,0,2]),(()=>{const b=Buffer.alloc(4);b.writeUInt32BE(pbuf.length+1);return b})(),Buffer.from([0x80]),pbuf]);
const zf=new yazl.ZipFile();const outp=fs.createWriteStream(path.join(work,'T.drp'));zf.outputStream.pipe(outp);
zf.addBuffer(Buffer.from('<?xml version="1.0"?><SM_Project DbId="x"/>'),'project.xml');
zf.addBuffer(Buffer.from(`<Sm2MpFolder><Clip>${blob.toString('hex')}</Clip></Sm2MpFolder>`),'MediaPool/Master/MpFolder.xml');
zf.addBuffer(Buffer.from(`<Seq><MediaFilePath>${path.join(dir,'clip A.mov')}</MediaFilePath></Seq>`),'SeqContainer/a.xml');zf.end();await new Promise(r=>outp.on('close',r));
a=await E.archive(path.join(work,'T.drp'),path.join(work,'d.zip'),{});console.log('drp archive',a.files,a.verified);assert(a.verified.ok&&a.files===1);
r=await E.restore(path.join(work,'d.zip'),path.join(work,'dout'));console.log('drp restore',r.status,r.relink,r.mediaFolder);
assert.equal(r.relink,'manual');assert(fs.readFileSync(r.project).equals(fs.readFileSync(path.join(work,'T.drp'))),'drp must be byte-identical');
assert(fs.existsSync(path.join(work,'dout','Media-map.txt')));
// --- aepx text route (synthetic: no real .aepx was available)
const ax=`<?xml version="1.0"?><AfterEffectsProject><alas>{"fullpath":"${path.join(dir,'clip A.mov').replace(/\\/g,'\\\\')}","platform":1}</alas></AfterEffectsProject>`;
fs.writeFileSync(path.join(work,'P.aepx'),ax);s=await E.scan(path.join(work,'P.aepx'));assert.equal(s.kind,'aepx');assert.equal(s.used,1);
a=await E.archive(path.join(work,'P.aepx'),path.join(work,'x.zip'),{});r=await E.restore(path.join(work,'x.zip'),path.join(work,'xout'));
assert(fs.readFileSync(r.project,'utf8').includes(path.join(work,'xout','Media').replace(/\\/g,'\\\\')));console.log('aepx ok (synthetic)');
console.log('FORMATS PASS');
})().catch(e=>{console.error(e);process.exit(1)});
