let initialFolder=null;
const saveFolder=()=>s.folder||initialFolder;
const outputFile=()=>saveFolder()?.Path.replace(/\\?$/,'\\')+s.output;
async function folderRequest(action,headers={},signal){
 const res=await fetch(action,{method:action==='save-folder'?'GET':'POST',headers:{...isoHeaders,...headers},cache:'no-store',credentials:'omit',signal});
 if(!res.ok)throw Error();
 return res.json();
}
async function initFolder(){
 if(!nativeIso)return;
 try{initialFolder=await folderRequest('save-folder')}catch{return}
 if(!pcOpen&&s.view==='edit'&&s.step===4&&!s.direct&&s.mode!==0&&!modal.open)render();
}
function outputRow(){
 const path=saveFolder()?outputFile():'Choose a folder for '+s.output;
 const actions=button('path','Rename','','ghost')+button('choose-folder','Change folder','folder-open');
 return '<div class="destination">'+row('file-text','Save ISO to',esc(path),'<div class="tools">'+actions+'</div>')+'</div>';
}
let folderPicker;
function cancelFolder(){
 const request=folderPicker;
 if(!request)return;
 folderPicker=null;
 request.controller.abort();
 // A delayed cancel must never close a newer picker.
 folderRequest('cancel-folder',request.headers).catch(()=>{});
}
async function chooseFolder(){
 if(folderPicker)return;
 const request={headers:{'X-Builder-Picker':crypto.randomUUID()},controller:new AbortController()};
 folderPicker=request;
 show('Choose a folder','folder-open','<p>Select the folder in File Explorer.</p>',cancel());
 try{
  const next=await folderRequest('choose-folder',request.headers,request.controller.signal);
  if(folderPicker!==request)return;
  if(next.busy)toast('A folder picker is already open. Finish or cancel it first.');
  else if(next.Path)s.folder=next;
 }catch{
  if(folderPicker===request)toast('Couldn’t open the folder picker. Try Change folder again.');
 }finally{
  if(folderPicker===request){folderPicker=null;dismiss(true);render()}
 }
}
async function showOutput(){
 const folder=saveFolder();
 if(!folder)return;
 try{
  await folderRequest('show-folder',{'X-Builder-Folder':folder.Id});

 }catch{toast('Couldn’t open the folder. Check the path shown here.')}
}
