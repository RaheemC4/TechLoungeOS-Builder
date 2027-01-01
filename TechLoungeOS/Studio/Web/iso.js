const nativeIso=true;
const sourceName=()=>s.source?.filename||'';
const sourceGb=()=>s.source?+(s.source.bytes/1e9).toFixed(2):0;
const isoEdition=()=>s.source?.editions[s.edition];
const sourceSummary=()=>s.source?'Build '+isoEdition().build:'';
const isoHeaders={'X-Builder':'1'};
let isoReadClock;
function isoWait(){
 show('Opening your ISO','disc-3','<div class="isoWait" role="status">'+icon('refresh-cw')+'<div><b>Reading Windows editions…</b><small>Your ISO stays on this PC.</small></div></div>','');
 modal.dataset.locked='';
 modal.querySelector('.sheetHead button').hidden=true;
 const start=performance.now(),detail=$('.isoWait small');
 clearInterval(isoReadClock);
 isoReadClock=setInterval(()=>{
  const seconds=Math.floor((performance.now()-start)/1000);
  if(seconds>=4)detail.textContent='Waiting for the ISO reader · '+seconds+'s. Keep the source drive connected. Your ISO stays unchanged.';
 },1000);
}
function isoProblem(direct,reason){
 const issues={
  edition:'Choose a Windows 11 x64 ISO with an install.wim or install.esd file.',
  format:'Choose a Windows disc image with the .iso extension.',
  busy:'A file picker is already open. Return to that window to choose an ISO.',
  picker:'Windows couldn’t open the file picker. Close any open selection window and try again.',
  connection:'Builder has lost its connection. Reopen it to use a recent ISO.',
  stale:'This ISO has changed or moved. Choose it again to read the latest copy.',
  read:'Windows couldn’t read the setup files. Check that the download finished and the drive is connected.'
 };
 const retry=button(direct?'direct-pick':'browse','Choose another ISO','folder-open','primary');
 const title=reason==='picker'?'Choose a local ISO':reason==='busy'?'Finish choosing your ISO':reason==='connection'?'Reopen Builder':'Couldn’t open this ISO';
 const message=issues[reason]||issues.read;
 if(modal.open&&$('#question')?.textContent===title&&$('.sheetBody p')?.textContent===message)return;
 show(title,'disc-3','<p>'+message+'</p>'+(s.file>=0?note('Your previous selection is still here.','circle-check'):''),
  cancel()+(reason==='busy'?'':retry));
}
function acceptSource(source,direct){
 if(!source?.editions?.length||!source.filename||!source.bytes)throw Error('edition');
 if(direct)copySource(0,source);
 else loadSource(0,'',source);
}
// Retain the current sheet and its backdrop until a file is actually selected.
let choosingIso=false;
function lockPicker(busy){
 if(!busy)clearInterval(isoReadClock);
 choosingIso=busy;
 $('#shell').inert=busy;
 if(modal.open){
  if(busy)modal.dataset.locked='';else delete modal.dataset.locked;
  modal.querySelector('.sheet').inert=busy;
 }
}
async function chooseNative(direct,reuse=null){
 if(choosingIso)return;
 lockPicker(true);
 let waiting;
 const reading=()=>{waiting=setTimeout(()=>{if(choosingIso)isoWait()},180)};
 if(reuse)reading();else window.addEventListener('focus',reading,{once:true});
 let source;
 try{
  const route=reuse?(direct?'reuse-usb':'reuse'):(direct?'copy':'choose');
  const headers=reuse?{...isoHeaders,'X-Recent-ISO':reuse}:isoHeaders;
  const reply=await fetch(route,{method:'POST',headers,credentials:'omit',cache:'no-store'});
  source=reply.ok?await reply.json():{error:reuse?'connection':'picker'};
 }catch{source={error:reuse?'connection':'picker'}}
 finally{
  clearTimeout(waiting);window.removeEventListener('focus',reading);
  lockPicker(false);refreshRecent();
 }
 if(source.cancelled){if($('.isoWait'))dismiss(true);return}
 if(reuse&&source.error==='stale'){
  if($('.isoWait'))dismiss(true);
  toast('The ISO has changed or moved. Choose it again.');return;
 }
 if(source.error){isoProblem(direct,source.error);return}
 try{acceptSource(source,direct)}catch{isoProblem(direct,'edition')}
}
function explainUsb(){
 const loaded=s.file>=0;
 const file=loaded?panel(row('disc-3',esc(sourceName()),'Original ISO · '+sourceGb()+' GB','')):'';
 const intro=loaded?'Use an existing ISO to start a PC and install Windows. Your edits stay in Builder and won’t be added to this USB.':'Choose a Windows ISO, then a USB drive. The finished USB lets you start a PC and install Windows.';
 const actions=loaded?button('direct-pick','Choose another ISO','folder-open')+button('direct-current','Use this ISO','disc-3','primary'):button('direct-pick','Choose ISO in File Explorer','folder-open','primary');
 show('Create a bootable USB','usb','<p>'+intro+'</p>'+file+'<p>Builder downloads TechLoungeTweaks to the USB. Run it after installing Windows.</p>'+note('You’ll review the drive before erasing it.','shield-check'),cancel()+actions,loaded);
}
async function useCurrentIso(){
 if(s.file<0)return;
 if(s.source?.id){
  show('Checking your ISO','disc-3',note('Confirming the file is still available. Your USB is untouched.','file-text'),'');
  const source=s.source;
  try{await inspectSelected(source,isoEdition(),'available',AbortSignal.timeout(4500))}
  catch{
   if(!modal.open||s.source!==source||$('#question')?.textContent!=='Checking your ISO')return;
   show('Choose the ISO again','disc-3','<p>Builder couldn’t confirm that the file is still in the same place and unchanged.</p>',cancel()+button('direct-pick','Find ISO','folder-open','primary'));return;
  }
  if(!modal.open||s.source!==source||$('#question')?.textContent!=='Checking your ISO')return;
 }
 copySource(s.file,s.source);
}
function chooseIso(direct){chooseNative(direct)}
async function inspectSelected(source,edition,kind,signal){
 const url='iso/'+source.id+'/'+edition.index+'/'+kind;
 const result=await fetch(url,{cache:'no-store',credentials:'omit',headers:isoHeaders,signal});
 if(!result.ok){
  if(result.status===410)throw Error('changed');
  if(kind==='updates'){
   const detail=await result.json().catch(()=>null);
   if(detail?.error)throw Error(detail.error);
  }
  throw Error('offline');
 }
 return result;
}
function copySource(file,source){
 dismiss(true);prevSource??=s;
 s={...fresh(),source,file,direct:true,step:4};
 render(1);
}
function originalHint(){
 if(s.isoPicture)return note('Read from '+esc(sourceName())+' · '+esc(heading()),'disc-3');
 if(s.pictureIssue)return note('Couldn’t read this edition’s original picture. Your ISO stays unchanged.')+button('retry-picture','Try again','refresh-cw','ghost');
 return '';
}
async function loadOriginal(){
 if(!s.source?.id||s.wall!==2||s.step!==3||s.isoPicture||s.pictureIssue||s.loadingPicture)return;
 const state=s,edition=isoEdition();
 let picture=null;
 const stop=new AbortController();state.loadingPicture=stop;
 const current=()=>state===s&&isoEdition()===edition&&s.loadingPicture===stop;
 try{
  const reply=await inspectSelected(s.source,edition,'wallpaper',stop.signal);
  const blob=await reply.blob();
  if(blob.type!=='image/jpeg'||!blob.size||blob.size>33554432)throw Error('image');
  const src=await new Promise((resolve,reject)=>{const reader=new FileReader();reader.onload=()=>resolve(reader.result);reader.onerror=reject;reader.readAsDataURL(blob)});
  const img=new Image();img.src=src;await img.decode();
  if(img.naturalWidth*img.naturalHeight>60000000)throw Error('size');
  picture=src;
 }catch{ /* Leave the missing wallpaper available to retry. */ }
 finally{
  if(current()&&s.step===3&&s.wall===2)await finishCheckCycle(checkMotion('.wall>.ico'));
  if(state.loadingPicture===stop){
   if(current()){state.isoPicture=picture;state.pictureIssue=!picture}
   state.loadingPicture=null;
   if(state===s&&s.step===3&&s.wall===2&&s.view==='edit'&&!(typeof pcOpen!=='undefined'&&pcOpen)){
    render();animate($('.wall img'),[{opacity:0},{opacity:1}],270);
   }
  }
 }
}
function clearOriginal(){
 s.loadingPicture?.abort();s.loadingPicture=null;s.isoPicture=null;s.pictureIssue=false;
}
