const modal=$('#modal');
let pending,exitAnimation,originalFocus,prevSource;
const cancel=()=>button('close','Cancel','','ghost');
const done=()=>button('close','Done','','primary');
function show(title,i,content,actions=done(),wide=false){
 clearInterval(pending);exitAnimation?.cancel();exitAnimation=null;
 const open=modal.open;if(!open)originalFocus=document.activeElement;
 modal.className=wide?'wide':'';
 modal.innerHTML=`<div class="sheet"><div class="sheetHead">${icon(i)}<h2 id="question">${title}</h2>${square('close','x','Close')}</div><div class="sheetBody">${content}</div>${actions?`<div class="sheetFoot">${actions}</div>`:''}</div>`;
 if(!open)modal.showModal();
 animate($('.sheet'),[{opacity:.2,transform:open?'translateX(12px)':'translateY(12px) scale(.976)'},{opacity:1,transform:'none'}],200);
 (modal.querySelector('[autofocus]')||modal.querySelector('.sheetFoot .ghost')||modal.querySelector('button')).focus({preventScroll:true});
}
function dismiss(now=false){
 if(modal.hasAttribute('data-locked'))return;
 if(folderPicker)cancelFolder();
 clearInterval(pending);
 if(!modal.open)return;
 function finish(){modal.close();modal.replaceChildren();modal.className='';exitAnimation=null;if(originalFocus?.isConnected)originalFocus.focus({preventScroll:true})}
 if(now||reduced.matches||contrast.matches||document.hidden){exitAnimation?.cancel();finish();return}
 if(exitAnimation)return;
 modal.classList.add('closing');
 exitAnimation=animate(modal,[{opacity:1,transform:'none'},{opacity:0,transform:'translateY(7px) scale(.98)'}],130);
 exitAnimation.onfinish=finish;
}
const choices=(a,items,value,i,details=[])=>panel(items.map((n,idx)=>button(a+':'+idx,`<span class="grow">${esc(n)}${details[idx]?'<small>'+esc(details[idx])+'</small>':''}</span>`+icon(value===idx?'check':'chevron-right'),i,'choice',`aria-pressed="${value===idx}"`)).join(''));
function starterApps(){
 const missing=starters.filter((_,i)=>!s.added.has(i)).length;
 const items=starters.map((_,i)=>'<div>'+appLogo(i)+apps[i]+(s.added.has(i)?icon('check'):'')+'</div>');
 show('Starter apps','sparkles','<p>These nine apps include two browsers. You can also choose individual apps from the main list.</p>'+
   panel('<div class="starterGrid">'+items.join('')+'</div>'),
   button('close','Choose individually','','ghost')+button('apply-preset',missing?'Add '+missing+(missing===1?' app':' apps'):'All added','plus','primary',missing?'':'disabled'),true);
}
function reviewChoices(){
 const item=(step,shape,title,value)=>row(shape,title,esc(value),button('edit-choice:'+step,'Edit','','ghost','aria-label="Edit '+title+'"'));
 const names=(set,options)=>[...set].map(i=>options[i]).join(', ');
 const update=s.updates&&s.checked?selectedRelease().target:null;
 const os=heading()+' · '+(update?'Update to '+update.name+' (build '+update.build+')':'Keep the current version');
 show('Review your setup','layers',panel(
  item(0,'disc-3','Windows image',sourceName()+' · '+os)+
  item(1,'boxes','Left out of Windows',names(s.removed,components.map(c=>c[0]))||'None. Keep everything.')+
  item(2,'layout-grid','Optional apps',[...s.added].map(n=>optionalApp(n).name).join(', ')||'None')+
  item(3,'wallpaper','Wallpaper',s.wall===1?s.customName:wallName())+
  item(3,'globe','Region and keyboard',regions[s.region]+' · '+keyboards[s.keys]+' keyboard')),
  button('close','Back to Finish','arrow-left','primary'),true);
}
function loadSource(v,lang='English (UK)',source=null,downloaded=false){
 s.discOrigin=downloaded?'download':'swap';s.discId=(s.discId||0)+1;
 dismiss(true);resetVersion();clearOriginal();s.source=source;s.file=v;s.lang=lang;s.edition=0;log(sourceName()+' selected');
 go(0);if(typeof resetNavigation==='function')resetNavigation();animate($('#identity'),[{opacity:0,transform:'translateY(6px)'},{opacity:1,transform:'none'}],260);
}
function dispatch(a,v,b){
 if(choosingIso)return;
 if(s.view==='download'){if(a==='cancel-download')cancelTransfer();return}
 if(a==='pc'||a.startsWith('pc-')){pcAction(a,v);return}
 const active=s.view!=='edit';
 if(a==='menu'){$('#shell').classList.toggle('open');return}
 if(a==='close'){dismiss();return}
 if(a==='diagnostics'){show('Build details','file-text','<div class="logpane">'+s.activity.map(esc).join('\n')+'</div>');return}
 if(a==='help'){
  const upgrading=typeof pcOpen!=='undefined'&&pcOpen;
  show('Using Builder','circle-help',upgrading?
   panel(row('monitor-check','Check your version','Compare the installed Windows build with Microsoft’s latest stable release.','')+
    row('laptop','Check compatibility','Builder asks Windows which updates apply to this PC. Other updates and drivers are listed separately.','')+
    row('hard-drive-download','If Windows Update fails','Where available, review the standalone package from Microsoft for your installed Windows release. It cannot bypass an incompatible PC or a pending restart.','')+
    row('shield-check','Keep control','Review the update in Builder before choosing Install. Save your work before restarting.','')):
   panel(row('disc-3','Customise Windows','Choose ISO to customise opens File Explorer.','')+
    row('sliders-horizontal','Move between steps','Use Continue or select a step to edit your choices. Start over clears your choices and keeps the ISO.','')+
    row('usb','Review and finish','Save a verified ISO, prepare a bootable USB or do both. You must confirm before Builder erases a USB.','')+
    row('monitor-check','After installing Windows','When you first sign in, your chosen apps download and install automatically. Keep the PC online.','')+
    row('hard-drive-download','Already have a finished ISO?','Create a bootable USB from an existing ISO. This skips any changes you made in Builder.','')+
    (typeof pcOpen==='undefined'?'':row('monitor-up','Upgrade this PC','Check this PC for Windows updates independently of your ISO.',''))),
    done());return
 }
 if(a==='reset'){
  show('Start over?','rotate-ccw','<p>Go back to step 1 and reset your edition, ISO updates, app choices, wallpaper, region, keyboard and output settings.</p>'+
   (s.file>=0?panel(row('disc-3','Keep this ISO selected',esc(sourceName()),icon('circle-check'))):'')+
   note('Your files and completed builds stay on your PC.','shield-check'),
   button('close','Keep editing','','ghost','autofocus')+button('resetYes','Start over','','danger'));return
 }
 if(a==='resetYes'){dismiss(true);resetVersion();clearOriginal();s={...fresh(),file:s.file,source:s.source,lang:s.lang,discId:s.discId};prevSource=null;if(typeof resetNavigation==='function')resetNavigation();edit();return}
 if(a==='show-folder'&&(s.view==='done'||s.view==='stopped')&&s.mode!==0){showOutput();return}
 if(active){jobAction(a);return}
 if(a==='choose-folder'){chooseFolder();return}
 if(a==='step'||a==='back'||a==='next'){
  if(s.direct&&prevSource){s=prevSource;prevSource=null;if(a==='back'||s.file<0){go(s.step);return}}
  go(a==='step'?v:s.step+(a==='next'?1:-1));return;
 }
 if(a.startsWith('recent-')){recentAction(a,b);return}
 if(a==='direct'){explainUsb();return}
 if(a==='direct-current'){useCurrentIso();return}
 if(a==='direct-pick'||a==='browse'){chooseIso(a==='direct-pick');return}
 if(a==='retry-picture'){if(s.pictureIssue&&!s.loadingPicture){clearOriginal();render()}return}
 if(a==='details'){
  const extra=s.source?row('disc-3','Image size',sourceGb()+' GB · '+imageEditions().length+' editions',''):
   row('globe','Language',esc(sourceSummary()),'','sky');
  show('Image details','disc-3',panel(row('file-text','Source file',esc(sourceName()),'')+row('layers','Edition',esc(heading())+' · x64','')+extra)+
   note('Builder checks your ISO again before the build.'));return}
 if(a==='review'){reviewChoices();return}
 if(a==='edit-choice'){dismiss(true);s.reviewing=true;go(v);return}
 if(a==='finish-edit'){go(4);return}
 if(a==='download'){download();return}
 if(a==='language'){show('Windows language','globe',choices('lang',languages.map(l=>l.name),s.downloadLang,'languages'),button('language-back','Back','arrow-left','ghost'));return}
 if(a==='language-back'){languagePicker();return}
 if(a==='lang'){s.downloadLang=v;languagePicker();return}
 if(a==='website'){api('website').catch(e=>toast(e.message));return}
 if(a==='link'){linkPicker();return}
 if(a==='use-link'){
  const input=$('#isoLink');
  if(!input.value.trim()){input.focus();$('#validation').textContent='Paste the 64-bit download link from Microsoft.';return}
  doDownload(input.value.trim());return;
 }
 if(a==='get'){doDownload();return}
 if(a==='version'){checkIsoVersion(b);return}
 const lists={edition:['Windows edition',imageEditions(),'layers'],wall:['Background choice',['Built-in wallpapers','My own picture','Original ISO wallpaper'],'image'],region:['Region',regions,'globe'],keys:['Keyboard layout',keyboards,'keyboard']};
 if(a in lists){const [t,items,i]=lists[a];show(t,i,choices('set-'+a,items,s[a],i),cancel());return}
 if(a.startsWith('set-')){
  dismiss(true);
  if(a==='set-edition'&&v===s.edition)return;
  s[a.slice(4)]=v;
  if(a==='set-edition'){resetVersion();clearOriginal()}
  render();return;
 }
 if(a==='updates'){chooseIsoUpdate();return}
 if(a==='remove'||a==='gaming'){
  if(a==='gaming'){
   const keep=components.slice(0,9).every((_,i)=>s.removed.has(i));
   for(let i=0;i<9;i++)keep?s.removed.delete(i):s.removed.add(i);
  }else s.removed.has(v)?s.removed.delete(v):s.removed.add(v);
  render();
  const el=a==='remove'?$('[data-do="remove:'+v+'"] .itemState'):$('.removalGrid');
  animate(el,[{opacity:.4,transform:'translateY(3px)'},{opacity:1,transform:'none'}],165);return;
 }
 if(a==='clear-query'){
  const input=$('#query');
  input.value='';input.focus({preventScroll:true});
  input.dispatchEvent(new Event('input',{bubbles:true}));
  return;
 }
 if(a==='appPage'){s.appPage=v;pageApps(true);return}
 if(a==='preset'){starterApps();return}
 if(a==='app'||a==='library'||a==='apply-preset'||a==='clear'){
  if(a==='app'){
   if(s.added.has(v))s.added.delete(v);
   else{
    s.added.add(v);
    const app=optionalApp(v);
    if(nativeIso&&!app.icon&&!app.loading)fetchAppIcon(app);
   }
  }
  if(a==='library')s.onlyAdded=!s.onlyAdded;
  if(a==='apply-preset'){dismiss(true);starters.forEach((_,i)=>s.added.add(i));s.onlyAdded=true}
  if(a==='clear'){s.added.clear();s.onlyAdded=false}
  if(!s.added.size)s.onlyAdded=false;
  if(a!=='app'){s.appPage=0;$('#query').value=''}
  render();
  const result=a==='app'?$('#results [data-do="app:'+v+'"]>.ico'):$('#results');
  if(!result)$('#query').focus({preventScroll:true});
  animate(result,[{opacity:0,transform:'translateY(3px)'},{opacity:1,transform:'none'}],180);return;
 }
 if(a==='tone'||a==='design'||a==='mode'){
  const old=$('.wall img')?.cloneNode();
  s[a]=v;render();
  if(old&&old.src!==$('.wall img').src&&!reduced.matches){$('.wall').insertBefore(old,$('.wall div'));const swap=animate(old,[{opacity:1},{opacity:0}],320);if(swap)swap.onfinish=()=>old.remove();else old.remove()}
  if(a==='mode')animate($('.mode[aria-pressed=true]>.ico'),[{transform:'scale(.4)'},{transform:'scale(1)'}],180);
  return;
 }
 if(a==='picture'){choosePicture();return}
 if(a==='path'){show('Rename ISO','file-text','<label>ISO filename<input id="filename" value="'+esc(s.output)+'" autofocus maxlength="80"></label><small>Builder adds .iso for you.</small><p role="alert" id="validation" class="warn"></p>',cancel()+button('savePath','Use filename','','primary'));return}
 if(a==='savePath'){
  const input=$('#filename'),base=input.value.trim().replace(/\.iso$/i,'').trim();
  const name=base+'.iso';
  if(!base||/[<>:"/\\|?*\x00-\x1f]|\.$/.test(base)||/^(CON|PRN|AUX|NUL|COM\d|LPT\d) *\./i.test(name)||name.length>80){
   $('#validation').textContent='Use a Windows filename up to 76 characters, such as Windows 11 Home. Leave out the folder.';
   input.focus();return;
  }
  dismiss(true);s.output=name;render();return
 }
 if(a==='iso-instead'&&!s.direct){dismiss(true);s.drive=null;s.disk=-1;s.mode=1;render();return}
 if(a==='disk'){drivePicker();return}
 if(a==='selectDisk'&&drives[v]&&!drives[v].issue){dismiss(true);s.disk=v;s.drive=drives[v];render();return}
 if(a==='start'){review();return}
 if(a==='confirm'){begin();return}
}
