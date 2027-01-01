// Size pages from the actual client area, including OS scaling and font metrics.
function pageApps(move=false){
 const list=$('#results'),pager=$('.appPager');
 if(!list||!pager)return;
 const allItems=[...list.querySelectorAll('.appitem')];
 const room=$('#scroll').getBoundingClientRect().bottom-list.getBoundingClientRect().top-9;
 const style=getComputedStyle(list);
 const columns=style.gridTemplateColumns.split(' ').length;
 const row=Number.parseFloat(style.gridAutoRows)+Number.parseFloat(style.rowGap);
 // Give the last row the footer space if that makes every result visible.
 const fits=Math.ceil(allItems.length/columns)*row<=room;
 const perPage=columns*Math.max(1,Math.floor((room-(fits?0:44))/row));
 const pages=Math.ceil(allItems.length/perPage);
 s.appPage=Math.max(0,Math.min(s.appPage||0,pages-1));
 const first=s.appPage*perPage;
 allItems.forEach((el,i)=>{el.hidden=i<first||i>=first+perPage});
 loadVisibleIcons();
 pager.hidden=pages<=1;
 if(pages>1){
  const prev=button('appPage:'+(s.appPage-1),'Previous','arrow-left','ghost',first?'':'disabled');
  const next=button('appPage:'+(s.appPage+1),'Next'+icon('arrow-right'),'','ghost',s.appPage+1===pages?'disabled':'');
  const contents=prev+'<span role="status">'+(first+1)+'–'+Math.min(first+perPage,allItems.length)+' of '+allItems.length+'</span>'+next;
  if(pager.dataset.value!==contents){pager.innerHTML=contents;pager.dataset.value=contents}
 }
 if(move){animate(list,[{opacity:.65,transform:'translateY(3px)'},{opacity:1,transform:'none'}],155);allItems[first]?.focus({preventScroll:true})}
}
function initWorkspace(){
 const media=$('#media'),area=$('#scroll'),page=$('#page');
 function fit(){
  page.style.zoom='';
  if(s.view!=='edit')return;
  if($('#results'))return pageApps();
  if($('.wall')||pcOpen)return;
  // At fractional DPI text can wrap one line earlier. Measure only on layout changes.
  const room=area.getBoundingClientRect().bottom-page.getBoundingClientRect().top-5;
  if(room<80)return;
  let ratio=1;
  for(let pass=0;pass<2;pass++){
   const height=page.getBoundingClientRect().height;
   if(height<=room)return;
   ratio*=room/height;
   page.style.zoom=String(Math.max(.81,Math.floor(ratio*100)/100));
  }
 }
 let layout=0;
 function scheduleFit(){
  if(layout)return;
  layout=requestAnimationFrame(()=>{layout=0;fit()});
 }
 const observer=new ResizeObserver(scheduleFit);
 observer.observe(area);
 new MutationObserver(records=>{
  if(records.some(x=>x.target===page||x.target.id==='results'||x.target.id==='recentSlot'))scheduleFit();
 }).observe(page,{childList:true,subtree:true});
 document.fonts.ready.then(scheduleFit);
 function speed(){
  const busy=media.classList.contains('working')||modal.matches('[open][data-locked]')||!!$('#modal #status');
  if(media.classList.contains('processing')!==busy)media.classList.toggle('processing',busy);
  for(const effect of media.getAnimations({subtree:true})){
   if(['rotate','turn','lift','glide','shine'].includes(effect.animationName)){
    const rate=busy&&!media.classList.contains('scanning')?3.5:1;
    if(effect.playbackRate!==rate)effect.updatePlaybackRate(rate);
   }
  }
 }
 const observeMotion=new MutationObserver(speed);
 observeMotion.observe(media,{attributes:true,attributeFilter:['class'],childList:true});
 observeMotion.observe(modal,{attributes:true,attributeFilter:['data-locked','open'],childList:true});
 speed();
}

