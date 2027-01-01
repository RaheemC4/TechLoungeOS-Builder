// A recent ISO is a shortcut. The host validates it again before returning fresh editions.
let recentIso=null,recentRequest=0,recentChecking=false;
const recentPath=recent=>recent.folder?recent.folder.replace(/\\?$/,'\\')+recent.filename:recent.filename;
function recentPanel(){
 const recent=recentIso;
 if(!recent||s.source)return '';
 const ready=recent.state==='ready';
 const title=' title="'+esc(recentPath(recent))+'"';
 const message=ready?'<span class="recentLocation"'+title+'><bdi>'+esc(recent.folder||recent.drive)+'</bdi> · '+Number((recent.bytes/1e9).toFixed(2))+' GB</span>':
  recent.state==='changed'?'This file has changed. Choose it again to check the new version.':
  'File unavailable. Reconnect the drive or find the ISO in its new location.';
 const actions=ready&&recent.finished?button('recent-usb','Create USB','usb','primary'):
  ready?button('recent-edit','Customise','sliders-horizontal','primary')+button('recent-usb','Use for USB','usb','ghost'):
  button('recent-check','Check again','refresh-cw','ghost')+button('browse',recent.state==='changed'?'Choose again':'Find ISO','folder-open');
 return '<section class="recentIso"><div class="between"><h2>'+(recent.finished?'Last saved ISO':'Recent ISO')+'</h2>'+
  button('recent-forget','Forget','','ghost','title="Remove the shortcut and keep the file"')+'</div>'+
  panel(row(ready?'history':'circle-alert','<bdi'+title+'>'+esc(recent.filename)+'</bdi>',message,'<div class="tools">'+actions+'</div>'))+'</section>';
}
async function refreshRecent(manual=false){
 if(!nativeIso||recentChecking)return;
 const button=manual&&$('[data-do=recent-check]');
 if(button){
  recentChecking=true;
  button.disabled=true;button.classList.add('spin');button.setAttribute('aria-busy','true');
 }
 const request=++recentRequest;
 try{
  let value;
  try{
   const result=await fetch('recent',{headers:{...isoHeaders,'X-Builder-Location':'1'},cache:'no-store',credentials:'omit',signal:AbortSignal.timeout(15000)});
   if(!result.ok)throw Error();
   value=await result.json();
  }finally{
   if(button){
    await finishCheckCycle(checkMotion('[data-do=recent-check] .ico'));
    button.disabled=false;button.classList.remove('spin');button.removeAttribute('aria-busy');
    recentChecking=false;
   }
  }
  if(request!==recentRequest)return;
  const old=recentIso;
  recentIso=value.id?value:null;
  if(old?.id!==recentIso?.id||old?.state!==recentIso?.state){
   if(!pcOpen&&s.view==='edit'&&!s.direct&&s.step===0&&!s.source){
    const start=$('#recentSlot');
    if(start){
     start.innerHTML=recentPanel();
     $('.file [data-do=browse]')?.classList.toggle('primary',s.file<0&&recentIso?.state!=='ready');
     animate(start.firstElementChild,[{opacity:.75,transform:'translateY(-3px)'},{opacity:1,transform:'none'}],170);
    }
   }
  }else if(manual)toast(recentIso?.state==='ready'?'ISO available':'Choose the file again or reconnect its drive.');
 }catch{if(manual)toast('Reopen Builder to check this ISO.')}
}
async function recentAction(a,b){
 if(a==='recent-check')return refreshRecent(true);
 if(!nativeIso)return;
 if(a==='recent-confirm'){
  // Bind the prompt to the shortcut it showed, even if another Builder window changes it.
  const id=b.dataset.recentId;
  if(!id||!modal.open||exitAnimation)return;
  dismiss(true);recentRequest++;recentChecking=false;
  try{
   const result=await fetch('forget',{method:'POST',headers:{...isoHeaders,'X-Recent-ISO':id},cache:'no-store',credentials:'omit'});
   if(result.ok&&(await result.json()).forgotten)toast('Shortcut removed. Your ISO is unchanged.');
   else toast('Couldn’t remove this shortcut. Check the current selection.');
  }catch{toast('Reopen Builder to remove this shortcut.')}
  await refreshRecent();
  if(!recentIso&&!modal.open&&s.step===0)$('.file [data-do=browse]')?.focus({preventScroll:true});
  return;
 }
 if(!recentIso)return;
 const id=recentIso.id;
 if(a==='recent-forget'){
  show('Forget this ISO?','history','<p>This removes the shortcut from Recent ISO. The file stays on your drive.</p>'+
   '<bdi class="recentPath">'+esc(recentPath(recentIso))+'</bdi>',
   cancel()+button('recent-confirm','Forget','','primary','data-recent-id="'+esc(id)+'"'));
  return;
 }
 if(a==='recent-edit'||a==='recent-usb')chooseNative(a==='recent-usb',id);
}
function initRecent(){
 if(!nativeIso)return;
 refreshRecent();
 window.addEventListener('focus',()=>{if(!modal.open&&!pcOpen&&s.step===0&&!s.source)refreshRecent()});
}
