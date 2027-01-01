let liveInfo,liveRead,liveError=false,livePending=false,liveTime=0;
let pcPhase='',pcStarted=0,pcChanged=0,pcTimer;
async function readPc(endpoint){
 const offers=endpoint==='offers';
 const reply=await fetch(endpoint,{method:offers?'POST':'GET',cache:'no-store',credentials:'omit',headers:isoHeaders,signal:AbortSignal.timeout(offers?95000:16000)});
 if(!reply.ok)throw Error('Version check unavailable');
 return reply.json();
}
function pcElapsed(){
 const clock=$('#pcElapsed');
 if(!clock)return;
 const duration=Math.floor((performance.now()-pcStarted)/1000);
 const wait=Math.floor((performance.now()-pcChanged)/1000);
 const time=String(Math.floor(duration/60)).padStart(2,'0')+':'+String(duration%60).padStart(2,'0');
 clock.textContent=pcPhase?'Elapsed '+time+(wait>=10?' · Waiting for a response for '+wait+'s':''):'';
}
function pcStage(phase){
 clearInterval(pcTimer);
 pcPhase=phase;pcChanged=performance.now();
 if(phase)pcTimer=setInterval(pcElapsed,1000);
 if(pcOpen)livePage();
}
async function checkPcNow(){
 if(livePending||pcBusy)return;
 livePending=true;pcStarted=performance.now();
 pcStage('Reading the Windows version on this PC…');
 let result;
 try{
  const local=await readPc('local');
  if(local.build!==liveRead?.build){liveRead=local;liveInfo=null}
  pcStage('Looking up published builds in Microsoft’s release history…');
  result=await readPc('latest');
  if(result.current?.build!==local.build)throw Error('Build changed');
  pcStage('Asking Windows Update which updates apply to this PC…');
  let scan;
  try{scan=await readPc('offers')}
  catch{scan={error:'Windows Update didn’t respond. You can safely retry the check.'}}
  result={...result,...scan};
  if(scan.restart)result.standalone=null;
  result.target=scan.offers?.find(o=>o.windows&&o.key);
  result.others=(scan.offers||[]).filter(o=>o!==result.target);
 }catch{
  result={current:liveRead,error:'The check couldn’t finish. Check your connection and try again.'};
 }finally{
  // Keep the previous comparison in place until the pulse has faded out.
  if(pcOpen)await finishCheckCycle(checkMotion('.pcGlass','signal'));
  liveRead=result.current;liveInfo=result;liveError=!!result.error;
  liveTime=Date.now();livePending=false;pcStage('');
 }
}
function livePage(){
 const current=liveRead,info=liveInfo||{},target=info.target;
 const exact=info.exact&&!target&&!info.restart&&!info.error;
 const name=current?.edition==='Professional'?'Pro':current?.edition==='Core'?'Home':current?.edition;
 const card=$('#media'),checking=livePending||pcBusy;
 const put=(id,html)=>{const el=$(id);if(el.dataset.content!==html){el.innerHTML=html;el.dataset.content=html}};
 card.classList.toggle('working',checking);card.classList.toggle('success',!!exact);
 put('.specTop span:last-child',pcBusy?'Review':checking?'Checking…':'Live check');
 put('.pcGlass',icon(exact?'monitor-check':'monitor-up'));
 const os=current?Number(current.build.split('.')[0])>=22000?'Windows 11':'Windows 10':'Windows';
 put('#identity h2',os+' '+esc(name||''));
 put('#identity p',current?esc(current.name)+' &nbsp; · &nbsp; Build '+esc(current.build):liveError?'Check unavailable':'Reading Windows…');
 put('#specs',current?`<div class="spec">${icon('boxes')}Architecture<strong>${esc(current.architecture)}</strong></div><div class="spec">${icon('hard-drive')}Free space<strong>${current.freeGb} GB</strong></div>`:'');
 const side=(title,v)=>`<span>${title}</span><div><strong>${esc(v.name||v.kind)}</strong>${v.build?'<span>Build '+esc(v.build)+'</span>':''}</div>${v.date?'<small>Released '+esc(v.date)+'</small>':''}`;
 const refresh=$('.pcPage [data-do=pc-refresh]');
 refresh.disabled=checking;refresh.classList.toggle('spin',checking);refresh.setAttribute('aria-busy',String(checking));
 put('#installed',current?side('Installed',current):'<span>Installed</span>');
 $('.versions').setAttribute('aria-busy',String(checking));
 $('#candidate').classList.toggle('newBuild',!!target&&!checking);
 const status=info.restart?'Restart needed':info.error?'Check incomplete':exact?'Up to date':'No build offered';
 put('#candidate',target?side('Offered to this PC',target):info.standalone?side('Published by Microsoft',info.standalone):livePending&&!liveInfo?'<span>Checking for updates…</span>':'<b>'+status+'</b>');
 $('.versions>.ico').style.visibility=target||info.standalone?'visible':'hidden';
 const summary=info.restart?'Save your work and restart Windows before checking again.':info.error||target?.title||info.blocker||
   (exact?'Your Windows build is current.':info.standalone?'Windows Update hasn’t offered this build. A standalone package is available.':'Windows Update didn’t offer a newer Windows build.');
 put('#pcStatus',esc(pcPhase||summary));
 pcElapsed();
 const extra=info.others?.length||0;
 const standalone=info.standalone;
 put('#pcMore',(extra?row('boxes','Other updates ('+extra+')','Review each update separately.',button('pc-list','View updates','','ghost')):'')+
  (standalone?row('hard-drive-download','Standalone update',esc(standalone.kb+' · Build '+standalone.build)+' · Microsoft Update Catalog',target?button('pc-recovery','Review package','','ghost'):''):''));
 all('#pcMore button').forEach(b=>b.disabled=checking);
 $('[data-do=pc-back]').disabled=pcBusy;
 put('#pcNote',checking?(pcBusy?'Follow the secure review. Do not force close Builder during installation.':'You can go back safely. This check doesn’t install anything.'):
   standalone?'If Windows Update fails, try the standalone package. Windows checks compatibility before installation.':'You’ll review each update before installation. Builder won’t restart your PC.');
 put('#pcPrimary',checking?button('pc-status',pcBusy?'Review in progress':'Checking…','refresh-cw','spin','disabled'):
   target?button('pc-upgrade','Review update','monitor-up','offerAction'):
   standalone?button('pc-recovery','Review package','hard-drive-download','primary'):
   liveError?button('pc-refresh','Try again','refresh-cw','primary'):
   button('pc-status',status,exact?'circle-check':'info',exact?'confirmed':'ghost','disabled'));
}
