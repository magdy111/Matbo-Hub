const puppeteer=require('puppeteer-core'),fs=require('fs'),path=require('path'),os=require('os');
const {start}=require('../src/server'),mk=require('./make-sample'),E=require('../src/engine');
(async()=>{
process.env.PA_DATA=fs.mkdtempSync(path.join(os.tmpdir(),'pad-'));process.env.PA_ENDPOINT='https://127.0.0.1:9';
const t=fs.mkdtempSync(path.join(os.tmpdir(),'pas-'));process.chdir(t);
const pr=mk(path.join(t,'Documentary'),300,77,4);for(const p of pr.used)fs.truncateSync(p,(3+Math.floor(Math.random()*7))*1e6);
const aep=path.join(t,'footage_not_missing.aep');fs.copyFileSync(path.join(__dirname,'real/footage_not_missing.aep'),aep);
const sc=await E.scan(aep);fs.writeFileSync(sc.files[0].path,Buffer.alloc(8e6,3));
const drp=path.join(t,'T_WAV16_48000_2ch-01.drp');fs.copyFileSync(path.join(__dirname,'real/T_WAV16_48000_2ch-01.drp'),drp);
const ans={project:null,save:null,zip:null,dir:null};
const {srv,port}=await start({pick:async k=>ans[k]});
const b=await puppeteer.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox'],defaultViewport:{width:1368,height:840}});
const pg=await b.newPage();await pg.goto(`http://127.0.0.1:${port}/`);
async function scanOnly(file,shot){ans.project=file;await pg.click('#pickp');await pg.waitForFunction(()=>document.getElementById('info').classList.contains('hide'),{timeout:30000}).catch(()=>{});await pg.waitForFunction(()=>!document.getElementById('info').classList.contains('hide'),{timeout:30000});await new Promise(r=>setTimeout(r,250));await pg.screenshot({path:'/downloads/pa/'+shot})}
await scanOnly(pr.proj,'pa-1-premiere.png');
ans.save=path.join(t,'D.zip');await pg.click('#go');await pg.waitForFunction(()=>/اكتملت|فشل|تعذّر/.test(document.getElementById('pres').textContent),{timeout:90000});
await scanOnly(aep,'pa-2-aftereffects.png');
ans.save=path.join(t,'A.zip');await pg.click('#go');await pg.waitForFunction(()=>/اكتملت|فشل|تعذّر/.test(document.getElementById('pres').textContent)&&document.getElementById('pres').textContent.includes('٠')||true,{timeout:60000});await new Promise(r=>setTimeout(r,1500));
console.log('aep archive:',await pg.$eval('#pres',e=>e.textContent));
await pg.click('.rail .t[data-p=r]');ans.zip=ans.save;ans.dir=path.join(t,'AEout');await pg.click('#pickz');await pg.click('#pickd');await pg.waitForFunction(()=>!document.getElementById('rgo').disabled);
await pg.click('#rgo');await pg.waitForFunction(()=>document.getElementById('rres').textContent.length>0,{timeout:60000});await pg.screenshot({path:'/downloads/pa/pa-3-aep-restore.png'});
console.log('aep restore:',await pg.$eval('#rres',e=>e.innerText));
await pg.click('.rail .t[data-p=a]');
// Resolve: the fixture points at /drpkit-fixture, which does not exist here; show the honest state
ans.project=drp;await pg.click('#pickp');await pg.waitForFunction(()=>document.getElementById('info').classList.contains('hide')).catch(()=>{});await pg.waitForFunction(()=>!document.getElementById('info').classList.contains('hide'));await new Promise(r=>setTimeout(r,250));await pg.screenshot({path:'/downloads/pa/pa-4-resolve.png'});
console.log('drp info:',await pg.$eval('#info',e=>e.innerText));
await pg.click('.rail .t[data-p=s]');await new Promise(r=>setTimeout(r,500));await pg.screenshot({path:'/downloads/pa/pa-5-settings.png'});
await b.close();srv.close();process.exit(0)})().catch(e=>{console.error(e);process.exit(1)});
