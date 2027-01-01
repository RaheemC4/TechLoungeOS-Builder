// Navigate between editor pages only. Never run the primary action on Finish.
let previousPages=[],nextPages=[],resumeTool=null;
function resetNavigation(){
 previousPages=[];nextPages=[];resumeTool=null;
}
function trackStep(step,fromHistory){
 if(fromHistory||step===s.step)return;
 previousPages.push(s.step);
 if(previousPages.length>40)previousPages.shift();
 nextPages=[];resumeTool=null;
}
function navigateSide(forward){
 if(choosingIso)return;
 if(modal.open){
  if(!forward&&!modal.hasAttribute('data-locked'))dismiss();
  return;
 }
 if(s.view!=='edit')return;
 if(pcOpen){
  if(!forward&&!pcBusy){
   leavePc();resumeTool='pc';
  }
  return;
 }
 if(s.direct){
  if(!forward&&prevSource){
   resumeTool=s;s=prevSource;prevSource=null;render(-1);
  }
  return;
 }
 if(forward&&resumeTool){
  const target=resumeTool;resumeTool=null;
  if(target==='pc')pcAction('pc');
  else{prevSource=s;s=target;render(1)}
  return;
 }
 if(s.file<0)return;
 const from=forward?nextPages:previousPages,to=forward?previousPages:nextPages;
 const step=from.at(-1)??s.step+(forward?1:-1);
 if(step<0||step>=steps.length)return;
 if(step===4&&s.wall===1&&!s.custom){go(4);return}
 from.pop();to.push(s.step);
 if(to.length>40)to.shift();
 resumeTool=null;
 go(step,true);
}
function initNavigation(){
 for(const type of ['mousedown','mouseup','auxclick'])window.addEventListener(type,event=>{
  if(event.button!==3&&event.button!==4)return;
  event.preventDefault();
  if(type==='mouseup')navigateSide(event.button===4);
 },true);
 window.addEventListener('keydown',event=>{
  const back=event.key==='BrowserBack'||(event.altKey&&event.key==='ArrowLeft');
  const forward=event.key==='BrowserForward'||(event.altKey&&event.key==='ArrowRight');
  if(!(back||forward)||event.ctrlKey||event.metaKey)return;
  event.preventDefault();
  if(!event.repeat)navigateSide(forward);
 });
}
