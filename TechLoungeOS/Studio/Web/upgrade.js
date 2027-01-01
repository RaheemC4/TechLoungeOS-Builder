let pcOpen=false,pcBusy=false;
function openPc(){
 if(pcOpen||s.view!=='edit'||modal.open)return;
 stopWave();
 pcOpen=true;document.body.classList.add('onPc');
 $('#steps').hidden=true;
 $('#media').className='pcCard';
 $('#media').innerHTML=`<div class="sleeve"><div class="gridlines"></div><div class="specTop"><span>${icon('laptop')}This PC</span><span></span></div>
  <div class="mediaArt pcArt" aria-hidden="true"><div class="orbit"><i></i><i></i><i></i><div class="pcGlass">${icon('monitor-up')}</div></div></div>
  <div id="identity"><h2>Windows 11</h2><p></p></div></div><div id="specs"></div>`;
 $('#title').textContent='Upgrade this PC';
 $('#page').className='pcPage';
 $('#actions').innerHTML=button('pc-back','Back','arrow-left','ghost')+'<div class="grow"></div><div id="pcPrimary"></div>';
 $('#page').innerHTML='<p class="intro">Check for a newer Windows build without changing your ISO.</p>'+
  group('Windows version',panel(`<div class="versions"><div class="versionSide" id="installed"></div>${icon('arrow-right')}<div class="versionSide" id="candidate"></div></div>
  <div class="row">${glyph('info')}<div class="grow"><div id="pcStatus" role="status"></div><small id="pcElapsed"></small></div></div><div id="pcMore"></div>`),
  button('pc-refresh','Check again','refresh-cw','ghost'))+
  note('<span id="pcNote"></span>','shield-check');
 if(!livePending&&Date.now()-liveTime>60000)checkPcNow();else livePage();
}
function leavePc(){
 if(pcBusy)return;
 pcOpen=false;document.body.classList.remove('onPc');
 $('#media').className='';$('#media').replaceChildren();$('#page').className='';
 $('#steps').hidden=s.direct;render(-1);
}
let pcReview;
function pcAction(action,index){
 if(action==='pc')return openPc();
 if(!pcOpen||pcBusy)return;
 if(action==='pc-back'||action==='pc-done')return leavePc();
 if(livePending)return;
 if(action==='pc-refresh')return checkPcNow();
 if(action==='pc-list'&&liveInfo?.others?.length){
  const list=liveInfo.others.map((item,i)=>row(item.kind==='Driver'?'hard-drive':'boxes',esc(item.title),
   esc(item.reason||item.kind),item.key?button('pc-item:'+i,'Review','','ghost'):'')).join('');
  show('Other updates','boxes',panel(list)+note('Choose one update to review. No other updates will be installed.'),done(),true);
  return;
 }
 if(action==='pc-open'&&pcReview&&modal.open&&$('#pcConfirm')&&!exitAnimation)return launchUpgrade(pcReview);
 const recovery=action==='pc-recovery';
 const offer=recovery?liveInfo?.standalone:action==='pc-item'?liveInfo?.others?.[index]:action==='pc-upgrade'?liveInfo?.target:null;
 if(!offer?.key)return;
 pcReview=offer.key;
 const heading=recovery?'Standalone Windows update':'Review update';
 const title=recovery?offer.kb+' · Build '+offer.build:offer.title;
 const detail=recovery?'Builder downloads the update and its prerequisites directly from Microsoft, verifies the files and asks Windows to apply them. This can help when Windows Update fails.':
  'Windows Update will check this exact update again before you can install it.';
 show(heading,'monitor-up',panel(row('shield-check',esc(title),detail,''))+
  note('Administrator permission opens the final confirmation. Nothing installs until you choose Install update. Save your work first.'),
  cancel()+button('pc-open','Continue','shield-check','primary','id="pcConfirm"'));
}
async function launchUpgrade(key){
 dismiss(true);pcReview=null;pcBusy=true;pcStarted=performance.now();
 pcStage('Waiting for administrator permission or your decision in the secure review.');
 const warn=event=>{event.preventDefault();event.returnValue=true};
 window.addEventListener('beforeunload',warn);
 let recheck=true;
 try{
  const reply=await fetch('upgrade',{method:'POST',headers:{...isoHeaders,'X-Builder-Update':key},credentials:'omit',cache:'no-store'});
  if(!reply.ok)throw Error();
  const result=await reply.json();
  if(result.cancelled)toast('Review cancelled. No changes made.');
  else if(result.error)toast(result.error);
  else if(!result.opened){recheck=false;toast('The installation review didn’t open. Check again to retry.')}
 }catch{toast('The review could not be reached. Check Windows update history before retrying.')}
 finally{
  window.removeEventListener('beforeunload',warn);
  if(!recheck)await finishCheckCycle(checkMotion('.pcGlass','signal'));
  pcBusy=false;
  if(recheck)await checkPcNow();
  else pcStage('');
 }
}
