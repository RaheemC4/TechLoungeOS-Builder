function elapsedText(ms){
 const seconds=Math.floor(ms/1000),pad=n=>String(n).padStart(2,'0');
 return (seconds>=3600?Math.floor(seconds/3600)+':':'')+pad(Math.floor(seconds/60)%60)+':'+pad(seconds%60);
}
async function api(route,method='POST',headers={},data){
 const reply=await fetch(route,{method,headers:{...isoHeaders,...headers},body:data?JSON.stringify(data):undefined,cache:'no-store'});
 const result=await reply.json();
 if(!reply.ok)throw Error(result.error||'Builder couldn’t complete this action. Try again.');
 return result;
}
let drives=[];
async function drivePicker(){
 // Starting a new scan invalidates the previous drive token, even on Cancel.
 if(s.drive){s.drive=null;s.disk=-1;render()}
 drives=[];
 const alternative=()=>s.direct?'':button('iso-instead','Save ISO instead','disc-3');
 show('Checking connected drives','usb',note('Looking for USB drives and checking which disks are safe to use…','hard-drive'),cancel());
 const sheet=$('.sheet'),start=performance.now();
 const timer=setInterval(()=>{
  if(sheet.isConnected)sheet.querySelector('.explain span').textContent='Waiting for Windows to list connected disks · '+elapsedText(performance.now()-start);
 },1000);
 try{
  const list=await api('drives');
  if(!sheet.isConnected)return;
  drives=list;
  const options=list.map((d,i)=>button('selectDisk:'+i,
   label(esc(d.label),esc(d.issue||'Disk '+d.number+' · Available'))+icon(d.issue?'circle-alert':'chevron-right'),
   'usb','choice',d.issue?'disabled':'')).join('');
  show('Choose a USB drive','usb',list.length?
   '<p>Choose the USB you want to erase. You’ll confirm the drive before writing.</p>'+panel(options):
   note('No USB drives found. Connect a USB drive, then refresh. Internal disks are excluded.','hard-drive'),
   cancel()+(list.some(d=>!d.issue)?'':alternative())+button('disk','Refresh','refresh-cw','primary'));
 }catch(e){
  if(sheet.isConnected)show('Couldn’t list USB drives','circle-alert',note(esc(e.message)),cancel()+alternative()+button('disk','Try again','refresh-cw','primary'));
 }finally{clearInterval(timer)}
}
function review(){
 if(s.view!=='edit'||!s.source?.id)return;
 if(s.checking){toast('Wait for the ISO check to finish.');return}
 const usb=s.mode!==1,iso=s.mode!==0;
 if(usb&&!s.drive){drivePicker();return}
 if(usb&&!/^[A-Za-z0-9 _-]{1,11}$/.test(s.usb.trim())){toast('Use 1–11 letters, numbers, spaces, hyphens or underscores.');$('#volume').focus();return}
 if(iso&&!saveFolder()){chooseFolder();return}
 const details=row('disc-3',esc(sourceName()),s.direct?'Use Windows as supplied':esc(heading()),'')+
  (s.updates&&s.checked&&!s.direct?row('refresh-cw','Try Windows build '+esc(selectedRelease().target.build),'If the update cannot be applied safely, continue with your original version.',''):'')+
  (iso?row('file-text','Save verified ISO',esc(outputFile()),''):'')+
  (usb?row('usb','Disk '+s.drive.number+' · '+diskName(),'New name · '+esc(s.usb.trim().toUpperCase()),''):'');
 const setup=s.direct?'Copies the finished ISO and adds a separate TechLoungeTweaks installer to the USB.':
  'Includes TechLoungeTweaks, Edge, Office, Store, Xbox, runtimes, HatchZip, Shiftd and graphics setup. Applies Builder’s gaming, power and legacy network sharing settings. Builder may use tens of GB of temporary space and clears it automatically when safe.';
 show(usb?(iso?'Review USB and ISO':'Review USB drive'):'Review ISO build',usb?'usb':'disc-3',panel(details)+
  (usb?'<div class="warning">This will erase all files and partitions on disk '+s.drive.number+'. Back up anything you need first.</div>':'')+
  note(setup)+note(usb?'Approve the Windows administrator prompt, then confirm the USB drive. Keep Builder open until it finishes.':
   'Saving an ISO skips extra compression, so the file may be larger. Choose USB + ISO to let Builder compress it if needed for your drive.','shield-check'),
  button('close','Cancel','','ghost','autofocus')+button('confirm',usb?'Continue to confirmation':'Build ISO','shield-check','primary'),true);
}
function selections(){
 const updates=!s.direct&&s.updates&&s.checked;
 return {Source:s.source.id,Edition:isoEdition().index,Direct:s.direct,Mode:s.mode,Drive:s.drive?.id,Label:s.usb,
  Folder:saveFolder()?.Id,Name:s.output,Removed:[...s.removed],Apps:[...s.added].map(n=>optionalApp(n).id),
  Region:s.region,Keyboard:s.keys,Updates:updates,UpdateKey:updates?selectedRelease().key:null,
  Picture:s.wall===1?s.pictureId:null,Preset:s.wall===0?designs[s.design].toLowerCase().replaceAll(' ','-')+'.'+tones[s.tone].toLowerCase():null};
}
let jobTimer,watching=false,launching=false;
function edit(){
 clearTimeout(jobTimer);document.body.removeAttribute('data-job');s.view='edit';
 $('#rail').inert=false;
 $('#page').className='';render(-1);
}
function buildView(){
 s.activity=[];
 dismiss(true);s.view='run';
 document.body.setAttribute('data-job','');$('#rail').inert=true;
 $('#title').textContent=s.mode===1?'Building your ISO':s.mode===2?'Creating your USB and ISO':'Creating your setup USB';
 $('#page').className='building';
 $('#page').innerHTML=hero('Windows 11',modes[s.mode],s.mode===1?esc(s.output):diskName(),'','layers')+
 panel('<div class="progressBox"><div class="between"><h2>Overall progress <small>Estimated</small></h2><span class="number" id="overallPct">0%</span></div>'+
 '<div class="line" id="overallBar" role="progressbar" aria-label="Estimated overall progress" aria-valuenow="0"><div></div></div>'+
 '<div class="stageRow"><div role="status"><span id="stageCount"></span><strong id="stageName">Checking your selections</strong></div><span class="number" id="pct">0%</span></div>'+
 '<div class="line" id="stageBar" role="progressbar" aria-labelledby="stageCount stageName" aria-valuenow="0"><div></div></div>'+
 '<div class="buildClock"><span>'+icon('clock-3')+'Elapsed <time id="buildElapsed">00:00</time></span><span id="lastUpdate"></span></div></div>'+
 '<div class="phase busy">'+icon('refresh-cw')+'<div id="jobDetail">Preparing your build…</div></div><div id="phases"></div>');
 $('#actions').innerHTML='<small>Keep Builder open. Do not restart or disconnect drives.</small><div class="grow"></div>'+
 button('diagnostics','Activity','activity','ghost')+button('stop','Stop','circle-stop','ghost','disabled');
 $('#title').focus();$('#scroll').scrollTop=0;$('#work').scrollTo(0,0);mediaCard();
 animate($('#page'),[{opacity:.2,transform:'translateY(12px)'},{opacity:1,transform:'none'}]);
}
async function begin(){
 if(s.view!=='edit'||!modal.open||launching)return;
 const input=selections();
 launching=true;buildView();
 try{const initial=await api('build','POST',{},input);paintJob(initial)}
 catch(e){showResult({Stage:'Check your choices',State:'failed',Detail:e.message},0);return}
 finally{launching=false}
 if(s.view==='run')watchJob();
}
async function watchJob(){
 if(watching||s.view!=='run')return;
 watching=true;
 try{paintJob(await api('progress','GET'))}
 catch{if(s.view==='run')$('#jobDetail').textContent='Waiting for Builder to respond. Keep the PC on and the USB connected. Retrying…'}
 finally{
  watching=false;
  if(s.view==='run')jobTimer=setTimeout(watchJob,500);
 }
}
function meter(bar,label,percent,reset=false){
 label.textContent=percent+'%';
 bar.setAttribute('aria-valuenow',percent);
 const fill=bar.firstChild;
 fill.style.transition=reset?'none':'';
 fill.style.transform='scaleX('+percent/100+')';
}
function paintJob({report:r,active,stopping,events,elapsed,quiet,stages=[],savedId}){
 if(s.view!=='run')return;
 const index=r.StageNumber-1,complete=r.State==='done';
 const plan=stages.map((name,i)=>(i+1)+'. '+name+
  (i<index||complete?' · 100%':i===index?' · '+r.StagePercent+'%':''));
 s.activity=[...plan,'','Activity',...events];
 if(r.UpdateNotice)s.activity.unshift(r.UpdateNotice,'');
 if(r.Work)s.activity.push('','Workspace',r.Work);
 if(r.Diagnostics)s.activity.push('','Diagnostics',r.Diagnostics);
 if(r.Detail&&!active)s.activity.push('',r.Detail);
 if(!active){showResult(r,elapsed,stages,savedId);return}
 const stage=$('#stageName'),counter=$('#stageCount');
 const position='Stage '+r.StageNumber+' of '+stages.length;
 const changed=counter.textContent!==position;
 const title=stopping&&!r.Protected?'Stopping safely…':stages[index]||r.Stage;
 if(changed||stage.textContent!==title){
  counter.textContent=position;
  stage.textContent=title;
  animate(stage,[{opacity:.35,transform:'translateY(4px)'},{opacity:1,transform:'none'}],180);
  $('#phases').innerHTML=(index>0?'<div class="phase done">'+icon('check')+esc(stages[index-1])+'<span>100%</span></div>':'')+
   (stages[index+1]?'<div class="phase">'+icon('arrow-right')+'Next · '+esc(stages[index+1])+'</div>':'');
 }
 const hint=r.Stage==='Checking connected drives'?'Reading disk identities and excluding system drives.':
  r.Stage==='Waiting for Windows administrator approval'?'Approve the Windows prompt to continue, or cancel to return to Builder.':
  r.Stage==='Waiting for your confirmation'?'Check the source and destination in the confirmation window. No write has started.':
  r.Stage==='Mounting image'?'Windows is making the selected edition available for changes.':
  r.Stage==='Discarding the update and restoring your original Windows build'?'Your settings and other choices are safe. Builder will continue with your original edition.':
  r.Stage==='Exporting selected edition'?'Windows is extracting the selected edition and checking its integrity.':
  r.Stage==='Copying Windows installation media'?'Copying setup files into the build workspace.':'';
 const detail=$('#jobDetail');
 const operation=title!==r.Stage?r.Stage:'';
 const usbWait=quiet>=20000&&r.Writing&&
  (r.Stage==='Verifying every USB file'||r.Stage==='Writing Windows setup files');
 const message=stopping&&!r.Protected?'Waiting for Windows to finish the current operation and clean up.':
  [operation,r.Detail||hint,usbWait?'Waiting for the USB drive. Keep it connected.':''].filter(Boolean).join(' · ')||'Waiting for Windows to finish this stage.';
 if(detail.textContent!==message)detail.textContent=message;
 const warning=r.Protected?'Do not force close Builder or restart. Keep all drives connected.':
  'Keep Builder open. Do not restart or disconnect drives.';
 if($('#actions small').textContent!==warning)$('#actions small').textContent=warning;
 $('#buildElapsed').textContent=elapsedText(elapsed);
 $('#lastUpdate').textContent=quiet>=10000?'Last progress '+elapsedText(quiet)+' ago':'';
 meter($('#overallBar'),$('#overallPct'),r.Overall);
 meter($('#stageBar'),$('#pct'),r.StagePercent,changed);
 const stop=$('[data-do=stop]');
 stop.disabled=r.Protected||stopping||r.Stage.includes('confirmation');
 if($('.logpane'))$('.logpane').textContent=s.activity.join('\n');
}
function showResult(r,elapsed,stages=[],savedId){
 clearTimeout(jobTimer);dismiss(true);
 const ok=r.State==='done';
 s.savedId=r.Saved&&savedId;
 const step=stages[r.StageNumber-1];
 const position=ok?'100% complete · ':step?'Stage '+r.StageNumber+' of '+stages.length+' · '+r.Overall+'% overall · ':'';
 const conflict=!ok&&r.UpdateConflict&&s.checked&&s.updates;
 s.view=ok?'done':'stopped';
 $('#title').textContent=ok?'Ready to use':r.Stage;
 $('#page').className='finished';
 const message=ok?(r.UpdateNotice?'Your setup files passed verification using your original Windows build.':
  s.direct?'Run the separate TechLoungeTweaks installer after Windows setup.':'Your setup files passed verification.'):
  (r.Writing?'The USB may be incomplete. Recreate it before installing Windows.':s.mode===1?'Review your choices before trying again.':'The USB was not erased.');
 $('#page').innerHTML=hero(position+elapsedText(elapsed),ok?['USB ready','ISO ready','USB and ISO ready'][s.mode]:esc(step||r.Stage),esc(message),'',ok?'circle-check':'circle-alert')+
 group(ok?'Verified output':'Build details',panel(
  (r.UpdateNotice?row('info','Optional update skipped',esc(r.UpdateNotice),''):
   ok&&!s.direct&&s.checked&&s.updates?row('circle-check','Windows update verified','Build '+esc(selectedRelease().target.build)+' included in your setup files.',''):'')+
  (ok&&s.mode!==1?row('usb',diskName(),'Restart the target PC and choose this USB in its boot menu.',icon('circle-check')):'')+
  (r.Saved?row('disc-3','Saved ISO',esc(r.Saved),button('show-folder','Show in folder','folder-open')):'')+
  (s.savedId&&s.mode!==0?row('usb',ok?'Use this ISO on a USB drive':'Your ISO is ready',
   'Skip rebuilding Windows. Choose a USB drive and review it before erasing anything.',
   button('saved-usb',ok?'Create USB from saved ISO':'Retry USB from saved ISO','usb','primary')):'')+
  (conflict?row('shield-check','Windows update conflict','This update could change settings or restore removed components. Review your choices with the original Windows version. Your other selections are saved.',''):
   !ok?row('info',r.State==='cancelled'?'Build cancelled':'Builder couldn’t finish',esc(r.Detail||'Your choices are still here.'),''):'')+
  (r.CleanupWarning?row('info','Cleanup needs attention',esc(r.CleanupWarning),''):'')+
  (r.Work||r.Diagnostics?row('folder',r.Work?'Build workspace':'Temporary files removed',
    esc(r.Work||'Diagnostic logs saved. Open Activity for the file location.'),button('diagnostics','Activity','activity','ghost')):'')));
 $('#actions').innerHTML='<div class="grow"></div>'+button('return',ok?'Back to Builder':'Review choices','arrow-left',conflict?'ghost':'primary')+
   (conflict?button('skip-iso-update','Review without update','rotate-ccw','primary'):'');
 $('#title').focus();mediaCard();refreshRecent();
 animate($('#page section'),[{opacity:.2,transform:'translateY(8px)'},{opacity:1,transform:'none'}]);
}
async function jobAction(a){
 if(a==='saved-usb'&&s.savedId&&s.view!=='run'){
  const id=s.savedId;
  s.drive=null;s.disk=-1;
  edit();
  await chooseNative(true,id);
  return;
 }
 if(a==='stop'&&s.view==='run'){
  show('Stop this build?','circle-stop','<p>Builder will wait for Windows to finish the current operation. Keep the PC on and all drives connected.</p>',
    button('close','Keep building','','ghost','autofocus')+button('abort','Stop build','','danger'));return;
 }
 if(a==='abort'&&s.view==='run'){
  dismiss(true);
  try{paintJob(await api('stop'))}catch{toast('Stop request failed. Keep Builder open and try again.')}
 }
 if(a==='skip-iso-update'&&s.view==='stopped'){
  s.updates=false;
  a='return';
 }
 if(a==='return'&&s.view!=='run'){
  if(s.view==='done'){
   if(s.direct&&prevSource){s=prevSource;prevSource=null}
   else{s.step=0;resetNavigation()}
  }
  s.drive=null;s.disk=-1;
  edit();$('#title').focus({preventScroll:true});
 }
}
