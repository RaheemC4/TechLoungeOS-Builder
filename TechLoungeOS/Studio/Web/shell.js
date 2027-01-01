function shell(){
 $('#rail').innerHTML=`<div class="topline"><div class="brand"><img src="${mark}" alt=""><span>TechLoungeOS <em>Builder</em></span></div>
 <div class="grow"></div>${button('direct','<span>Create USB from ISO<small>Use a finished ISO as it is</small></span>','usb','launchChoice usbLaunch','aria-label="Create USB from ISO" title="Create a bootable USB without editing Windows"')}${button('pc','<span>Upgrade this PC<small>Check for Windows updates</small></span>','monitor-up','launchChoice pcLaunch','aria-label="Upgrade this PC" title="Check Windows on this PC without changing your ISO"')}<div class="sep"></div>${square('help','circle-help','Builder help')}</div>
 <nav id="steps" aria-label="Build steps"><div id="path"><div id="cursor"></div></div>${steps.map((name,i)=>button('step:'+i,`<span class="milestone">${icon(symbols[i])}</span><span class="stepLabel" data-short="${['Image','Built-in','Add apps','Personalise','Finish'][i]}">${name}</span>`)).join('')}</nav>`;
}
function cursor(){
 const nav=$('#steps');
 nav.hidden=s.direct;
 $('#rail [data-do=direct]').hidden=s.direct||s.file<0;
 const items=all('#steps button');
 items.forEach((b,i)=>b.disabled=i>0&&s.file<0);
 if(nav.dataset.index===String(s.step))return;
 $('#steps').dataset.index=String(s.step);
 items.forEach((b,i)=>{
  b.removeAttribute('aria-current');b.classList.toggle('visited',i<s.step);
  if(i===s.step)b.setAttribute('aria-current','step');
  b.firstElementChild.innerHTML=icon(i<s.step?'check':symbols[i]);
 });
 $('#cursor').style.transform=`scaleX(${s.step/4})`;
}
function artwork(){
 return `<div class="mediaArt" aria-hidden="true">${art}<div class="carrier"><div class="record"><div class="discLight"></div><div class="cd depth"></div><div class="cd top"><div class="prism"></div><div class="hub"></div></div><div class="discScan"><span><i></i></span></div></div></div></div>`
}
function mediaCard(){
 if(pcOpen||s.view==='download')return;
 const loaded=s.file>=0,raw=s.direct,active=s.view!=='edit',ready=s.view==='done';
 const names=raw?'Existing ISO':loaded?heading():'Windows 11';
 const release=loaded&&!raw?selectedRelease():null;
 const subtitle=raw?esc(sourceName()):!loaded?'64-bit Windows setup':s.updates&&s.checked?
  esc(release.current.name)+' → '+esc(release.target.name)+' &nbsp; · &nbsp; Build '+esc(release.target.build):
  esc(release.current.name)+' &nbsp; · &nbsp; x64 &nbsp; · &nbsp; '+esc(sourceSummary());
 const detail=(i,t,v)=>`<div class="spec">${icon(i)}${t}<strong>${v}</strong></div>`;
 const badge=ready?'Verified':s.view==='run'?'Building':s.view==='stopped'?'Stopped':loaded?'ISO selected':'No ISO selected';
 const output=raw||active||s.step===4||s.mode!==0||s.drive?modes[s.mode]:'Choose at Finish';
 const info=detail('boxes','Apps & features',raw?'As supplied':s.removed.size?s.removed.size+' left out':'Keep all')+
  detail('layout-grid','Optional apps',raw?'As supplied':s.added.size?s.added.size+' selected':'None')+
  detail('wallpaper','Wallpaper',raw?'As supplied':wallName())+detail('usb','Output',output);
 const size=loaded?'Source · '+sourceGb()+' GB':'';
 const card=$('#media');
 if(!card.firstElementChild)card.innerHTML=`<div class="sleeve"><div class="gridlines"></div><div class="specTop"></div>${artwork()}<div id="identity"></div></div><div id="specs"></div>`;
 const item=$('.specTop');
 item.innerHTML=`<span>${icon(ready||loaded&&!active?'circle-check':active?'activity':'disc-3')}${badge}</span><span>${size}</span>`;
 const was=$('#identity').textContent;
 $('#identity').innerHTML=`<h2>${esc(names)}</h2><p>${subtitle}</p>`;
 if(was!==$('#identity').textContent)animate($('#identity'),[{opacity:.2,transform:'translateY(6px)'},{opacity:1,transform:'none'}]);
 const previous=all('.spec strong').map(el=>el.textContent);
 $('#specs').innerHTML=info;
 all('.spec strong').forEach((el,i)=>{if(previous[i]!==el.textContent)animate(el,[{opacity:0,transform:'translateY(5px)'},{opacity:1,transform:'none'}])});
 card.classList.remove('edit','run','done','stopped');card.classList.add(s.view);
 card.dataset.step=String(s.direct?4:s.step);
 card.classList.toggle('working',!!(s.checking||s.loadingPicture||s.view==='run'));
 card.classList.toggle('scanning',!!s.checking);
 updateDisc(card);
}
function imagePage(){
 const loaded=s.file>=0;
 const source=`<div class="file"><div class="row">${glyph('disc-3')}${label(loaded?esc(sourceName()):'Build your own Windows setup',loaded?'Windows disc image · '+sourceGb()+' GB':'Choose apps and a wallpaper, then save an ISO or create a setup USB.') }${loaded?square('details','info','Image details'):''}</div><div class="tools">${button('browse',loaded?'Change ISO':'Choose ISO to customise','folder-open',loaded||recentIso?.state==='ready'?'':'primary')}${button('download','Download Windows 11','download','ghost')}</div></div>`;
 return '<p class="intro">'+(loaded?'Choose a Windows edition and check for optional updates.':'An ISO is a file that contains Windows Setup. Choose how you want to use it.')+'</p><div id="recentSlot">'+recentPanel()+'</div>'+group(loaded?'Source ISO':'Customise Windows',panel(source))+
 (loaded?group('Windows edition',pick('edition',heading(),'Windows edition')+(imageEditions().length>1?'<small class="editionHelp">Choose the edition that matches your Windows licence.</small>':''))+
 releasePanel():
 group('Already have a finished ISO?',panel(row('usb','Create a bootable USB','Use a finished ISO to install Windows from a USB drive.',button('direct','Choose ISO for USB','hard-drive-download')))));
}
function hero(eyebrow,title,desc,tools,badge='circle-check'){
 return `<div class="hero">${buildArt}<div class="heroText"><div class="eyebrow">${icon(badge)}${eyebrow}</div><h2>${title}</h2><p>${desc}</p></div></div>`;
}
function footer(){
 const last=s.step===4, needsPicture=s.step===3&&s.wall===1&&!s.custom;
 const next=last?(s.mode===1?'Review ISO':!s.drive?'Choose USB drive':s.mode===2?'Review USB and ISO':'Review USB'):'Continue';
 const disabled=s.file<0||needsPicture;
 $('#actions').innerHTML=(s.file>=0&&!s.direct?button('reset','Start over','rotate-ccw','ghost','title="Start over"'):'')+'<div class="grow"></div>'+
 (s.step?button('back',s.direct?'Back to Builder':'Back','arrow-left','ghost'):'')+
 (s.reviewing&&!last?button('finish-edit','Return to Finish','check','primary',disabled?'disabled':''):
 button(last?'start':'next',next+icon('arrow-right'),'','primary',disabled?'disabled':''));
}
