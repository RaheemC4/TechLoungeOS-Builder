// Only the download percentage advances the surface. The stream has its own clock.
function downloadScene(art){
 const disc=art.querySelector('.record');
 const edge=blockLayer(art,'discEdge'),stream=blockLayer(art,'discStream');
 // Stagger arrivals evenly. The golden angle separates neighbours in the
 // funnel and each cube follows its own curve, even during a long stall.
 const count=modest?450:800;
 const funnelSpeed=.85;
 // Bake the faint tail into each sprite once to avoid a second draw per cube.
 const trails=cubes.map(cube=>{
  const sprite=document.createElement('canvas');
  sprite.width=cube.width;sprite.height=140;
  const pen=sprite.getContext('2d');
  pen.fillStyle='#dec8ff7a';pen.fillRect(22,1,4,91);
  pen.drawImage(cube,0,92);
  return sprite;
 });
 const goldenAngle=Math.PI*(3-Math.sqrt(5));
 const drops=Array.from({length:count},(_,i)=>({
  phase:(i+.65*noise(i))/count,angle:i*goldenAngle,
  bend:.27+.22*noise(i+2),lane:.32+.68*Math.sqrt(noise(i+5)),
  size:.52+.46*noise(i+1),tone:i%cubes.length
 }));
 // Project a square grid onto the recording plane. Stagger the landing of each
 // tile and merge the inner rows into the existing holographic material.
 const tiles=[],grid=modest?14:19;
 for(let j=-grid;j<=grid;j++)for(let i=-grid;i<=grid;i++){
  const x=(i-j)/grid,y=(i+j)/grid,d=Math.hypot(x,y);
  if(d>.135&&d<1){
   const k=tiles.length;
   tiles.push({x,y,d,offset:(noise(k)-.5)*.145,tone:Math.floor(noise(k+5)*4)});
  }
 }
 tiles.sort((a,b)=>a.y-b.y);
 let width=0,height=0,radius=0,cx=0,cy=0,progress=0,front=0,frame=0,last=-Infinity,visible=true;
 function material(){
  const ctx=edge.ctx;
  ctx.clearRect(0,0,width,height);
  front=Math.sqrt(.11**2+(1-.11**2)*progress/100);
  const band=Math.min(1,(100-progress)/12);
  const solid=front-.14*band;
  disc.style.clipPath=progress===100?'none':progress===0?'inset(50%)':'circle('+Math.max(0,solid*50)+'%)';
  if(progress===0||progress===100)return;
  const size=2.13*radius/grid;
  for(const t of tiles){
   const offset=front-t.d-t.offset*band;
   if(offset<0||t.d<solid-.065)continue;
   const y=cy+t.y*radius*.525;
   const alpha=Math.min(1,offset*32,Math.max(0,(t.d-solid+.065)*8))*band;
   block(ctx,t.tone,cx+t.x*radius,y-size*Math.max(0,.4-5*offset),size,alpha);
  }
 }
 function flow(time){
  const ctx=stream.ctx;
  ctx.clearRect(0,0,width,height);
  if(progress===100||reduced.matches||contrast.matches)return;
  // Let the last few blocks dissolve into the rim before the reflection.
  const remaining=Math.min(1,(100-progress)/6);
  const seconds=time/1000*funnelSpeed;
  const travel=seconds*.54,turn=seconds*.28;
  for(const p of drops){
   const u=fraction(p.phase+travel);
   const t=u-p.bend*u*(1-u);
   // Broad, faint mouth, spiralling throat, then flare onto the growing rim.
   const bend=Math.max(0,(t-.65)/.35);
   const landing=bend*bend*(3-2*bend);
   const aperture=(.095+1.33*(1-t)**2)*p.lane;
   const spread=aperture+(front*(.78+.22*p.lane)-aperture)*landing;
   const angle=p.angle+t*1.75+turn;
   const depth=Math.sin(angle);
   const x=cx+Math.cos(angle)*radius*spread;
   const y=cy*t+depth*radius*spread*(.08+.445*landing);
   const scale=Math.min(1,(1-t)*19);
   const size=Math.max(3.6,radius*.063)*p.size*(1+.18*depth)*scale;
   const alpha=Math.min(1,t*8)*(.10+.89*t)*(.88+.12*depth)*remaining;
   if(bend===0){
    ctx.globalAlpha=alpha;
    const height=size*140/48;
    ctx.drawImage(trails[p.tone],x-size/2,y+size/2-height,size,height);
   }else block(ctx,p.tone,x,y,size,alpha);
  }
 }
 function tick(time){
  if(time-last>=streamInterval){
   flow(time);
   last=time;
  }
  frame=requestAnimationFrame(tick);
 }
 function sync(){
  cancelAnimationFrame(frame);frame=0;
  if(!visible||document.hidden||!width||!height)return;
  flow(performance.now());
  if(progress<100&&!reduced.matches&&!contrast.matches)frame=requestAnimationFrame(tick);
 }
 function resize(){
  width=art.clientWidth;height=art.clientHeight;
  if(!width||!height){sync();return}
  // Read the actual carrier only when its bounds change, never for a frame.
  const box=art.getBoundingClientRect(),disk=art.querySelector('.carrier').getBoundingClientRect();
  radius=disk.width*.5*width/box.width;
  cx=width*.5;cy=(disk.top+disk.height*.5-box.top)*height/box.height;
  edge.resize(width,height);stream.resize(width,height);
  material();sync();
 }
 const bounds=new ResizeObserver(resize),watch=new IntersectionObserver(([e])=>{visible=e.isIntersecting;sync()});
 bounds.observe(art);watch.observe(art);
 document.addEventListener('visibilitychange',sync);
 for(const q of [reduced,contrast])q.addEventListener('change',sync);
 resize();
 return {
  update(n){
   if(progress===n)return;
   const wasComplete=progress===100;
   progress=n;
   material();
   if(wasComplete||n===100){
    disc.classList.toggle('downloaded',n===100);
    sync();
   }
  },
  dispose(){
   cancelAnimationFrame(frame);bounds.disconnect();watch.disconnect();
   document.removeEventListener('visibilitychange',sync);
   for(const q of [reduced,contrast])q.removeEventListener('change',sync);
   edge.surface.remove();stream.surface.remove();disc.style.clipPath='';disc.classList.remove('downloaded');
  }
 };
}
let assembly;
function paintDownload(value,phase=''){
 const bar=$('#downloadBar');
 if(!bar||!Number.isFinite(value))return;
 const n=Math.min(99,Math.max(0,Math.floor(value)));
 const status=phase||(value>=100?'Checking the ISO…':value>0?'Downloading ISO':'Getting ready…');
 if($('#downloadStatus').textContent!==status)$('#downloadStatus').textContent=status;
 if(value>=100&&!phase||phase==='Opening your verified ISO'||phase==='Finalising output filename'){
  const stop=$('[data-do=cancel-download]');
  if(stop)stop.disabled=true;
 }
 assembly?.update(Math.min(100,value));
 if(bar.getAttribute('aria-valuenow')===String(n))return;
 bar.setAttribute('aria-valuenow',String(n));
 bar.firstElementChild.style.transform='scaleX('+n/100+')';
 $('#downloadNumber').textContent=n+'%';
}
let languages=[];
function languagePicker(){
 const release=languages[s.downloadLang].release;
 const hint=release?'Builder downloads Windows 11 '+esc(release)+' x64 from Microsoft, checks the files and saves a new ISO. Allow 20 GB of free space while it works.':'Get the x64 ISO from Microsoft. Choose a new filename when the save window opens.';
 show('Download Windows 11','download','<p>'+hint+'</p>'+
  panel(row('globe','Language','',pick('language',languages[s.downloadLang].name,'Language'))),
  cancel()+button('get','Download ISO','arrow-down-to-line','primary'));
}
function downloadProblem(message){
 show('Get Windows from Microsoft','disc-3','<p>'+esc(message)+'</p>'+
  panel(row('globe','Download in your browser','Choose the Windows 11 x64 ISO and your language. When it finishes, return here.',
   button('website','Open Microsoft','arrow-up-right','primary'))+
   row('folder-open','Already downloaded it?','Open your Windows ISO to continue with your settings.',
    button('browse','Open ISO','folder-open'))),
  button('download','Try again','refresh-cw','ghost')+button('link','Use a Microsoft link','download'),true);
}
function linkPicker(error=''){
 show('Use a Microsoft link','download',
  '<p>On Microsoft’s Windows 11 page, choose the x64 ISO and your language. Right-click the 64-bit download button and copy its link.</p>'+
  '<label>Microsoft download link<input id="isoLink" type="url" autocomplete="off" spellcheck="false" maxlength="8192" autofocus></label>'+
  '<p role="alert" id="validation" class="warn">'+esc(error)+'</p>',
  cancel()+button('website','Open Microsoft','arrow-up-right')+button('use-link','Download ISO','download','primary'),true);
}
async function download(){
 show('Windows 11','download',note('Finding available languages from Microsoft…','globe'),cancel());
 const sheet=$('.sheet');
 try{
  const result=await api('languages');
  if(!sheet.isConnected)return;
  const previous=languages[s.downloadLang]?.id;
  languages=result;
  if(!languages.length)throw Error('No languages were returned.');
  s.downloadLang=languages.findIndex(l=>l.id===previous);
  if(s.downloadLang<0)s.downloadLang=Math.max(0,languages.findIndex(l=>l.name.includes('United Kingdom')));
  languagePicker();
 }catch(e){if(sheet.isConnected)downloadProblem(e.message)}
}
async function cancelTransfer(){
 const action=$('[data-do=cancel-download]');
 action.disabled=true;
 try{await api('cancel-download');if(action.isConnected)$('#downloadStatus').textContent='Waiting for cleanup…'}
 catch(e){if(action.isConnected){action.disabled=false;toast(e.message)}}
}
async function doDownload(link=null){
 dismiss(true);
 const lang=link?{name:'Microsoft download'}:languages[s.downloadLang];
 s.view='download';
 document.body.classList.add('downloading');
 $('#rail').inert=true;
 $('#title').textContent='Getting Windows 11';
 $('#page').innerHTML=panel(`<div class="downloadInfo"><div class="between">
  <strong id="downloadStatus" role="status"></strong><strong id="downloadNumber"></strong></div>
  <div class="line" id="downloadBar" role="progressbar" aria-label="ISO download" aria-valuemin="0" aria-valuemax="100"><div></div></div>
  <small>Windows 11 &nbsp; · &nbsp; ${esc(lang.name)} &nbsp; · &nbsp; x64</small></div>`)+
  note('<span id="downloadWait">Connecting to Microsoft…</span>','shield-check');
 $('#actions').innerHTML='<div class="grow"></div>'+button('cancel-download','Cancel download','circle-stop','ghost');
 const area=$('#media .mediaArt');
 if(area){
  stopWave();
  $('.specTop').innerHTML='<span>'+icon('download')+'ISO download</span><span>Microsoft</span>';
  assembly=downloadScene(area);
 }
 paintDownload(0);
 $('#title').focus({preventScroll:true});
 const start=performance.now();
 const info=$('#downloadWait');
 let progress=0,last=start,clock;
 const tick=async()=>{
  try{
   const p=await api('transfer','GET');
   if(!info.isConnected)return;
   if(progress!==p.Bytes){last=performance.now();progress=p.Bytes}
   const phases={'Checking Microsoft’s download':81,'Preparing Windows setup files':85,'Creating the Windows boot image':88,'Saving the Windows ISO':92,'Verifying ISO contents':96,'Finalising output filename':99,'Opening your verified ISO':99};
   if(p.Total>0)paintDownload(p.Phase?(phases[p.Phase]??80*p.Bytes/p.Total):100*p.Bytes/p.Total,p.Phase);
   info.textContent=(p.Total>0?(p.Bytes===p.Total?'Download received. Keep Builder open.':(p.Bytes/1e9).toFixed(2)+' of '+(p.Total/1e9).toFixed(2)+' GB'):'Waiting for Microsoft or your save location…')+
    ' · '+elapsedText(performance.now()-start)+(p.Bytes<p.Total&&performance.now()-last>10000?' · Waiting for data for '+elapsedText(performance.now()-last):'');
  }catch{if(info.isConnected)info.textContent='Waiting for the download service…'}
  if(info.isConnected)clock=setTimeout(tick,700);
 };
 clock=setTimeout(tick,700);
 let result,failure;
 try{result=link?await api('download-link','POST',{},link):await api('download','POST',{'X-Language':lang.id})}catch(e){failure=e}
 finally{
  clearTimeout(clock);assembly?.dispose();assembly=null;
  document.body.classList.remove('downloading');$('#rail').inert=false;
  s.view='edit';render();
 }
 if(failure){if(link)linkPicker(failure.message);else downloadProblem(failure.message);return}
 if(result.cancelled)return;
 if(result.image?.error){isoProblem(false,result.image.error);return}
 loadSource(0,lang.name,result.image,true);refreshRecent();
 toast(result.assembled?'Windows files match Microsoft’s checksum. Your ISO is ready.':result.verified?'ISO matches Microsoft’s SHA-256.':'Download complete. Microsoft did not provide a checksum.');
}
