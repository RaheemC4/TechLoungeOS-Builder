import {readFileSync as bytes,writeFileSync,readdirSync,mkdirSync} from 'node:fs';
const read=p=>bytes(p,'utf8'), asset=(path,type)=>'data:'+type+';base64,'+bytes(path).toString('base64');
const lucide='node_modules/lucide-static/', dir='Web/assets/';
const icons=`disc-3 hard-drive panels-top-left layers app-window layout-grid wallpaper paintbrush settings-2
  usb download arrow-right arrow-left arrows-up-from-line chevron-down chevron-right circle-check check x plus minus
  refresh-cw history shield-check shield-alert file-check-2 file-image file-text circle-help info
  folder-open folder search monitor cog circle-alert triangle-alert sparkles gamepad-2 globe keyboard languages
  image monitor-up monitor-down monitor-check monitor-cog package package-check boxes list-checks arrow-up-right trash-2
  lock-keyhole lock-keyhole-open rotate-ccw arrow-down-to-line mouse-pointer-2 menu wrench user-round user-round-cog
  list-filter terminal square-terminal settings play power timer clock-3 circle-stop sliders-horizontal activity
  circle-dot circle-dashed cloud-sun newspaper life-buoy lightbulb spade users message-square smartphone
  clapperboard printer folder-sync check-check file-down shield ellipsis laptop computer save 
  arrow-up-down laptop-minimal panel-left chevrons-up-down arrow-down-right scan-line archive disc album copy eye
  hard-drive-download bell headphones gauge radio tower-control monitor-play swatch-book square-check-big`.split(/\s+/);
const pictos=[...new Set(icons)].map(name=>{
 const svg=read(lucide+'icons/'+name+'.svg');
 return `<symbol id="i-${name}" viewBox="0 0 24 24">${svg.slice(svg.indexOf('>',svg.indexOf('<svg'))+1,svg.indexOf('</svg>'))}</symbol>`;
}).join('');
const pictures=JSON.parse(read(dir+'apps/catalog.json'));
for(const sub of ['apps','wallpapers'])for (const name of readdirSync(dir+sub).filter(n=>n.endsWith('.png')))pictures[name.slice(0,-4)]=asset(dir+sub+'/'+name,'image/png');
const mark=asset('Web/mark.svg','image/svg+xml'),favicon=asset('../Builder/Assets/TechLoungeOS-Builder-v3.ico','image/x-icon');
const fonts=[['Sora',600,'Sora-SemiBold'],['Manrope',400,'manrope-regular'],['Manrope',600,'manrope-semibold']]
.map(([font,w,name])=>`@font-face{font-family:${font};font-weight:${w};src:url("${asset(dir+'fonts/'+name+'.ttf','font/ttf')}") format('truetype')}`).join('\n');
const art=read('Web/stack.svg'),buildArt=read('Web/building.svg');
const notices=['fonts/Sora.txt','fonts/Manrope.txt','apps/THIRD-PARTY-NOTICES.txt'].map(f=>read(dir+f)).join('\n')+read(lucide+'LICENSE');
const styles=['style','upgrade','build-page','download','photos','versions','guidance','workspace','media'];
const scripts=['blocks','download','iso','save','versions','app','app-search','recent','navigation','pictures','shell','dialogs','progress','workspace','upgrade','live'];
const packageIndex=JSON.parse(read('Web/packages.json')).map(([id,name])=>[id,name]);
const data=Object.entries({art,buildArt,images:pictures,mark,packageIndex})
 .map(([name,value])=>'const '+name+'='+JSON.stringify(value).replaceAll('<','\\u003c')+';').join('\n');
const html=read('Web/index.html').replace('{{FAVICON}}',favicon).replace('{{ICONS}}',pictos)
 .replace('{{CSS}}',()=>fonts+'\n'+styles.map(n=>read('Web/'+n+'.css')).join('\n'))
 .replace('{{CODE}}',()=>"'use strict';\n"+data+'\n'+scripts.map(n=>read('Web/'+n+'.js')).join('\n')+'\ninit();');
if(!process.argv[2])mkdirSync('obj',{recursive:true});
writeFileSync(process.argv[2]||'obj/Builder.html',html+'\n<!--'+notices.replaceAll('--','- -')+'-->\n');

