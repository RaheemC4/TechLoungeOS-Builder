// Keep the built-in indices used by the starter preset. Identity for merging is always the package ID.
const bundledApps=apps.map((name,n)=>({
 name,n,icon:images[logos[n]],id:['Discord.Discord','Brave.Brave','Google.Chrome','Valve.Steam','Guru3D.Afterburner',
  'Stremio.Stremio','Proton.ProtonVPN','OpenAI.ChatGPT','REALiX.HWiNFO'][n]||logos[n]
}));
const optionalApp=n=>bundledApps[n]||s.extraApps.get(n);
function appLogo(n){
 const app=optionalApp(n);
 if(!app.icon)return '<span class="logo appPlaceholder">'+icon('app-window')+'</span>';
 const origin=app.site?' title="Website icon from '+esc(app.site)+'"':'';
 return '<img class="logo" alt="" width="30" height="30" src="'+esc(app.icon)+'"'+origin+'>';
}
const matchesApp=(app,term)=>app.name.toLowerCase().includes(term)||app.id.toLowerCase().includes(term);
function appItems(query='',only=false){
 const term=query.trim().toLowerCase(),search=s.appSearch;
 const chosen=[...s.added].map(optionalApp);
 const list=only ? chosen : [...chosen.filter(app=>app.n>=apps.length),...bundledApps];
 const rows=list.filter(app=>matchesApp(app,term));
 if(term&&term===search?.term&&!only){
  for(const app of search.results)if(!rows.includes(app))rows.push(app);
  // WinGet can also match a tag or a description. Put name matches ahead of those.
  const rank=app=>app.name.toLowerCase()===term||app.id.toLowerCase()===term?0:matchesApp(app,term)?1:2;
  rows.sort((a,b)=>rank(a)-rank(b));
 }
 if(!rows.length){
  const loading=search?.pending&&!only&&term;
  const message=(title,hint='')=>'<div class="empty" role="status">'+icon('search')+'<h3>'+title+'</h3>'+(hint?'<p>'+hint+'</p>':'')+'</div>';
  if(only)return message('No matching selections','Clear the search or show all apps.');
  if(loading)return message('Searching WinGet…');
  if(term.length<2)return message('Type at least two characters');
  if(!nativeIso||search?.error)return message('No matches in the offline list','Open live Builder to search WinGet.');
  return message('No matching apps','Try another app name or package ID.');
 }
 return rows.map(app=>{
  const {n,id}=app,selected=s.added.has(n),name=esc(app.name),packageId=esc(id);
  const detail=n<apps.length?'':'<small>'+packageId+'</small>';
  return button('app:'+n,appLogo(n)+'<span class="grow"><span>'+name+'</span>'+detail+'</span>'+icon(selected?'check':'plus'),'','appitem '+(selected?'chosen':''),
   'aria-label="'+name+'" aria-pressed="'+selected+'" data-package="'+packageId+'" title="'+(selected?'Remove ':'Add ')+name+' · '+packageId+'"');
 }).join('');
}
function cancelAppSearch(){
 clearTimeout(s.appSearch?.timer);
 s.appSearch?.controller.abort();
 s.appSearch=null;
 for(const n of s.extraApps.keys())if(!s.added.has(n))s.extraApps.delete(n);
}
function filterApps(query){
 const term=query.trim().toLowerCase();
 if(term!==s.appSearch?.term||s.onlyAdded){
  cancelAppSearch();
  if(!s.onlyAdded&&term.length>=2&&!term.startsWith('-')){
   const search=s.appSearch={term,controller:new AbortController(),results:[],pending:nativeIso};
   if(nativeIso)search.timer=setTimeout(()=>searchWinGet(search,query.trim()),320);
   else mergeApps(search,offlineResults(term));
  }
 }
 $('#results').innerHTML=appItems(query,s.onlyAdded);
 $('#results').setAttribute('aria-busy',String(!!s.appSearch?.pending));
}
function offlineResults(term){
 const matches=[];
 for(const [id,name] of packageIndex){
  const a=name.toLowerCase(),b=id.toLowerCase();
  if(a.includes(term)||b.includes(term))matches.push({id,name,rank:a===term||b===term?0:a.startsWith(term)?1:2});
 }
 return matches.sort((a,b)=>a.rank-b.rank).slice(0,30);
}
function mergeApps(search,data){
 const known=new Map([...bundledApps,...s.extraApps.values()].map(app=>[app.id.toLowerCase(),app]));
 for(const {name,id} of data){
  const key=id.toLowerCase();
  let app=known.get(key);
  if(!app){
   app={name,id,n:s.nextApp++,icon:images[id]||images[key]};
   known.set(key,app);s.extraApps.set(app.n,app);
  }
  search.results.push(app);
 }
}
async function searchWinGet(search,query){
 const active=()=>s.appSearch===search&&!s.onlyAdded&&$('#query')?.value.trim().toLowerCase()===search.term;
 if(!active())return;
 try{
  const response=await fetch('search-apps',{method:'POST',credentials:'omit',
   headers:{...isoHeaders,'X-Builder-Query':encodeURIComponent(query)},
   signal:AbortSignal.any([search.controller.signal,AbortSignal.timeout(15000)])});
  if(!response.ok)throw Error('catalogue');
  const data=await response.json();
  if(!active())return;
  mergeApps(search,data);
 }catch{
  if(!active())return;
  search.error=true;
  mergeApps(search,offlineResults(search.term));
  toast('WinGet unavailable. Showing offline matches.');
 }
 search.pending=false;
 const focused=document.activeElement?.dataset?.do;
 filterApps(query);
 if(focused?.startsWith('app:'))$('#results [data-do="'+focused+'"]')?.focus({preventScroll:true});
}
let iconRequests=0;
async function fetchAppIcon(app){
 iconRequests++;
 app.loading=true;
 app.requested=true;
 try{
  const result=await fetch('app-icon',{headers:{...isoHeaders,'X-Builder-App':app.id},credentials:'omit',signal:AbortSignal.timeout(18000)});
  if(!result.ok)return;
  const {icon,site}=await result.json();
  if(!/^data:image\/(png|jpeg|webp|x-icon);base64,/.test(icon))return;
  const img=new Image();
  img.src=icon;await img.decode();
  if(img.naturalWidth<12||img.naturalHeight<12)return;
  app.icon=icon;app.site=site;
  if(s.extraApps.get(app.n)!==app)return;
  const slot=$('[data-do="app:'+app.n+'"] .appPlaceholder');
  if(slot)slot.outerHTML=appLogo(app.n);
 }catch{ /* Artwork is optional. Keep the neutral icon if there is no exact match. */ }
 finally{iconRequests--;app.loading=false;loadVisibleIcons()}
}
function loadVisibleIcons(){
 if(!nativeIso||s.appSearch?.error)return;
 for(const slot of all('#results .appitem:not([hidden]) .appPlaceholder')){
  // Leave connections available for the next search, even on a full page of results.
  if(iconRequests>=4)break;
  const n=Number(slot.parentElement.dataset.do.split(':')[1]),app=s.extraApps.get(n);
  if(app&&!app.requested)fetchAppIcon(app);
 }
}
