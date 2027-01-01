'use strict';
const $=s=>document.querySelector(s), all=s=>[...document.querySelectorAll(s)];
const esc=s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
const icon=n=>n?`<svg class="ico" aria-hidden="true"><use href="#i-${n}"/></svg>`:'';
const button=(a,t,i='',c='',more='')=>`<button data-do="${a}" class="${c}" ${more}>${icon(i)}${t}</button>`;
const square=(a,i,t)=>button(a,'',i,'square ghost',`aria-label="${t}"`);
const pick=(a,t,label)=>button(a,esc(t)+icon('chevron-down'),'','picker',`aria-label="${esc(label)} · ${esc(t)}"`);
const toggle=(a,on,label)=>button(a,'','','switch',`role="switch" aria-checked="${on}" aria-label="${esc(label)}"`);
const glyph=(i,c='')=>`<div class="glyph ${c}">${icon(i)}</div>`;
const label=(t,d='')=>`<div class="grow"><b>${t}</b>${d?`<small>${d}</small>`:''}</div>`;
const row=(i,t,d,action,c='')=>`<div class="row">${i?glyph(i,c):''}${label(t,d)}${action}</div>`;
const panel=s=>`<div class="panel">${s}</div>`;
const group=(title,body,action='')=>`<section><div class="between"><h2>${title}</h2>${action}</div>${body}</section>`;
const note=(s,i='info')=>`<div class="explain">${icon(i)}<span>${s}</span></div>`;
const steps=['Windows image','Built-in apps','Add apps','Personalisation','Finish'],symbols=['disc-3','boxes','layout-grid','wallpaper','usb'];
const designs=['Waterfall','Coastal Arch','Dune Horizon','Lighthouse Point','Alpine Lake'],tones=['Ice','Violet','Amber'];
const regions=['United Kingdom','United States','Canada','Australia','Ireland','Keep ISO region'];
const keyboards=['United Kingdom','United States','US International','French','German','Keep ISO keyboard'];
const components=[['News','newspaper'],['Weather','cloud-sun'],['Get Help','life-buoy'],['Windows Tips','lightbulb'],['Solitaire','spade'],['People','users'],['Feedback Hub','message-square'],['Phone Link','smartphone'],['Clipchamp','clapperboard'],['XPS printer','printer'],['Work Folders','folder-sync']];
const apps=['Discord','Brave','Google Chrome','Steam','MSI Afterburner','Stremio','Proton VPN','ChatGPT','HWiNFO64','OBS Studio','Firefox','VLC media player','Epic Games Launcher','Ubisoft Connect','EA App','GOG Galaxy','Battle.net','Rockstar Games Launcher','Amazon Games','Opera GX','Vivaldi','Microsoft Edge WebView2'];
const logos=['Discord','Brave','Chrome','Steam','Afterburner','Stremio','ProtonVPN','ChatGPT','HWiNFO',
 'OBSProject.OBSStudio','Mozilla.Firefox','VideoLAN.VLC','EpicGames.EpicGamesLauncher','Ubisoft.Connect','ElectronicArts.EADesktop','GOG.Galaxy','Blizzard.BattleNet','RockstarGames.Launcher','Amazon.Games','Opera.OperaGX','Vivaldi.Vivaldi','Microsoft.EdgeWebView2Runtime'];
const starters=logos.slice(0,9);
const modes=['Setup USB','Save ISO','USB + ISO'];
const fresh=()=>({step:0,file:-1,edition:0,checked:false,updates:false,removed:new Set(),added:new Set(),extraApps:new Map(),nextApp:apps.length,design:0,tone:0,wall:0,region:0,keys:0,mode:0,disk:-1,usb:'WINDOWS 11',output:'WINDOWS 11.ISO',direct:false,activity:[],view:'edit'});
let s=fresh();
const reduced=matchMedia('(prefers-reduced-motion: reduce)'), contrast=matchMedia('(forced-colors: active)');
function animate(el,frames,ms=235){
 if(!el||reduced.matches||contrast.matches||document.hidden)return;
 const motion=el.animate(frames,{duration:ms,easing:'cubic-bezier(.17,.82,.23,1)'});
 // Anchor the first frame to the page clock even when a new layer is still being drawn.
 if(document.timeline.currentTime!=null)motion.startTime=document.timeline.currentTime;
 return motion;
}
const imageEditions=()=>s.source?.editions.map(e=>e.label)||[];
const heading=()=>imageEditions()[s.edition],wallName=()=>s.wall===2?'Original background':s.wall===1?(s.custom?'My picture':'Choose a picture'):designs[s.design]+' · '+tones[s.tone];
const wallpaper=(d=s.design,t=s.tone)=>images[designs[d].toLowerCase().replaceAll(' ','-')+'-'+tones[t].toLowerCase()];