// One pool moves in either direction. Reversing a choice turns the active
// blocks around in place and a flurry of clicks never queues delayed animations.
let previousDisc,discFrame=0,wave;
const capacity=modest?42:108,updateCapacity=modest?144:320;
const particles=Array.from({length:updateCapacity},(_,i)=>({
 path:noise(i),height:noise(i+12),offset:noise(i+50),tone:i%4,pos:0,active:false
}));
function stopWave(){
 if(!wave)return;
 cancelAnimationFrame(wave.frame);
 wave.surface.remove();wave=null;
 for(const part of particles)part.active=false;
}
function playWave(carrier,outbound,changes,total,update){
 if(!wave||wave.surface.parentNode!==carrier||wave.update!==update){
  stopWave();
  const layer=blockLayer(carrier,'wave');
  const size=carrier.clientWidth;
  if(!size){layer.surface.remove();return}
  layer.resize(size*1.8,size);
  const limit=update?updateCapacity:capacity;
  wave={...layer,size,update,limit,last:performance.now(),frame:requestAnimationFrame(drawWave)};
 }
 wave.outbound=outbound;
 // A build update streams for longer. Undo reuses the same paths in reverse.
 const count=update?updateCapacity:Math.min(capacity,Math.round((17+7*changes+Math.min(14,total))*(modest?.5:1)));
 let added=0;
 for(let i=0;i<wave.limit&&added<count;i++){
  const part=particles[i];
  if(part.active)continue;
  part.active=true;
  const start=update?-(i+part.offset)/updateCapacity:-part.offset*.46;
  part.pos=outbound?start:1-start;
  added++;
 }
}
function drawWave(time){
 const {ctx,size,last,outbound,surface,update}=wave;
 if(!surface.isConnected||document.hidden||reduced.matches||contrast.matches||s.view!=='edit'||$('#media').classList.contains('away')){
  stopWave();return;
 }
 wave.frame=requestAnimationFrame(drawWave);
 if(time-last<(update?streamInterval:modest?32:16))return;
 const delta=(time-last)/(update?1010:680);
 wave.last=time;
 ctx.clearRect(0,0,1.8*size,size);
 let alive=false;
 for(let i=0;i<wave.limit;i++){
  const p=particles[i];
  if(!p.active)continue;
  p.pos+=(outbound?delta:-delta)*(1+p.offset*(update ? .16 : .46));
  if(outbound?p.pos>=1:p.pos<=0){p.active=false;continue}
  alive=true;
  if(p.pos<0||p.pos>1)continue;
  const u=update?p.pos+.4*p.pos*(1-p.pos)*(2*p.pos-1):p.pos;
  const angle=tau*p.path+u*1.7;
  const reach=(.13+.26*p.height)*(1-u);
  const x=.9+.88*u+reach*Math.cos(angle);
  // Keep the wider stream below the source details on short cards.
  const arc=update ? .08*Math.sin(Math.PI*u)-u*(.08+(p.height-.5)*.59)
                   : .16*Math.sin(Math.PI*u)-u*(p.height-.51)*.67;
  const y=.48+reach*.49*Math.sin(angle)-arc;
  const alpha=Math.min(1,u*8,(1-u)*6);
  const width=update ? .023+p.offset*.022 : .031+p.height*.025;
  block(ctx,p.tone,x*size,y*size,size*width*(.6+.4*alpha),alpha);
 }
 if(!alive)stopWave();
}
function updateDisc(card){
 const current={carrier:card.querySelector('.carrier'),source:s.source||s.file,id:s.discId,
  settings:[s.added.size,s.removed.size,+s.updates,s.edition,s.wall,s.design,s.tone,s.region,s.keys,s.disk+1,s.mode,s.output,s.folder?.Path,s.customName,s.usb]};
 if(!previousDisc||previousDisc.carrier!==current.carrier||s.view!=='edit'){
  stopWave();previousDisc=current;return;
 }
 // Always compare the newest choices to the last displayed frame.
 cancelAnimationFrame(discFrame);
 discFrame=requestAnimationFrame(()=>{
  const old=previousDisc;
  if(!current.carrier?.isConnected||s.view!=='edit'||current.carrier!==old.carrier)return;
  previousDisc=current;
  if(document.hidden||reduced.matches||contrast.matches||card.classList.contains('away'))return;
  const loading=old.source!==current.source||old.id!==current.id;
  const changed=current.settings.findIndex((x,i)=>x!==old.settings[i]);
  if(!loading&&changed===-1)return;
  // Only apps, omitted components and updates can remove content. Preset 0 is a selection too.
  const outbound=changed===0?current.settings[0]<old.settings[0]:
   changed===1?current.settings[1]>old.settings[1]:changed===2&&s.checked&&!s.updates;
  const changes=current.settings.reduce((sum,v,i)=>sum+(i<2?Math.abs(v-old.settings[i]):Number(v!==old.settings[i])),0);
  discMotion(current.carrier,loading?s.discOrigin||'swap':outbound?'undo':'apply',changes,changed===2&&s.checked);
 });
}
function discMotion(carrier,kind,changes,update){
 const swap=kind==='swap',reverse=kind==='undo';
 const disc=carrier.querySelector('.record'),light=carrier.querySelector('.discLight');
 for(const a of light.getAnimations())a.cancel();
 if(swap||kind==='download'){
  stopWave();
  for(const a of disc.getAnimations())if(a.id==='source')a.cancel();
  if(swap)disc.animate([
   {opacity:1,transform:'translate(-50%,-50%) scaleY(.525) rotate(-7deg)'},
   {opacity:0,offset:.34,transform:'translate(-112%,-71%) scaleY(.525) rotate(-55deg)'},
   {opacity:0,offset:.35,transform:'translate(12%,-68%) scaleY(.525) rotate(55deg)'},
   {opacity:1,transform:'translate(-50%,-50%) scaleY(.525) rotate(-7deg)'}
  ],{id:'source',duration:700,easing:'cubic-bezier(.3,0,.18,1)'});
 }else playWave(carrier,reverse,changes,s.added.size+s.removed.size,update);
 const peak=changes>1?1.3:1.15;
 const pulse=[{opacity:0,transform:'scale(.18)'},{opacity:1,offset:.4},{opacity:0,transform:'scale('+peak+')'}];
 const delay=swap?305:reverse||kind==='download'?0:update?680:260;
 light.animate(reverse?pulse.reverse():pulse,{duration:update?1120:585,delay});
}
