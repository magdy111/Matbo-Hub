// Renders the main screen with the 24px gutter and the 8px grid drawn on top, so
// alignment can be seen rather than asserted.
const puppeteer=require('puppeteer-core'),fs=require('fs'),path=require('path'),os=require('os');
const {start}=require('../src/server'),mk=require('./make-sample');
(async()=>{
process.env.PA_DATA=fs.mkdtempSync(path.join(os.tmpdir(),'pag-'));process.env.PA_ENDPOINT='https://127.0.0.1:9';
const t=fs.mkdtempSync(path.join(os.tmpdir(),'pas-'));process.chdir(t);
const pr=mk(path.join(t,'Documentary'),300,77,4);for(const p of pr.used)fs.truncateSync(p,(3+Math.floor(Math.random()*7))*1e6);
const ans={project:pr.proj};
const {srv,port}=await start({pick:async k=>ans[k]});
const b=await puppeteer.launch({executablePath:'/usr/bin/google-chrome',args:['--no-sandbox'],defaultViewport:{width:1368,height:840}});
const pg=await b.newPage();await pg.goto(`http://127.0.0.1:${port}/`);
await pg.click('#pickp');await pg.waitForFunction(()=>!document.getElementById('info').classList.contains('hide'),{timeout:30000});
await pg.screenshot({path:'/downloads/pa/pa-clean-main.png'});
await pg.evaluate(()=>{
  const o=document.createElement('div');
  o.style.cssText='position:fixed;inset:0;pointer-events:none;z-index:9999;background-image:repeating-linear-gradient(to bottom,rgba(255,255,255,.10) 0 1px,transparent 1px 8px)';
  document.body.appendChild(o);
  const rail=document.querySelector('.rail').getBoundingClientRect();
  const g=24;
  const mk=(left,color)=>{const d=document.createElement('div');d.style.cssText=`position:fixed;top:0;bottom:0;left:${left}px;width:1px;background:${color};z-index:10000`;document.body.appendChild(d)};
  mk(g,'rgba(0,255,255,.9)');mk(document.documentElement.clientWidth-g,'rgba(0,255,255,.9)');
  const m=document.querySelector('main').getBoundingClientRect();
  mk(m.left+24,'rgba(255,0,255,.7)');
});
await pg.screenshot({path:'/downloads/pa/pa-grid-main.png'});
console.log('main rect',await pg.evaluate(()=>{const r=document.querySelector('main').getBoundingClientRect();return {left:r.left,width:r.width}}));
await b.close();srv.close();process.exit(0)})().catch(e=>{console.error(e);process.exit(1)});