let toastTimer;
function toast(msg){
 const el=$('#toast');el.textContent=msg;el.classList.add('show');clearTimeout(toastTimer);
 toastTimer=setTimeout(()=>el.classList.remove('show'),2400);
}
function log(msg){s.activity.unshift(msg);s.activity.length=Math.min(s.activity.length,40)}
function removal(index){
 const [name,shape]=components[index],omit=s.removed.has(index);
 const status=omit?'Left out':'Included';
 return button('remove:'+index,glyph(shape)+'<span class="grow">'+name+'</span><span class="itemState">'+icon(omit?'x':'check')+status+'</span>','','componentChoice'+(omit?' omitted':''),
  'aria-label="'+(omit?'Keep ':'Leave out ')+name+'" title="'+(omit?'Keep ':'Leave out ')+name+'"');
}
function componentPage(){
 const leftOut=components.slice(0,9).filter((_,i)=>s.removed.has(i)).length;
 const action=leftOut===0?
  '<div class="appSuggestion"><small id="appAdvice">Recommended for a lighter setup</small>'+
  button('gaming','Leave out all 9 apps','sparkles','offerAction','aria-describedby="appAdvice"')+'</div>':
  button('gaming',leftOut===9?'Keep all 9 apps':'Leave out all 9 apps',leftOut===9?'rotate-ccw':'','ghost');
 const grid=(first,last)=>panel('<div class="grid2 removalGrid">'+components.slice(first,last).map((_,i)=>removal(first+i)).join('')+'</div>');
 return '<p class="intro">Everything is included by default. Select an item to leave it out, or select it again to keep it.</p>'+
 group('Windows apps',grid(0,9),action)+
 group('Windows features',grid(9,11)+note('XPS printer saves documents as files. Work Folders syncs files with a workplace. If unsure, keep both.'));
}
function appsPage(){
 return '<p class="intro">These apps install the first time you sign in to your new setup. You can continue without adding any.</p>'+
 group(s.onlyAdded?'Selected apps ('+s.added.size+')':'Choose apps',panel('<div class="appFilters">'+
  '<div class="search">'+icon('search')+'<input id="query" type="search" maxlength="100" aria-label="Search apps" placeholder="Search apps" autocomplete="off">'+
  button('clear-query','','x','clearQuery','aria-label="Clear search" title="Clear search"')+'</div>'+
  button('library',s.onlyAdded?'All apps':'Selected ('+s.added.size+')','','ghost',s.added.size?'':'disabled')+
  '</div><div id="results" class="appgrid">'+appItems('',s.onlyAdded)+'</div><div class="appPager" hidden></div>'),
  '<div class="tools">'+button('preset','View starter apps','sparkles')+button('clear','Clear selection','trash-2','ghost',s.added.size?'':'disabled')+'</div>');
}
function segment(a,labels,index){
 return `<div class="segments">${labels.map((n,i)=>button(a+':'+i,n,'','',`aria-pressed="${index===i}"`)).join('')}</div>`;
}
function stylePage(){
 loadOriginal();
 const wall=previewWall();
 const caption=wall||s.wall!==2?wallName():s.loadingPicture?'Reading your wallpaper…':'Original wallpaper unavailable';
 const pictures=designs.map((d,i)=>button('design:'+i,`<img alt="" src="${wallpaper(i)}"><span>${d}</span>`,'','thumb',`aria-pressed="${s.design===i}"`)).join('');
 return group('Desktop wallpaper',imageField()+`<div class="wall">${wall?`<img src="${wall}" alt="${wallName()}">`:icon(s.loadingPicture&&s.wall===2?'refresh-cw':'image')}<div role="status">${caption}</div></div>`+
 (s.wall===0?`<div class="thumbs">${pictures}</div><div class="between"><b>Colour</b>${segment('tone',tones.map((n,i)=>`<i class="tone t${i}"></i>${n}`),s.tone)}</div>`:s.wall===2?originalHint():''),
 pick('wall',['Built-in wallpapers','My own picture','Original ISO wallpaper'][s.wall],'Background choice'))+
 group('Region and keyboard',panel(`<div class="grid2">${row('globe','Region','',pick('region',regions[s.region],'Region'))}${row('keyboard','Keyboard','',pick('keys',keyboards[s.keys],'Keyboard'),'violet')}</div>`));
}
const optionalCount=()=>s.added.size===0?'No optional apps':s.added.size+(s.added.size===1?' optional app':' optional apps');
function outputPage(){
 const summary=s.direct?
  row('disc-3',esc(sourceName()),'Windows stays unchanged. Builder adds a separate TechLoungeTweaks installer to the USB.',button('direct-pick','Change ISO','','ghost')):
  row('layers',esc(heading()),(s.updates&&s.checked?'Windows '+esc(selectedRelease().target.name)+' · ':'')+
   (s.removed.size?s.removed.size+' left out':'Keep all components')+' · '+optionalCount()+' · '+wallName(),button('review','Review choices','','ghost'));
 const modesHtml=modes.map((m,i)=>button('mode:'+i,glyph(['usb','disc-3','layers'][i])+label(m,['Start setup from a USB drive','Keep a file for later','Create both'][i])+icon(s.mode===i?'circle-check':'circle-dashed'),'','mode','aria-pressed="'+(i===s.mode)+'"')).join('');
 const fileRow=s.mode!==0?outputRow():'';
 const usbRow=s.mode!==1?row('usb','USB drive',s.disk<0?'Connect a USB drive and choose it here.':diskName(),button('disk',s.disk<0?'Choose USB drive':'Change drive','hard-drive'))+
 row('file-text','USB name','The name shown in File Explorer. You can keep the default.',
 '<input id="volume" aria-label="USB name" value="'+esc(s.usb)+'" maxlength="11" spellcheck="false">'):'';
 return group(s.direct?'Finished ISO':'Build summary',panel(summary))+
 group(s.direct?'Choose your USB drive':'What would you like to create?',(s.direct?'':'<div class="modes">'+modesHtml+'</div>')+
 panel(fileRow+usbRow)+note(s.mode===1?'Builder saves the ISO after verification. Replacing an existing file requires your confirmation.':'Creating a USB erases every partition on the selected drive. You’ll confirm the disk before Builder writes to it.','shield-check'));
}
const diskName=()=>esc(s.drive?.label||'No drive selected');
const views=[imagePage,componentPage,appsPage,stylePage,outputPage];
function render(direction=0){
 const scroller=getComputedStyle($('#work')).display==='block'?$('#work'):$('#scroll'),top=scroller.scrollTop,prev=document.activeElement?.dataset?.do,query=$('#query')?.value;
 if(s.appSearch&&(!query||s.step!==2||direction))cancelAppSearch();
 $('#title').textContent=s.direct?'Create a setup USB':steps[s.step];cursor();
 $('#page').innerHTML=views[s.step]();footer();scroller.scrollTop=direction?0:top;
 if(direction){$('#title').focus({preventScroll:true});animate($('#page'),[{transform:`translateX(${direction*12}px)`},{transform:'none'}],210);}
 else{if(query&&$('#query')){$('#query').value=query;filterApps(query)}
 if(prev)all('#shell [data-do]').find(b=>b.dataset.do===prev&&!b.disabled)?.focus({preventScroll:true})}
 mediaCard();
}
function go(step,fromHistory=false){
 if(s.view!=='edit')return;
 if(step!==s.step)s.appPage=0;
 if(step===4&&s.wall===1&&!s.custom){go(3);toast('Choose your picture first.');return}
 if(step===4)s.reviewing=false;
 if(step&&s.file<0){toast('Choose a Windows ISO first.');return}
 trackStep(step,fromHistory);
 const dir=Math.sign(step-s.step);s.step=step;s.direct=false;render(dir);
}
function init(){
 shell();
 render();initRecent();initFolder();initNavigation();initWorkspace();document.fonts.ready.then(()=>{if(!pcOpen)cursor()});
 
 const pause=()=>document.body.classList.toggle('paused',document.hidden);
 new IntersectionObserver(([entry])=>$('#media').classList.toggle('away',!entry.isIntersecting)).observe($('#media'));
 document.addEventListener('visibilitychange',pause);pause();
 document.addEventListener('click',e=>{
  const b=e.target.closest('[data-do]');if(!b||b.disabled)return;
  const [a,v]=b.dataset.do.split(':');
  dispatch(a,Number(v),b);
  
 });
 document.addEventListener('input',e=>{
  if(e.target.id==='volume')s.usb=e.target.value;
  if(e.target.id==='query'){s.appPage=0;filterApps(e.target.value)}

 });
 document.addEventListener('keydown',e=>{
  if(!pcOpen&&!s.direct&&e.ctrlKey&&e.key==='k'&&!$('#modal').open&&s.view==='edit'){e.preventDefault();go(2);$('#query')?.focus()}
 });
 $('#modal').addEventListener('cancel',e=>{e.preventDefault();dismiss()});
 $('#modal').addEventListener('click',e=>{if(e.target===$('#modal'))dismiss()});
}
