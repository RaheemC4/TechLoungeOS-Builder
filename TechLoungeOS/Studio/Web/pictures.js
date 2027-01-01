const original=()=>s.isoPicture;
const previewWall=()=>s.wall===1?s.custom:s.wall===2?original():wallpaper();
const imageField=()=>s.wall===1?`<div class="photoPick">${button('picture',s.custom?'Change picture':'Choose picture', 'file-image','primary')}<small>${esc(s.customName||'PNG, JPEG or BMP · Up to 32 MB')}</small></div>`:'';
async function choosePicture(){
 const state=s;
 try{
  const image=await api('picture');
  if(image.cancelled||s!==state)return;
  s.custom=image.url;s.customName=image.name;s.pictureId=image.id;
  render();animate($('.wall img'),[{opacity:0},{opacity:1}],290);
 }catch(e){toast(e.message)}
}
