'use strict';
const $=id=>document.getElementById(id);
const invoke=(command,args={})=>window.__TAURI__.core.invoke(command,args);
const svgPaths={
 heart:'M12 21 3.5 12.5C-2 6.5 6 0 12 6.6 18 0 26 6.5 20.5 12.5Z',
 menu:'M3 5h18M3 12h18M3 19h18', sliders:'M3 6h5m4 0h9M3 18h10m4 0h4M8 4v4h4V4ZM13 16v4h4v-4Z',
 spark:'M9 4 11.5 11 18 13.5 11.5 16 9 23 6.5 16 0 13.5 6.5 11ZM19 1l1.2 3.8L24 6l-3.8 1.2L19 11l-1.2-3.8L14 6l3.8-1.2Z',
 download:'M12 2v13m-5-5 5 5 5-5M3 15v5h18v-5',
 close:'M5 5l14 14M5 19 19 5',plus:'M12 3v18M3 12h18',grid:'M3 3h7v7H3ZM14 3h7v7h-7ZM3 14h7v7H3ZM14 14h7v7h-7Z',
 back:'M15 5 8 12l7 7',next:'m9 5 7 7-7 7',more:'M4 12h.2m7.7 0h.2m7.7 0h.2',
 edit:'M4 15 16 3l5 5L9 20l-6 1ZM13 6l5 5',check:'m4 12 5 5L20 6',eye:'M2 12Q12 -3 22 12 12 27 2 12ZM9 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0',
 undo:'M4 4v7h7M5 10C13 -2 26 11 17 19q-4 3-9 1',redo:'M20 4v7h-7M19 10C11 -2-2 11 7 19q4 3 9 1',
 clock:'M12 7v5l3 2M2 12a10 10 0 1020 0 10 10 0 10-20 0',
 palette:'M21 11c0 6-8 0-8 7 0 6-11 2-11-6a9.5 9.5 0 0 1 19-1ZM7 12h.5M10 7h.5M15 7h.5',
 info:'M12 10v7M12 6v.5M2 12a10 10 0 1020 0 10 10 0 10-20 0',
 archive:'M3 4h18v4H3ZM5 8v12h14V8M10 12h4',
 trash:'M3 6h18M8 6V3h8v3M5 6l1 15h12l1-15M10 10v7M14 10v7',
 cup:'M4 9h13v4a6 6 0 0 1-6 6h-1a6 6 0 0 1-6-6ZM17 10.5h1.5a2.5 2.5 0 0 1 0 5H16.5M8.5 2.5v3.5M12.5 2.5v3.5'
};
function icon(name){
 const s=document.createElementNS('http://www.w3.org/2000/svg','svg');
 s.setAttribute('viewBox','0 0 24 24');s.setAttribute('aria-hidden','true');
 const p=document.createElementNS(s.namespaceURI,'path');p.setAttribute('d',svgPaths[name]);s.append(p);
 if(name==='more')p.setAttribute('stroke-width','4');
 if(name==='spark')p.setAttribute('fill','currentColor');
 return s;
}
function el(tag,cls='',text=''){const e=document.createElement(tag);e.className=cls;e.textContent=text;return e}
// Los textos van en <span>: dos textos sueltos seguidos se funden en un solo hueco del flex y quedan pegados.
function row(...children){const e=el('div','row');e.append(...children.map(c=>typeof c==='string'?el('span','',c):c));return e}
function button(text,action,cls='',symbol=''){
 const b=el('button',cls,text);if(symbol)b.prepend(icon(symbol));b.onclick=action;return b;
}
function mini(key,fn,symbol=key){const b=button('',fn,'mini',symbol);b.title=t(key);b.setAttribute('aria-label',b.title);return b}
// Nombres para mostrar y créditos de los modelos (iguales en todos los idiomas).
const modelNames={'nomos8ksc-4x':'Nomos8kSC','realesrgan-4x':'Real-ESRGAN','digital-art-4x':'Digital Art','upscayl-lite-4x':'Upscayl Lite'};
const modelCredits={'nomos8ksc-4x':'Helaman · CC BY 4.0','realesrgan-4x':'Real-ESRGAN · BSD-3','digital-art-4x':'Real-ESRGAN · BSD-3','upscayl-lite-4x':'Real-ESRGAN · BSD-3'};
const modelName=m=>modelNames[m]??m;
// Ventanita con lo que hace cada modelo; elegir uno ahí también lo selecciona.
function modelPop(){
 const pop=$('modelPop'),list=models.map(m=>{
  const b=el('button');b.setAttribute('aria-current',m===state.model);
  b.append(el('b','',modelName(m)),el('span','',t('desc_'+m)),el('small','',modelCredits[m]??''));
  b.onclick=()=>{state.model=$('model').value=m;save();pop.hidePopover()};return b;
 });
 pop.replaceChildren(el('h3','',t('modelInfo')),...(list.length?list:[el('p','',t('noAI'))]));
 const r=$('modelInfo').getBoundingClientRect(),w=Math.min(340,innerWidth-24);
 pop.style.top=r.bottom+8+'px';pop.style.left=Math.max(12,Math.min(r.right-w,innerWidth-w-12))+'px';
}
const languageNames=[['es','Español'],['en','English'],['pt','Português (Brasil)'],['de','Deutsch'],['ru','Русский'],['zh','简体中文'],['hi','हिन्दी']];
function select(options,value,onchange){
 const s=el('select');for(const [id,label] of options)s.add(new Option(label,id));
 s.value=value;s.onchange=()=>onchange(s.value);return s;
}
const themes={
 paper:['#f3eee6','#3f5e50','#6c8c78','#ffffff','#2a2b28'],
 amber:['#201913','#ff7016','#ffb31c','#301300','#fff0dc'],
 cherry:['#28141f','#e72c52','#ff718b','#220b13','#ffe8ed'],
 neon:['#141229','#db40ff','#29e7f2','#140b2a','#f4f0ff'],
 jade:['#0e231f','#1bcca1','#e8c768','#10291c','#eeffef'],
 aurora:['#0b1f2d','#0fead4','#4596ff','#091d31','#edffff'],
 dark:['#1c2027','#71a9ff','#79d8ff','#0d2134','#f4f6ff'],
 light:['#f2f5fa','#2764cb','#1d53bb','#fff','#192841'],
 rose:['#fcecf1','#bd2659','#d23667','#fff','#371526'],
 coffee:['#f1e4d3','#734530','#93502e','#fff','#35241c']
};
let state,screens,files,models,version,storage,installLang,selected=0,editing=false,filter='all',busy=false,isStore=false;
let updatePending=false,updateChecking=false,toastTimer,saveTimer,revision=0,painting=false,timer,queued=false,config={};
let undo=[],redo=[];
const metadata=new Map(), thumbs=new Map();
const t=k=>translations[state?.lang||'es'][k]||k;
const label=i=>screens.length===2?t(i?'right':'left'):t('display')+' '+(i+1);
const target=()=>state.span?-1:selected;
const dest=(i=target())=>i<0?'span':screens[i].id;
const photo=(i=target())=>state.photos[dest(i)]||files[0]||'';
const key=(i=target())=>JSON.stringify([dest(i),photo(i)]);
const baseEdit=()=>({fit:0,x:0,y:0,zoom:0,brightness:0,contrast:0,saturation:0,warmth:0});
const edit=(i=target())=>state.edits[key(i)]??=baseEdit();
const cal=i=>state.cal[screens[i].id];
// En Extendido, cada pantalla puede llevar un ajuste de color propio que se suma al común («tono»).
let part=-1;
const baseTone=()=>({brightness:0,contrast:0,saturation:0,warmth:0});
const toneKey=(n,f=photo(-1))=>JSON.stringify(['span@'+screens[n].id,f]);
const tone=n=>state.edits[toneKey(n)]??=baseTone();
const job=(i=target())=>({file:photo(i),target:i,gap:state.gap,calibration:screens.map((_,n)=>cal(n)),edit:{...edit(i)},tones:i<0?screens.map((_,n)=>({...baseTone(),...state.edits[toneKey(n)]})):[]});
// Los ajustes viven en ajustes.json junto al ejecutable; se agrupan las escrituras seguidas.
const flushSave=()=>{clearTimeout(saveTimer);saveTimer=null;return invoke('save_settings',{text:JSON.stringify(state)}).catch(error)};
const save=()=>{clearTimeout(saveTimer);saveTimer=setTimeout(flushSave,300)};
// Rust la llama al cerrar la ventana: guarda lo que esperaba los 300 ms y recién entonces sale.
// Sale cuando se guardó lo pendiente, o a los 3 s si el guardado no responde.
async function closing(){invoke('minimize').catch(()=>{});setTimeout(()=>invoke('quit'),3000);if(saveTimer)await flushSave();invoke('quit')}
// Botón X de la ventana: salir o seguir en la bandeja (allí la rotación sigue cambiando los fondos).
function askClose(){
 dialog(t('closeAsk'),el('p','',t('closeHint')),button(t('tray'),()=>{$('modal').close();invoke('minimize').catch(error)},'','eye'),button(t('exit'),closing,'quiet'));
}
const baseRotation=()=>({on:false,mode:'interval',dest:'',day:'',night:'',dayAt:'07:00',nightAt:'19:00',last:'',at:0,slot:''});
function message(text){$('toast').textContent=text;$('toast').hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,3900)}
function error(e){console.error(e);if($('modal').open){const p=el('p','warning',String(e));$('content').append(p)}else message(String(e))}
window.addEventListener('unhandledrejection',e=>error(e.reason));
function theme(){
 const [bg,a,b,ink,txt]=themes[state.theme];
 const light=['paper','light','rose','coffee'].includes(state.theme);
 for(const [k,v] of Object.entries({bg,a,b,ink,txt}))document.documentElement.style.setProperty('--'+k,v);
 document.documentElement.style.colorScheme=light?'light':'dark';document.documentElement.dataset.mode=light?'light':'dark';
 // La escena es la foto de Papel; los demás temas la tiñen con su color.
 $('scene').style.setProperty('--tint',state.theme==='paper'?0:light?.2:.32);
}
function language(){
 document.documentElement.lang=state.lang;
 for(const b of document.querySelectorAll('[data-t]'))b.textContent=t(b.dataset.t);
 for(const b of document.querySelectorAll('[data-icon]')){
   if(!b.dataset.t){b.replaceChildren();b.title=t(b.id);b.setAttribute('aria-label',b.title)}
   b.prepend(icon(b.dataset.icon));
 }
 $('model').title=t('models');$('model').setAttribute('aria-label',t('models'));
 $('model').replaceChildren(...(models.length?models.map(m=>{const o=new Option(modelName(m),m);o.title=t('desc_'+m);return o}):[new Option(t('noAI'))]));
 $('model').disabled=!models.length;if(models.length)$('model').value=state.model;
 refresh();
}
function refresh(){
 controls();library();layout();requestPaint();status();save();
}
function status(){
 const f=photo(),info=metadata.get(f);
 $('status').textContent=(state.rot.on?'◷  ':'')+(f?(info?info.join(' × ')+' px  ·  '+(100+edit().zoom)+' %':t('loading')):t('choose'));
 $('status').title=f;
 for(const id of ['save','apply','enhance'])$(id).disabled=busy||!f;
 $('apply').replaceChildren(icon('check'),state.span?t('both'):t('apply')+' · '+label(selected));
}
function requestPaint(){
 revision++;queued=true;clearTimeout(timer);timer=setTimeout(paint,45);
}
async function paint(){
 if(painting||!queued)return;
 painting=true;queued=false;const rev=revision;
 try{
   for(let i=0;i<screens.length;i++){
     const box=$('monitor'+i),im=box.querySelector('img');
     const j=job(state.span?-1:i);
     // Sin imagen no hay nada que arrastrar: ni mano ni pista de arrastre.
     box.classList.toggle('empty',!j.file);box.title=j.file?t('detail'):'';
     if(!j.file){im.hidden=true;continue}
     const src=await invoke('paint',{screens,job:j,index:i,width:Math.min(1700,Math.max(220,Math.round(box.clientWidth*devicePixelRatio*1.35)))});
     if(rev!==revision)break;
     im.src=src;im.hidden=false;
   }
 }catch(e){if(rev===revision)error(e)}
 finally{painting=false;if(queued)timer=setTimeout(paint,5)}
}
function layout(){
 const wrap=$('monitors'),W=wrap.clientWidth,H=wrap.clientHeight,desk=H*parseFloat(getComputedStyle(wrap).getPropertyValue('--desk'));
 const rects=screens.map((m,i)=>({w:Math.round(m.w/m.scale),h:Math.round(m.h/m.scale),top:cal(i).offset}));
 const top=Math.min(...rects.map(m=>m.top)),h=Math.max(...rects.map(m=>m.h+m.top))-top;
 const gap=14,w=rects.reduce((s,m)=>s+m.w,0);
 const scale=Math.min((W-gap*(screens.length-1))/w,(H-28)/h);
 let x=(W-w*scale-gap*(screens.length-1))/2;
 rects.forEach((r,i)=>{
   let b=$('monitor'+i);
   if(!b){
    b=button('',()=>{},'monitor');b.id='monitor'+i;
    const im=el('img');im.hidden=true;im.alt='';b.append(im,el('span','tag'));
    wrap.append(b);b.onkeydown=e=>{if(e.key==='Enter'||e.key===' ')chooseScreen(i)};
    b.onpointerdown=e=>drag(e,i);
    b.onwheel=e=>{
     e.preventDefault();if(!state.span&&i!==selected)chooseScreen(i);
     track();edit().zoom=clamp(edit().zoom+(e.deltaY<0?10:-10),0,300);controls();changed();
    };
   }
   const y=28+(H-28-h*scale)*.5+(r.top-top)*scale;
   Object.assign(b.style,{left:x+'px',top:y+'px',width:r.w*scale+'px',height:r.h*scale+'px'});
   b.style.setProperty('--leg',Math.max(0,desk-y-r.h*scale)+'px');
   const m=screens[i];b.lastChild.textContent=[label(i),m.primary?t('primary'):'',m.w+' × '+m.h].filter(Boolean).join(' · ');
   b.classList.toggle('selected',state.span?editing&&part===i:selected===i);
   b.title=t('detail');x+=gap+r.w*scale;
 });
 $('support').replaceChildren(...(screens.length>1?[el('i'),el('i')]:[]));
}
function chooseScreen(i){if(state.span||selected===i)return;selected=i;undo=[];redo=[];refresh()}
function clamp(n,min,max){return Math.max(min,Math.min(max,n))}
function drag(e,i){
 if(e.button!==0)return;chooseScreen(i);
 const b=e.currentTarget;b.setPointerCapture(e.pointerId);
 const start={...edit()};let moved=false;
 b.onpointermove=ev=>{
  if(!b.hasPointerCapture(e.pointerId))return;
  const dx=ev.clientX-e.clientX,dy=ev.clientY-e.clientY;
  if(!moved&&Math.abs(dx)+Math.abs(dy)<3)return;
  if(!moved){track();moved=true}
  edit().x=clamp(Math.round(start.x+dx*200/(state.span?$('monitors').clientWidth:b.clientWidth)),-50,50);
  edit().y=clamp(Math.round(start.y-dy*100/b.clientHeight),-50,50);controls();changed();
 };
 b.onlostpointercapture=()=>b.onpointermove=null;
}
// Cada paso guarda qué ajuste cambió (la foto o el tono de una pantalla) para deshacerlo en su sitio.
function track(k=key()){state.edits[k]??=baseEdit();undo.push({k,v:{...state.edits[k]}});if(undo.length>60)undo.shift();redo=[]}
function historyStep(from,to){if(!from.length)return;const {k,v}=from.pop();to.push({k,v:{...state.edits[k]}});state.edits[k]=v;controls();changed()}
function changed(){save();status();requestPaint();live()}
// Con Calibrar abierto, cada cambio se aplica a Windows 400 ms después del último; si hay otra aplicación en curso, se reintenta.
let liveIndex=null,liveTimer;
function live(){clearTimeout(liveTimer);if(liveIndex!==null&&state.live!==false)liveTimer=setTimeout(()=>busy?live():output('apply',testing?testJob():job(state.span?-1:liveIndex),true).catch(error),400)}
// Test cambia el escritorio a la imagen de diagnóstico (diagonales, grises y espectro) con la calibración actual; al volver a pulsarlo, o al cerrar Calibrar, se aplica otra vez la foto elegida.
let testing=false;
const testJob=()=>({file:':prueba',target:screens.length>1?-1:0,gap:state.gap,calibration:screens.map((_,n)=>cal(n)),edit:baseEdit()});
const idle=async()=>{while(busy)await new Promise(r=>setTimeout(r,100))};
async function restorePhotos(){
 await idle();
 if(state.span)return output('apply',job(-1),true);
 for(let i=0;i<screens.length;i++)await output('apply',job(i),true);
}
async function toggleTest(){
 clearTimeout(liveTimer);testing=!testing;
 $('test').classList.toggle('active',testing);$('test').setAttribute('aria-pressed',testing);
 try{if(testing){await idle();await output('apply',testJob(),true)}else await restorePhotos()}catch(e){error(e)}
}
function slider(text,obj,k,min,max,change,unit='',offset=0){
 const entry=el('label','slider'),value=el('span','value'),bar=el('input');
 bar.type='range';bar.min=min;bar.max=max;bar.value=obj[k];
 const update=()=>{value.textContent=(Number(bar.value)+offset)+unit;bar.style.setProperty('--pct',(bar.value-min)*100/(max-min)+'%')};
 bar.oninput=()=>{obj[k]=+bar.value;update();change()};
 const hk=obj===edit()?key():state.span&&part>=0&&obj===tone(part)?toneKey(part):null;
 if(hk){bar.onpointerdown=()=>track(hk);bar.onkeydown=e=>{if(e.key.startsWith('Arrow')&&!e.repeat)track(hk)};bar.onchange=()=>historyButtons()}
 update();entry.append(row(el('span','',text),value),bar);return entry;
}
function number(text,obj,k,min,max){
 const n=el('input');n.type='number';n.value=obj[k];n.min=min;n.max=max;
 n.onchange=()=>{obj[k]=clamp(Math.round(+n.value||0),min,max);n.value=obj[k];layout();changed()};
 const l=el('label','row');l.append(text,n);return l;
}
function historyButtons(){if($('undo')){$('undo').disabled=!undo.length;$('redo').disabled=!redo.length}}
function controls(){
 const c=$('controls'),v=edit();
 c.replaceChildren(row(el('h3','',t(editing?'edit':'settings')),button(t(editing?'done':'edit'),()=>{editing=!editing;controls()},'quiet',editing?'check':'edit')));
 if(editing){
  if(part>=screens.length||!state.span)part=-1;
  if(screens.length>1){
   // Elegir pantalla: en Extendido cambia solo su color; en «Por pantalla» es la misma elección que pulsar el monitor.
   const seg=el('div','seg'),opts=state.span?[-1,...screens.keys()]:[...screens.keys()],now=state.span?part:selected;
   for(const i of opts){
    const b=button(i<0?t('allScreens'):label(i),()=>{if(state.span){part=i;undo=[];redo=[];layout();controls()}else chooseScreen(i)},'on'+(i===now?' active':''));
    b.setAttribute('aria-pressed',i===now);seg.append(b);
   }
   c.append(seg);
   if(state.span&&part>=0)c.append(el('p','note',t('partHint')));
  }
  const solo=state.span&&part>=0,o=solo?tone(part):v;
  for(const k of solo?['brightness','contrast','saturation','warmth']:['zoom','brightness','contrast','saturation','warmth'])c.append(slider(t(k),o,k,k==='zoom'?0:-100,k==='zoom'?300:100,changed,k==='zoom'?'%':'',k==='zoom'?100:0));
  const un=mini('undo',()=>historyStep(undo,redo)),re=mini('redo',()=>historyStep(redo,undo));un.id='undo';re.id='redo';
  c.append(row(un,re,button(t('reset'),()=>{if(solo){track(toneKey(part));state.edits[toneKey(part)]=baseTone()}else{track();state.edits[key()]=baseEdit()}controls();changed()},'quiet')));historyButtons();return;
 }
 const seg=el('div','seg');
 for(const span of [false,true]){
  const b=button(t(span?'span':'single'),()=>{state.span=span;undo=[];redo=[];refresh()},'on'+(span===state.span?' active':''));
  b.setAttribute('aria-pressed',span===state.span);seg.append(b);
 }
 const fit=select(['fill','fit','center'].map((s,i)=>[i,t(s)]),v.fit,x=>{track();v.fit=+x;changed()});
 fit.setAttribute('aria-label',t('position'));
 c.append(seg,el('div','hint',t(state.span?'spanHint':'singleHint')),el('hr'),fit,slider(t('vertical'),v,'y',-50,50,changed,'%'),slider(t('horizontal'),v,'x',-50,50,changed,'%'));
 if(state.span&&screens.length>1){
  const group=el('div','numbers');screens.forEach((m,i)=>group.append(number(label(i)+' ↕',cal(i),'offset',-4096,4096)));
  group.append(number(t('gap')+' ↔',state,'gap',0,400));c.append(el('hr'),group);
 }else c.append(slider(t('zoom'),v,'zoom',0,300,changed,'%',100));
}
function choose(file){
 state.photos[dest()]=file;undo=[];redo=[];refresh();
}
let waiting=[],inFlight=0;
function pump(){
 while(inFlight<2&&waiting.length){
  const [file,resolve,reject]=waiting.shift();inFlight++;
  invoke('thumb',{file,width:400}).then(([data,w,h])=>{
   metadata.set(file,[w,h]);resolve(data);status();
  },reject).finally(()=>{inFlight--;pump()});
 }
}
function thumbnail(file){
 if(!thumbs.has(file))thumbs.set(file,new Promise((ok,fail)=>{waiting.push([file,ok,fail]);pump()}));
 return thumbs.get(file);
}
function matches(f){
 return filter==='all'||state.favs.includes(f);
}
function pretty(f){return f.replace(/\.[^.]+$/,'').replace(/ \(IA .+$/,'')}
function card(file,inGallery){
 const container=el('div','card'+(photo()===file?' chosen':''));
 const pic=button('',()=>{if(inGallery)$('modal').close();choose(file)},'photo');
 const im=el('img');im.alt='';const name=el('span','',state.sources[file]?t('after'):pretty(file));
 pic.title=file;pic.append(im,name);
 thumbnail(file).then(src=>{im.src=src;name.append(el('small','',metadata.get(file).join(' × ')))}).catch(()=>name.textContent=t('error'));
 const heart=mini('favorite',()=>{
  if(state.favs.includes(file))state.favs=state.favs.filter(f=>f!==file);else state.favs.push(file);
  save();library();if(inGallery)showGallery();
 },'heart');
 heart.className='float'+(state.favs.includes(file)?' loved':'');
 const more=mini('more',e=>{if(inGallery)$('modal').close();fileMenu(file,e.clientX,e.clientY)});
 more.className='float more';
 container.oncontextmenu=e=>{e.preventDefault();if(inGallery)$('modal').close();fileMenu(file,e.clientX,e.clientY)};
 container.append(pic,heart,more);return container;
}
function library(){
 const tabs=$('filters');tabs.replaceChildren();
 for(const k of ['all','favorites'])tabs.append(button(t(k),()=>{filter=k;library();$('strip').scrollLeft=0},filter===k?'active':''));
 const strip=$('strip'),left=strip.scrollLeft,upload=button(t('import'),pick,'','plus');
 upload.id='upload';strip.replaceChildren(upload);
 for(const f of files.filter(matches))strip.append(card(f,false));
 if(strip.childElementCount===1)strip.append(el('p','hint',t('empty')));
 strip.scrollLeft=left;
}
async function pick(){
 const incoming=await invoke('pick');if(!incoming.length)return;
 files=[...new Set([...incoming,...files])];filter='all';choose(incoming[0]);$('strip').scrollLeft=0;
}
function popup(x,y,items){
 const p=$('popup');p.replaceChildren();
 for(const [key,fn,sym] of items)p.append(button(t(key),()=>{p.hidden=true;return fn()},'',sym));
 p.hidden=false;p.style.left=clamp(x,8,innerWidth-p.offsetWidth-10)+'px';p.style.top=clamp(y,8,innerHeight-p.offsetHeight-10)+'px';
}
function fileMenu(f,x,y){
 const list=[];
 if(files.includes(state.sources[f]))list.push(['compare',()=>compare(state.sources[f],f),'eye']);
 list.push(['archive',()=>dialog(t('archive'),el('p','',pretty(f)),el('p','',t('archiveHint')),button(t('confirm'),async()=>{
   await invoke('archive',{file:f});forget(f);$('modal').close();
 },'accent')),'archive']);
 // Va a la papelera de Windows: se puede recuperar, por eso no pide confirmación.
 list.push(['delete',async()=>{try{await invoke('trash',{file:f});forget(f);message('✓ '+t('deleted'))}catch(e){error(e)}},'trash']);
 popup(x,y,list)
}
function forget(f){
 files=files.filter(g=>g!==f);
 for(const id in state.photos)if(state.photos[id]===f)delete state.photos[id];
 state.favs=state.favs.filter(g=>g!==f);delete state.sources[f];delete state.tags[f];
 thumbs.delete(f);metadata.delete(f);undo=[];redo=[];refresh();
}
function dialog(title,...elements){
 $('title').textContent=title;$('content').replaceChildren(...elements);$('content').classList.remove('support');
 $('modal').classList.remove('wide');$('close').hidden=false;$('test').hidden=true;
 if(!$('modal').open)$('modal').showModal();
}
function showGallery(){
 const input=el('input'),grid=el('div','grid');input.type='text';input.placeholder=t('search');
 const update=()=>{
  grid.replaceChildren();
  for(const f of files.filter(f=>matches(f)&&(f+' '+(metadata.get(f)||[]).join('x')).toLowerCase().includes(input.value.toLowerCase())))grid.append(card(f,true));
  if(!grid.childElementCount)grid.append(el('p','',t('empty')));
 };
 // Mismo filtro que la biblioteca: elegirlo aquí también la filtra.
 const seg=el('div','seg');
 const tabs=()=>seg.replaceChildren(...['all','favorites'].map(k=>{
  const b=button(t(k),()=>{filter=k;library();tabs();update()},'on'+(filter===k?' active':''));b.setAttribute('aria-pressed',filter===k);return b}));
 tabs();const bar=el('div','gallerybar');bar.append(input,seg);
 input.oninput=update;update();dialog(t('gallery'),bar,grid);$('modal').classList.add('wide');input.focus();
}
// Al abrir y una vez al día, salvo que se apague en Configuración. Sin red o sin versión nueva, calla.
async function checkUpdate(manual){
 if(isStore)return;
 if(!manual){
  if(state.updates===false||updateChecking)return; // una consulta a la vez: si no, la segunda vería el aviso de la primera y lo repetiría
  // Nunca encima de una ventana ni del tutorial: queda pendiente y se reintenta al cerrarlos.
  if($('modal').open||tourBox||!state.tour){updatePending=true;return}
 }
 updatePending=false;updateChecking=true;
 let u;try{u=await invoke('check_update')}catch(e){if(manual)error(e);return}finally{updateChecking=false}
 if(!u){if(manual)message(t('upToDate'));return}
 if(!manual&&($('modal').open||tourBox)){updatePending=true;return} // se abrió algo mientras se consultaba GitHub
 const go=u.portable
  ?button(t('download'),()=>invoke('open_link',{url:'https://github.com/kerfworks/wallpaper-align/releases/latest'}).then(()=>$('modal').close()).catch(error),'accent')
  :button(t('updateNow'),()=>{go.disabled=true;go.textContent=t('updating');invoke('install_update').catch(e=>{go.disabled=false;go.textContent=t('updateNow');error(e)})},'accent');
 dialog(t('updateTitle').replace('{v}',u.version),el('p','',t(u.portable?'updatePortable':'updateText')),el('div','notes',u.notes||''),row(button(t('later'),()=>$('modal').close()),go));
}
function settings(){
 const tile=el('div','themes');
 for(const [k,[bg,a,b,ink,txt]] of Object.entries(themes)){
  const btn=button(t(k),()=>{state.theme=k;save();theme();settings()},k===state.theme?'current':'');
  btn.style.setProperty('--sw',a);btn.style.background='linear-gradient(130deg,'+bg+' 55%,'+b+'75)';btn.style.color=txt;tile.append(btn);
 }
 const languages=select(languageNames,state.lang,v=>{state.lang=v;language();settings()});
 const mode=select([['auto',t('auto')],['cpu',t('cpu')]],state.cpu?'cpu':'auto',v=>{state.cpu=v==='cpu';save()});
 const boot=el('input');boot.type='checkbox';boot.disabled=true;
 invoke('autostart',{on:null}).then(v=>{boot.checked=v;boot.disabled=false}).catch(error);
 boot.onchange=()=>{boot.disabled=true;invoke('autostart',{on:boot.checked}).then(v=>boot.checked=v,e=>{boot.checked=!boot.checked;error(e)}).finally(()=>boot.disabled=false)};
 const startup=el('label','row');startup.append(t('startup'),boot);
 const auto=el('input');auto.type='checkbox';auto.checked=state.updates!==false;auto.onchange=()=>{state.updates=auto.checked;save()};
 const updates=el('label','row');updates.append(t('updates'),auto);
 const updateControls=isStore?[]:[updates,button(t('checkNow'),()=>checkUpdate(true),'quiet','spark')];
 dialog(t('settings'),row(t('language'),languages),startup,...updateControls,el('hr'),el('b','',t('theme')),tile,el('hr'),row(t('models'),mode),button(t('manageModels'),manageModels,'quiet','spark'),button(t('tutorial'),()=>{$('modal').close();startTour()},'quiet','info'));
}
async function manageModels(){
 dialog(t('manageModels'),el('p','',t('loading')));
 let info;try{info=await invoke('model_list')}catch(e){error(e);return}
 const list=el('div','models');
 for(const m of info.models){
  const result=el('small','note');
  const test=button(t('test'),async()=>{
   test.disabled=true;result.textContent=t('loading');
   try{result.textContent='✓ '+await invoke('model_test',{model:m.name,cpu:state.cpu})}catch(e){result.textContent=String(e)}
   finally{test.disabled=false}
  },'quiet');
  test.disabled=!info.engine||m.state!=='ok'||busy;
  const size=m.bytes?' · '+Math.round(m.bytes/1048576)+' MB':'';
  const item=el('div','model');
  item.append(row(el('b','',modelName(m.name)),el('span',m.state==='ok'?'':'warning',t(m.state)+size),test),el('small','',t('desc_'+m.name)+' · '+(modelCredits[m.name]??'')),result);
  list.append(item);
 }
 const add=button(t('importModel'),async()=>{
  try{
   const name=await invoke('model_import');if(!name)return;
   if(info.engine&&!models.includes(name)){models.push(name);state.model??=name;language()}
   message('✓ '+t('imported')+' · '+name);manageModels();
  }catch(e){error(e)}
 },'accent','plus');
 dialog(t('manageModels'),el('p','note',t('modelsHint')),...(info.engine?[]:[el('p','warning',t('engineMissing'))]),list,add);
}
function calibrate(index=selected){
 const current=cal(index),group=el('div','numbers');
 const screensList=select(screens.map((m,i)=>[i,label(i)+' · '+m.w+' × '+m.h]),index,v=>calibrate(+v));
 group.append(number(t('height')+' ↕',current,'offset',-4096,4096),number(t('gap')+' ↔',state,'gap',0,400));
 const sliders=[['b','brightness'],['s','saturation'],['t','warmth'],['m','tint']].map(([k,name])=>slider(t(name),current,k,-50,50,changed));
 const on=el('input');on.type='checkbox';on.checked=state.live!==false;
 on.onchange=()=>{state.live=on.checked;save();live()};
 const liveRow=el('label','row');liveRow.append(t('livePreview'),on);
 liveIndex=index;
 dialog(t('calibrate'),screensList,liveRow,group,el('hr'),...sliders,row(button(t('reset'),()=>{Object.assign(current,{b:0,s:0,t:0,m:0});calibrate(index);changed()}),button(t('done'),()=>$('modal').close(),'accent')));
 $('modal').classList.add('calibration');$('test').hidden=false;$('test').title=t('testHint');
}
// Enlaces de apoyo: se rellenan con las cuentas del autor. Vacío = esa opción no se muestra.
const SUPPORT=[
 ['kofi','cup','https://ko-fi.com/seamline'], // una vez, el monto que quieras
 ['sponsors','heart',''],   // https://github.com/sponsors/<usuario>: mensual
];
function donate(){
 const promise=el('ul','promise');
 for(const k of ['promiseFree','promiseAds','promiseNag'])promise.append(el('li','',t(k)));
 const ways=SUPPORT.filter(w=>w[2]).map(([k,symbol,url])=>{
  const b=button('',()=>invoke('open_link',{url}).then(()=>{$('modal').close();message(t('supportOpened'))}).catch(error),'way',symbol);
  const text=el('span');text.append(el('b','',t(k)),el('small','',t(k+'Sub')));b.append(text);return b;
 });
 const other=el('div','other');other.append(el('b','',t('supportOther')),el('p','',t('supportOtherText')));
 dialog(t('support'),el('p','lead',t('supportLead')),promise,...(ways.length?ways:[el('p','soon',t('supportSoon'))]),other);
 $('content').classList.add('support');
}
function menu(){
 const items=[['settings',settings,'palette'],['calibrate',()=>calibrate(),'sliders'],['gallery',showGallery,'grid'],['rotate',schedule,'clock'],['tray',()=>invoke('minimize').catch(error),'eye'],...(isStore?[]:[['donate',donate,'heart']]),['about',()=>dialog(isStore?'Wallpaper Align · '+version+' · Microsoft Store':'Wallpaper Align · '+version,el('p','','Tauri 2 · Rust · Windows x64'),el('p','',models.map(modelName).join(' · ')||t('noAI'))),'info']];
 if(files.includes(state.sources[photo()]))items.unshift(['compare',()=>compare(state.sources[photo()],photo()),'eye']);
 popup(innerWidth,$('menu').getBoundingClientRect().bottom+8,items);
}
async function compare(before,after){
 const viewport=el('div','compare'),original=el('img'),enhanced=el('img'),mask=el('div'),divider=el('i');
 const values={split:50,zoom:100};let dx=0,dy=0;
 const update=()=>{
   mask.style.clipPath='inset(0 '+(100-values.split)+'% 0 0)';divider.style.left=values.split+'%';
   for(const im of [original,enhanced])im.style.transform='translate('+dx+'px,'+dy+'px) scale('+values.zoom/100+')';
 };
 mask.append(original);viewport.append(enhanced,mask,divider);
 const split=slider(t('compare'),values,'split',0,100,update,'%'),zoom=slider(t('zoom'),values,'zoom',100,400,()=>{dx=dy=0;update()},'%');
 function set(entry,n){const b=entry.querySelector('input');b.value=n;b.dispatchEvent(new Event('input'))}
 viewport.onpointerdown=e=>{
  viewport.setPointerCapture(e.pointerId);
  const pan=e.button===2||e.shiftKey,sx=dx,sy=dy;
  const move=ev=>{
   if(!viewport.hasPointerCapture(e.pointerId))return;
   const r=viewport.getBoundingClientRect();
   if(pan){dx=clamp(sx+ev.clientX-e.clientX,-r.width*(values.zoom-100)/200,r.width*(values.zoom-100)/200);dy=clamp(sy+ev.clientY-e.clientY,-r.height*(values.zoom-100)/200,r.height*(values.zoom-100)/200);update()}
   else set(split,100*(ev.clientX-r.left)/r.width);
  };viewport.onpointermove=move;move(e)
 };
 viewport.oncontextmenu=e=>e.preventDefault();
 viewport.onwheel=e=>{e.preventDefault();set(zoom,values.zoom+(e.deltaY<0?25:-25))};
 const use=button(t('use'),()=>{filter='all';choose(after);$('modal').close()},'accent');
 dialog(t('compare'),row(t('before'),t('after')),viewport,row(split,zoom,use));
 $('modal').classList.add('wide');update();
 const [a,b]=await Promise.all([before,after].map(file=>invoke('thumb',{file,width:4096})));
 original.src=a[0];enhanced.src=b[0];
}
// Mejorar una vez, a la medida del destino: la escala justa que cubre el lienzo (máximo ×4, el del modelo).
// Una foto ya mejorada no se vuelve a pasar por la IA, porque acumula artefactos: si no alcanza, se mejora su original.
// También cuenta lo mejorado fuera, con Upscayl («_upscayl_2x_…»).
const enhanced=f=>!!state.sources[f]||f.includes(' (IA ')||/_upscayl_/i.test(f);
// Decide qué mejorar y a qué escala, sin efectos: {skip:clave} o {file,size,factor,need,cw,ch}.
async function enhancePlan(shown){
 const base=enhanced(shown)?state.sources[shown]:shown;
 const [cw,ch]=await invoke('canvas',{screens,job:job()});
 const fits=f=>{const m=metadata.get(f);return m&&m[0]>=cw&&m[1]>=ch};
 await thumbnail(shown).catch(()=>{});
 if(enhanced(shown)&&(fits(shown)||!files.includes(base)))return {skip:fits(shown)?'alreadyEnhanced':'noOriginal'};
 await thumbnail(base).catch(()=>{});
 const size=metadata.get(base);if(!size)return {skip:'loading'};
 const need=Math.max(cw/size[0],ch/size[1]);
 if(need<=1)return {skip:'alreadyCovers'};
 // Escala exacta (con decimales): el resultado mide lo que pide el lienzo, sin píxeles de más.
 return {file:base,size,need,cw,ch,factor:Math.min(4,Math.ceil(need*1e4)/1e4)};
}
async function enhance(){
 if(!models.length){settings();$('content').append(el('p','',t('noAI')));return}
 if(busy||!photo())return;
 const p=await enhancePlan(photo());if(p.skip)return message(t(p.skip));
 const {file,size,factor,need,cw,ch}=p,model=state.model,bar=el('progress'),percent=el('span','',t('loading'));
 bar.max=100;bar.value=0;busy=true;status();
 const cancel=button(t('cancel'),()=>{cancel.disabled=true;return invoke('progress',{cancel:true})});
 const out=size.map(x=>Math.ceil(x*factor-1e-6)),times='×'+(+factor.toFixed(2)).toLocaleString(state.lang);
 dialog(t('progress'),row(modelName(model),times+' · '+t(state.cpu?'cpu':'auto')),el('p','',size.join(' × ')+' → '+out.join(' × ')),el('p','note',t(need>4?'maxScale':'fitScreens').replace('{w}',cw).replace('{h}',ch)),bar,row(percent,cancel));
 $('close').hidden=true;
 const poll=setInterval(async()=>{const p=await invoke('progress',{cancel:false});if(p>=0){bar.value=p;percent.textContent=p+' %'}},240);
 try{
   const result=await invoke('enhance',{file,model,factor,cpu:state.cpu});
   files.unshift(result);state.sources[result]=file;state.tags[result]=state.span;
   state.edits[JSON.stringify([dest(),result])]={...edit()};save();
   filter='all';library();$('strip').scrollLeft=0;
   await compare(file,result);
 }catch(e){$('modal').close();if(String(e)!=='cancelled')error(e)}
 finally{clearInterval(poll);busy=false;status()}
}
async function output(action,j=job(),quiet=false){
 if(busy||!j.file)return;busy=true;status();
 try{
  const result=await invoke(action,{screens,job:j});
  if(action==='apply'){if(!quiet)message('✓ '+t('applied'))}else if(result)message('✓ '+t('saved')+' · '+result);
 }finally{busy=false;status()}
}
// La rotación usa solo favoritos (también los dos horarios de día y noche).
const rotationList=()=>files.filter(f=>state.favs.includes(f));
const destLabel=id=>{const i=screens.findIndex(m=>m.id===id);return id==='span'?t('span'):i<0?'—':label(i)};
function daytime(r){
 const now=new Date().toTimeString().slice(0,5);
 return r.dayAt<=r.nightAt?now>=r.dayAt&&now<r.nightAt:!(now>=r.nightAt&&now<r.dayAt);
}
// Se comprueba cada 20 s. El intervalo cuenta desde el último cambio guardado, así que sigue tras reiniciar;
// día y noche aplica la franja vigente al abrir.
async function tick(){
 const r=state.rot;if(!r.on||busy||$('modal').open)return;
 const i=r.dest==='span'?-1:screens.findIndex(m=>m.id===r.dest);
 if(i<0&&(r.dest!=='span'||screens.length<2))return;
 let file,slot='';
 if(r.mode==='daynight'){slot=daytime(r)?'day':'night';file=r[slot];if(r.slot===slot||!files.includes(file))return}
 else{
  if(Date.now()-r.at<state.minutes*60000)return;
  const list=rotationList();if(!list.length)return;
  file=list[(list.indexOf(r.last)+1)%list.length];
 }
 const j=job(i);j.file=file;j.edit=state.edits[JSON.stringify([dest(i),file])]||baseEdit();
 if(i<0)j.tones=screens.map((_,n)=>({...baseTone(),...state.edits[toneKey(n,file)]}));
 // Si falla, se marca como vista para pasar a la siguiente en 20 s en vez de reintentar la misma.
 try{await output('apply',j);Object.assign(r,{at:Date.now(),last:file,slot})}catch(e){r.last=file;error(e)}
 save();
}
function schedule(){
 const r=state.rot;
 const mode=select([['interval',t('interval')],['daynight',t('schedule')]],r.mode,v=>{r.mode=v;save();schedule()});
 const options=[row(t('rotate'),mode)];
 if(r.mode==='interval'){
  options.push(row(t('interval'),select([5,15,30,60,120].map(n=>[n,n+' '+t('minutes')]),state.minutes,v=>{state.minutes=+v;save()})));
 }else for(const k of ['day','night']){
  const at=el('input');at.type='time';at.value=r[k+'At'];at.onchange=()=>{if(at.value){r[k+'At']=at.value;r.slot='';save()}};
  const slot=row(t(k),at,select([['','—'],...files.filter(f=>state.favs.includes(f)||f===r[k]).map(f=>[f,pretty(f)+(state.sources[f]||f.includes(' (IA ')?' · '+t('after'):'')])],r[k],v=>{r[k]=v;r.slot='';save()}));slot.classList.add('slot');options.push(slot);
 }
 for(const o of options)for(const c of o.querySelectorAll('select,input'))c.disabled=r.on;
 const favs=rotationList().length;
 options.push(el('p',favs?'note':'warning',favs?t('rotationFavs').replace('{n}',favs):t('noFavs')));
 const where=el('p','note',t('target')+': '+(r.on?destLabel(r.dest):state.span?t('span'):label(selected)));
 const toggle=button(t(r.on?'stop':'start'),()=>{
  if(r.on)r.on=false;
  else{
   const ready=r.mode==='interval'?rotationList().length:files.includes(r.day)&&files.includes(r.night);
   if(!ready){$('content').append(el('p','warning',t('empty')));return}
   Object.assign(r,{on:true,dest:dest(),at:Date.now(),slot:'',last:photo()});
  }
  save();status();$('modal').close();tick();
  if(r.on)askStartup();
 },'accent');
 dialog(t('rotate'),el('p','',t('rotationHint')),...options,where,toggle);
}
// Una sola vez, al activar la rotación: solo funciona con la app abierta. Apagado por defecto; lo activa solo el «Sí».
async function askStartup(){
 if(state.askedStartup||await invoke('autostart',{on:null}).catch(()=>true))return;
 state.askedStartup=true;save();
 dialog(t('startup'),el('p','',t('startupAsk')),
  button(t('startup'),()=>invoke('autostart',{on:true}).then(()=>$('modal').close(),error),'accent','clock'),
  button(t('notNow'),()=>$('modal').close(),'quiet'));
}
// Detecta monitores conectados, desconectados o reordenados sin reiniciar.
async function watchDisplays(){
 if(busy||painting)return;
 let now;try{now=await invoke('displays')}catch{return}
 // Se comparan valores: «studio» y «displays» devuelven los campos en distinto orden.
 const shape=l=>JSON.stringify(l.map(m=>[m.id,m.x,m.y,m.w,m.h,m.scale,m.primary]));
 if(shape(now)===shape(screens))return;
 screens=now;selected=Math.min(selected,screens.length-1);
 screens.forEach(m=>state.cal[m.id]??={offset:0,b:0,s:0,t:0,m:0,...config[m.id]});
 $('monitors').replaceChildren();message(t('displaysChanged'));refresh();
}
async function init(){
 const data=await invoke('studio');({files,models,version,monitors:screens}=data);
 isStore=!!data.store;if(isStore)$('donate').hidden=true;
 const initial=data.initial.split(/\r?\n/);
 storage='seamline-'+(data.scope||'local');
 state={theme:'paper',lang:'es',span:screens.length>1,cal:{},gap:0,photos:{},favs:[],tags:{},sources:{},edits:{},model:models[0],cpu:false,factor:2,pool:'favorites',minutes:15};
 config={};
 for(const line of initial){
  const [k,v]=line.split('=');
  if(k==='separacion')state.gap=+v;
  if(k==='idioma'&&translations[v])state.lang=installLang=v; // elegido en el instalador
  if(k==='y'||k==='color'){
   const [id,...nums]=v.split('|');const c=config[id]??={};
   if(k==='y')c.offset=+nums[0];else [c.b,c.s,c.t,c.m]=nums.map(Number);
  }
 }
 // Migración única desde el almacenamiento de WebView2 de la alfa 2.
 const saved=await invoke('load_settings');
 try{Object.assign(state,JSON.parse(saved??localStorage.getItem(storage)??'{}'))}catch{}
 // Una vez: quien seguía con Ámbar, el tema por defecto de antes, pasa al diseño Papel.
 if(!state.paperLook){state.paperLook=1;if(state.theme==='amber')state.theme='paper'}
 state.rot={...baseRotation(),...state.rot,slot:''};
 screens.forEach(m=>state.cal[m.id]??={offset:0,b:0,s:0,t:0,m:0,...config[m.id]});
 if(!models.includes(state.model))state.model=models[0];
 for(const id in state.photos)if(!files.includes(state.photos[id]))delete state.photos[id];
 $('model').onchange=()=>{state.model=$('model').value;save()};
 $('modelPop').addEventListener('beforetoggle',e=>{if(e.newState==='open')modelPop()});
 $('menu').onclick=menu;$('donate').onclick=donate;$('gallery').onclick=showGallery;
 $('calibrate').onclick=()=>calibrate();$('test').onclick=toggleTest;$('apply').onclick=()=>output('apply');$('save').onclick=()=>output('export');$('enhance').onclick=enhance;
 $('close').onclick=()=>$('modal').close();
 $('modal').oncancel=e=>{if(busy)e.preventDefault()};
 // En calibración, un clic fuera del panel (también en «Calibrar pantallas» otra vez) sale del modo; los cambios ya están guardados.
 // Debe empezar y terminar fuera: soltar fuera un deslizador arrastrado no cuenta.
 const outside=e=>{const r=$('modal').getBoundingClientRect();return e.target===$('modal')&&(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)};
 let downOutside=false;
 $('modal').addEventListener('pointerdown',e=>downOutside=outside(e));
 $('modal').addEventListener('click',e=>{if(downOutside&&outside(e)&&$('modal').classList.contains('calibration')&&!busy)$('modal').close()});
 $('modal').onclose=()=>{liveIndex=null;$('test').hidden=true;if(testing){testing=false;$('test').classList.remove('active');restorePhotos().catch(error)}$('modal').classList.remove('calibration');controls();status();if(updatePending)setTimeout(checkUpdate,600)};
 for(const [k,n] of [['back',-1],['next',1]])$(k).onclick=()=>$('strip').scrollBy({left:n*360,behavior:'smooth'});
 $('strip').onwheel=e=>{e.preventDefault();$('strip').scrollLeft+=e.deltaY+e.deltaX};
 document.addEventListener('pointerdown',e=>{if(!$('popup').contains(e.target))$('popup').hidden=true});
 document.addEventListener('keydown',e=>{
   if(e.key==='Escape')$('popup').hidden=true;
   if($('modal').open||e.target.matches('input,select'))return;
   if(e.ctrlKey&&e.key.toLowerCase()==='z')historyStep(undo,redo);
   if(e.ctrlKey&&e.key.toLowerCase()==='y')historyStep(redo,undo);
   if(!e.ctrlKey&&e.key.toLowerCase()==='f')$('strip').querySelector('.chosen .float')?.click();
 });
 window.onresize=()=>{layout();requestPaint()};
 $('support').append(el('i'),el('i'));theme();language();
 setInterval(tick,20000);setInterval(watchDisplays,4000);tick();
 maybeTour();
 if(!isStore){setTimeout(checkUpdate,8000);setInterval(checkUpdate,864e5)}
}
init().catch(error);
