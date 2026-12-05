const puppeteer=require('puppeteer-core'),fs=require('fs'),path=require('path'),os=require('os');
const {start}=require('../src/server'),mk=require('./make-sample');
(async()=>{
const t=fs.mkdtempSync(path.join(os.tmpdir(),'pas-'));
// bigger media so sizes read like real footage: sparse files (size only)
const s=mk(path.join(t,'Documentary'),300,77,4);
for(const p of s.used.slice(0,300)){fs.truncateSync(p,(3+Math.floor(Math.random()*7))*1e6);} // 50-450 MB sparse
const answers={project:s.proj,save:path.join(t,'Documentary.pa.zip'),zip:path.join(t,'Documentary.pa.zip'),dir:path.join(t,'Restored')};
const {srv,port}=await start({pick:async k=>answers[k]});
const b=await puppeteer.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox'],defaultViewport:{width:1368,height:840}});
const pg=await b.newPage();await pg.goto(`http://127.0.0.1:${port}/`);
await pg.click('#pickp');await pg.waitForFunction(()=>!document.getElementById('stats').classList.contains('hide'));
await pg.screenshot({path:'/downloads/pa/shot-1-scan.png'});
await pg.click('#go');await pg.waitForFunction(()=>/اكتملت|فشل|تعذّر/.test(document.getElementById('pres').textContent),{timeout:110000});
await pg.screenshot({path:'/downloads/pa/shot-2-archived.png'});
console.log('archive:',await pg.$eval('#pres',e=>e.textContent),fs.statSync(answers.save).size);
await pg.click('.rail .t[data-p=r]');await pg.click('#pickz');await pg.click('#pickd');await pg.waitForFunction(()=>!document.getElementById('rgo').disabled);
await pg.click('#rgo');await pg.waitForFunction(()=>document.getElementById('rres').textContent.length>0,{timeout:110000});
await pg.screenshot({path:'/downloads/pa/shot-3-restored.png'});
console.log('restore:',await pg.$eval('#rres',e=>e.textContent));
await pg.click('#rgo');await pg.waitForFunction(()=>!document.getElementById('conf').classList.contains('hide'));
await pg.screenshot({path:'/downloads/pa/shot-4-conflict.png'});
await b.close();srv.close();process.exit(0)})().catch(e=>{console.error(e);process.exit(1)});
