const selectedRelease=()=>s.isoReport||{current:isoEdition()};
function releasePanel(){
 const {current,target,ahead,checkedOn,warning,newer,advisory}=selectedRelease();
 const build=(label,release,c='')=>`<div class="versionSide ${c}"><span>${label}</span>
 <div><strong>${esc(release.name)}</strong><span>Build ${esc(release.build)}</span></div>
 <small>${release.date?'Released '+release.date:'Release date unavailable'}</small></div>`;
 const result=s.checked?`<div class="versions" role="status">
  ${build('Your ISO',current)}
  ${target?icon('arrow-right')+build(warning?'Latest release':'Update available',target,'newBuild'):`<div class="currentBuild">${icon('circle-check')}${ahead?'Ahead of the stable build':'Up to date'}</div>`}
 </div>`:'';
 const compare=button('version',s.checked?'<span class="checkLabel"><span>Check ISO again</span><span>Checking ISO…</span></span>':s.checking?'Checking this ISO…':'Check this ISO for updates','refresh-cw',s.checking?'ghost spin':s.checked?'ghost':'offerAction',s.checking?'disabled aria-busy="true"':'');
 const apply=target?.name===current.name?'Add latest build':'Add '+esc(target?.name||'')+' to build';
 const offer=warning?row('shield-check','Keeping your original Windows build',esc(warning),''):target&&s.checked?row(s.updates?'circle-check':'sparkles',
   s.updates?esc(target.name)+' added to build':newer?'Reviewed update for this edition':'Update Windows',
   (newer?'Build '+esc(newer)+' is unverified for this edition. ':'')+
   (advisory?esc(advisory)+' ':'Builder will try build '+esc(target.build)+'. ')+
   'If the update is unavailable or fails checks, Builder will keep your original version and tell you.',
   button('updates',s.updates?'Undo':apply,s.updates?'rotate-ccw':'arrow-down-to-line',s.updates?'ghost':'offerAction',s.checking?'disabled':'')):'';
 const hint=s.isoError?esc(s.isoError):s.checked?(checkedOn?'Checked with Microsoft on '+checkedOn:'Checked with Microsoft')+'. Your original ISO stays unchanged.':
   'See whether a newer Windows build is available.';
 const status='<span class="isoCheckStatus">'+hint+'</span>';
 const content=s.checked?panel(result+offer)+note(status,'shield-check'):
   panel(row('disc-3','Windows updates for this ISO',status,compare));
 return `<section class="isoUpdates" aria-label="Updates for the selected ISO">${s.checked?'<div class="between"><h2>ISO updates</h2>'+compare+'</div>':''}${content}</section>`;
}
function resetVersion(){
 s.checking?.abort();s.checking=null;s.checked=false;s.updates=false;s.isoReport=null;s.isoError='';
}
function chooseIsoUpdate(){
 if(s.file<0||!s.checked||s.checking||!selectedRelease().target||selectedRelease().warning||!selectedRelease().key)return;
 s.updates=!s.updates;
 const target=selectedRelease().target;
 log(s.updates?'Added '+target.name+' build '+target.build:'Removed the optional ISO update');
 $('.isoUpdates').outerHTML=releasePanel();
 const action=$('[data-do=updates]');action.focus({preventScroll:true});
 animate(action.closest('.row'),[{opacity:.4,transform:'translateY(4px)'},{opacity:1,transform:'none'}]);
 if(typeof pcOpen!=='undefined')mediaCard();
}
function setRechecking(busy){
 const check=$('[data-do=version]'),apply=$('[data-do=updates]');
 check.disabled=busy;
 check.classList.toggle('spin',busy);
 check.setAttribute('aria-busy',String(busy));
 if(apply)apply.disabled=busy;
}
// Let a manual check finish its current pass, including fast responses and errors.
// Read the actual animation so reduced motion, hidden pages and navigation stay responsive.
function finishCheckCycle(scan){
 if(!scan||document.hidden||reduced.matches||contrast.matches||scan.playState!=='running')return;
 const duration=scan.effect.getTiming().duration;
 if(!Number.isFinite(duration)||duration<=0)return;
 // Completed CSS iterations can report an edge a fraction of a millisecond early.
 const passes=Math.floor((scan.currentTime+0.1)/duration)+1;
 scan.effect.updateTiming({iterations:passes,fill:'forwards'});
 return new Promise(resolve=>{
  // A paused or hidden view must never hold up the result.
  const end=()=>{clearTimeout(timer);document.removeEventListener('visibilitychange',end);resolve()};
  const timer=setTimeout(end,duration+600);
  document.addEventListener('visibilitychange',end);
  scan.finished.then(end,end);
 });
}
function checkMotion(selector,name='turn'){
 return $(selector)?.getAnimations({subtree:true}).find(a=>a.animationName===name);
}
async function checkIsoVersion(){
 if(s.file<0||s.checking)return;
 const oldTarget=s.updates&&selectedRelease().key;
 const previous=s.checked?releasePanel():null;
 s.isoError='';
 const token=new AbortController(),state=s;
 s.checking=token;
 if(previous)setRechecking(true);
 else $('.isoUpdates').outerHTML=releasePanel();
 if(typeof pcOpen!=='undefined')mediaCard();
 const scan=checkMotion('.discScan i','readDisc');
 const status=$('.isoCheckStatus'),hint=status?.textContent,start=performance.now();
 const timer=state.source&&status?setInterval(()=>{
  const seconds=Math.floor((performance.now()-start)/1000);
  if(token===state.checking&&seconds>=4)status.textContent='Waiting for Microsoft release information · '+seconds+'s. Your ISO stays unchanged.';
 },1000):null;
 // A second click during fade-out can reuse the beam at its last edge.
 if(scan){
  const edge=scan.playState==='finished'?scan.effect.getComputedTiming().endTime:0;
  scan.effect.updateTiming({iterations:Infinity});
  if(document.timeline.currentTime!=null)scan.startTime=document.timeline.currentTime-edge;
 }
 try{
  let report;
  if(state.source){
   const response=await inspectSelected(state.source,isoEdition(),'updates',AbortSignal.any([token.signal,AbortSignal.timeout(30000)]));
   report=await response.json();
   if(report.current.build!==state.source.editions[state.edition].build)throw Error('changed');
  }else if(!scan)await new Promise(resolve=>setTimeout(resolve,640));
  await finishCheckCycle(scan);
  if(state.checking!==token)return;
  if(report)state.isoReport=report;
  state.checked=true;
  const {current,target}=state.isoReport;
  state.updates=!state.isoReport.warning&&!!oldTarget&&oldTarget===state.isoReport.key;
  if(oldTarget&&!state.updates)state.isoError='The available update changed. Your earlier choice was removed. Review the new result before continuing.';
  state.activity.unshift(current.name+' · '+current.build+(target?' → '+target.name+' · '+target.build:' · No newer build'));
 }catch(error){
  await finishCheckCycle(scan);
  if(state.checking!==token)return;
  if(error.message==='changed'){
   state.checked=false;state.updates=false;state.isoReport=null;
   state.isoError='This file has changed. Choose the ISO again.';
  }else{
   state.isoError=state.checked?'Couldn’t refresh the update list. Showing your last check. Try again.':
    'Couldn’t check for updates. Check your connection and try again, or continue with the original Windows version.';
   state.activity.unshift('Windows update check failed. '+error.message);
  }
 }finally{
  clearInterval(timer);
  if(status?.isConnected&&status.textContent!==hint)status.textContent=hint;
  if(state.checking!==token)return;
  state.checking=null;
  if(state!==s||s.direct||(typeof pcOpen!=='undefined'&&pcOpen))return;
  if(typeof pcOpen!=='undefined')mediaCard();
  if(s.view!=='edit'||s.step!==0)return;
  const el=$('[data-do="version"]')?.closest('section');
  if(!el)return;
  const panel=releasePanel();
  if(previous===panel)setRechecking(false);
  else el.outerHTML=panel;
  const next=$('[data-do="version"]');
  if(!$('#modal').open&&document.activeElement===document.body)next.focus({preventScroll:true});
  const summary=$('.versions');
  if(!previous&&summary)animate(summary,[{opacity:.3,transform:'translateY(-4px)'},{opacity:1,transform:'none'}]);
 }
}
