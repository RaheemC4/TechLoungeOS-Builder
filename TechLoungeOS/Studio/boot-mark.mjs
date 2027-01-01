// Export the exact desktop logo as two layers for the Win32 AlphaBlend renderer.
// Raw premultiplied BGRA lets PE boot without a codec or an extra library.
import {readFileSync,writeFileSync} from 'node:fs';
import {Resvg} from '@resvg/resvg-js';
const source=readFileSync(new URL('Web/mark.svg',import.meta.url),'utf8');
const a=source.indexOf('</defs>')+7,b=source.indexOf('<ellipse');
if(a<=7||b<a)throw Error('Check mark.svg layers before building.');
const layers=[source.slice(0,b)+'</svg>',source.slice(0,a)+source.slice(b)];
const sprites=layers.map(layer=>{
 const pixels=new Resvg(layer,{fitTo:{mode:'width',value:256}}).render().pixels;
 if(pixels.length!==256*256*4)throw Error('Unexpected logo size');
 for(let i=0;i<pixels.length;i+=4){
  const r=pixels[i];pixels[i]=pixels[i+2];pixels[i+2]=r;
 }
 return pixels;
});
writeFileSync(new URL('../PeBackground/Artwork/Builder.bgra',import.meta.url),Buffer.concat(sprites));
