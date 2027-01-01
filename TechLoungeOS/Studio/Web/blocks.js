// Small, reusable isometric sprites. One bounded drawing surface per moving stream.
const modest=navigator.hardwareConcurrency<=4||navigator.deviceMemory<=4;
// Gate on whole display refreshes. At 60, 120 and 240 Hz this draws at
// 60 fps (30 on smaller machines), and at 144 Hz it draws at 72 fps.
const streamInterval=modest?32:13;
const tau=Math.PI*2;
const fraction=x=>x-Math.floor(x);
function noise(i){
 return fraction(Math.sin(i*127.1+311.7)*43758.5453);
}
function blockSprite(top,left,right,edge){
 const image=document.createElement('canvas');
 image.width=image.height=48;
 const pen=image.getContext('2d');
 pen.lineWidth=1.9;pen.lineJoin='round';pen.strokeStyle=edge;
 function face(colour,points){
  pen.beginPath();
  for(const [x,y] of points)pen.lineTo(x,y);
  pen.closePath();pen.fillStyle=colour;pen.fill();pen.stroke();
 }
 face(left,[[2,13],[24,24],[24,46],[2,35]]);
 face(right,[[46,13],[24,24],[24,46],[46,35]]);
 face(top,[[2,13],[24,2],[46,13],[24,24]]);
 return image;
}
const cubes=[
 blockSprite('#ad89fb','#7d53cf','#4e3296','#d3baff'),
 blockSprite('#e3caff','#af88fa','#8562df','#f6e6ff'),
 blockSprite('#cfadff','#a26edd','#7048b6','#efd9ff'),
 blockSprite('#d3c7ff','#9885ef','#6759be','#e6ddff')
];
function block(ctx,tone,x,y,size,opacity){
 ctx.globalAlpha=opacity;
 ctx.drawImage(cubes[tone],x-size/2,y-size/2,size,size);
}
function blockLayer(art,cls){
 const surface=document.createElement('canvas');
 surface.className=cls;
 art.append(surface);
 const ctx=surface.getContext('2d');
 function resize(width,height){
  const density=Math.min(devicePixelRatio,modest?1.25:2,(modest?460:860)/Math.max(width,height,1));
  surface.width=Math.max(1,Math.round(width*density));
  surface.height=Math.max(1,Math.round(height*density));
  ctx.setTransform(surface.width/width,0,0,surface.height/height,0,0);
 }
 return {surface,ctx,resize};
}
