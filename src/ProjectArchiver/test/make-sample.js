// Builds a synthetic Premiere-style project (gzip XML, same object-reference shape) + media.
const fs=require('fs'),path=require('path'),zlib=require('zlib'),crypto=require('crypto');
module.exports=function(root,nClips=300,nUnused=40,nMissing=4){
  fs.mkdirSync(path.join(root,'footage'),{recursive:true});
  const used=[],unused=[],miss=[];let id=100,xml='<?xml version="1.0" encoding="UTF-8" ?>\n<PremiereData Version="3">\n';
  const mk=(i,tag)=>{const p=path.join(root,'footage',`${tag}_${String(i).padStart(4,'0')} & é.mov`);fs.writeFileSync(p,crypto.randomBytes(2000+i*13));return p;};
  const media=(uid,p)=>`<Media ObjectUID="${uid}" ClassID="x"><FilePath>${p.replace(/&/g,'&amp;')}</FilePath><ActualMediaFilePath>${p.replace(/&/g,'&amp;')}</ActualMediaFilePath><RelativePath>footage/${path.basename(p).replace(/&/g,'&amp;')}</RelativePath></Media>\n`;
  const chain=(i,uid)=>{const m=id++,sc=id++,vc=id++,c=id++,s=id++;
    return {top:`<MasterClip ObjectUID="mc${i}"><Clips><Clip ObjectRef="${vc}"/></Clips></MasterClip>\n<VideoClip ObjectID="${vc}"><Clip ObjectRef="${c}"/></VideoClip>\n<Clip ObjectID="${c}"><Source ObjectRef="${s}"/></Clip>\n<VideoMediaSource ObjectID="${s}"><Media ObjectURef="${uid}"/></VideoMediaSource>\n`,sc};};
  let items='';
  for(let i=0;i<nClips;i++){const p=mk(i,'used');used.push(p);const uid='m'+i;xml+=media(uid,p);const c=chain(i,uid);xml+=c.top;
    xml+=`<SubClip ObjectID="${c.sc}"><MasterClip ObjectURef="mc${i}"/></SubClip>\n`;items+=`<TrackItem><SubClip ObjectRef="${c.sc}"/></TrackItem>`;}
  for(let i=0;i<nUnused;i++){const p=mk(i,'unused');unused.push(p);xml+=media('u'+i,p)+`<MasterClip ObjectUID="umc${i}"><Media ObjectURef="u${i}"/></MasterClip>\n`;}
  for(let i=0;i<nMissing;i++){const p=path.join(root,'gone-drive',`missing_${i}.mp4`);miss.push(p);const uid='x'+i;xml+=media(uid,p);const c=chain(1000+i,uid);xml+=c.top+`<SubClip ObjectID="${c.sc}"><MasterClip ObjectURef="mc${1000+i}"/></SubClip>\n`;items+=`<TrackItem><SubClip ObjectRef="${c.sc}"/></TrackItem>`;}
  xml+=`<Sequence ObjectUID="seq1"><TrackGroups>${items}</TrackGroups></Sequence>\n</PremiereData>\n`;
  const proj=path.join(root,'Sample.prproj');fs.writeFileSync(proj,zlib.gzipSync(xml));
  return {proj,used,unused,miss};};
