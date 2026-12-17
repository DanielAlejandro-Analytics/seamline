'use strict';
// Recorrido guiado: oscurece la ventana, ilumina una zona y la señala con una flecha curva.
// Sale solo la primera vez (state.tour) y se repite desde Configuración → Tutorial.
const tourSteps=[
 {id:'welcome'},
 {id:'screens',at:()=>[...$('monitors').querySelectorAll('.monitor')]},
 {id:'mode',at:()=>$('controls').querySelector('.seg'),before:()=>{if(editing){editing=false;controls()}}},
 {id:'edit',at:()=>$('controls').querySelector('.row button')},
 {id:'library',at:()=>$('strip')},
 {id:'cards',at:()=>$('strip').querySelector('.card')||$('upload')},
 {id:'filters',at:()=>$('library').querySelector('.line')},
 {id:'calibrate',at:()=>$('calibrate')},
 {id:'enhance',at:()=>[$('model'),$('modelInfo'),$('enhance')]},
 {id:'save',at:()=>$('save')},
 {id:'apply',at:()=>$('apply')},
 {id:'menu',at:()=>$('menu')},
 {id:'end'}
];
let tourAt=-1,tourBox=null;
function startTour(){
 if(tourBox)return;
 $('popup').hidden=true;if($('modal').open)$('modal').close();
 tourBox=el('div','tour');tourBox.setAttribute('role','dialog');tourBox.setAttribute('aria-modal','true');
 const ns='http://www.w3.org/2000/svg',svg=document.createElementNS(ns,'svg');
 svg.innerHTML='<defs><marker id="tourHead" viewBox="0 0 12 12" refX="9" refY="6" markerWidth="9" markerHeight="9" orient="auto-start-reverse"><path d="M1 1 11 6 1 11 4 6Z"/></marker></defs><path class="trail"/><path class="line" marker-end="url(#tourHead)"/>';
 tourBox.append(el('div','spot'),svg,el('div','tip glass'));
 document.body.append(tourBox);
 document.addEventListener('keydown',tourKeys,true);addEventListener('resize',tourPlace);
 tourShow(0);
}
function endTour(){
 if(!tourBox)return;
 tourBox.remove();tourBox=null;tourAt=-1;
 document.removeEventListener('keydown',tourKeys,true);removeEventListener('resize',tourPlace);
 // Se guarda al momento, sin la espera de save(): cerrar justo después no debe volver a mostrarlo.
 state.tour=true;clearTimeout(saveTimer);invoke('save_settings',{text:JSON.stringify(state)}).catch(error);
 if(updatePending)setTimeout(checkUpdate,600);
}
function tourKeys(e){
 if(!tourBox)return;
 const k={ArrowRight:1,Enter:1,ArrowLeft:-1}[e.key];
 if(e.key==='Escape')endTour();else if(k)tourShow(tourAt+k);else return;
 e.preventDefault();e.stopPropagation();
}
function tourShow(i){
 if(i<0)return;if(i>=tourSteps.length)return endTour();
 tourAt=i;const s=tourSteps[i],last=i===tourSteps.length-1,tip=tourBox.querySelector('.tip');
 s.before?.();
 const head=el('div','count',(i+1)+' / '+tourSteps.length),title=el('h2','',t('tour_'+s.id+'_t')),body=el('p','',t('tour_'+s.id+'_b'));
 title.id='tourTitle';tourBox.setAttribute('aria-labelledby','tourTitle');
 const skip=button(t('tourSkip'),endTour,'quiet');skip.hidden=last;
 const back=button(t('back'),()=>tourShow(i-1));back.disabled=!i;
 const go=button(last?t('tourFinish'):t('next'),()=>tourShow(i+1),'accent');
 const dots=el('div','dots');tourSteps.forEach((_,n)=>dots.append(el('i',n===i?'on':'')));
 tip.replaceChildren(head,title,body,dots,row(skip,el('div','spacer'),back,go));
 tourBox.classList.toggle('center',!s.at);
 tourPlace();go.focus();
}
// Rectángulo que abarca el o los elementos del paso, o null si no hay nada visible.
function tourRect(){
 const s=tourSteps[tourAt],list=[s.at?.()].flat().filter(Boolean).map(e=>e.getBoundingClientRect()).filter(r=>r.width&&r.height);
 if(!list.length)return null;
 const x=Math.min(...list.map(r=>r.left)),y=Math.min(...list.map(r=>r.top));
 return {x,y,w:Math.max(...list.map(r=>r.right))-x,h:Math.max(...list.map(r=>r.bottom))-y};
}
function tourPlace(){
 if(!tourBox)return;
 const tip=tourBox.querySelector('.tip'),spot=tourBox.querySelector('.spot'),svg=tourBox.querySelector('svg');
 const W=innerWidth,H=innerHeight,m=8,r=tourRect();
 svg.setAttribute('viewBox','0 0 '+W+' '+H);
 if(!r){
  tourBox.classList.add('center');Object.assign(spot.style,{left:W/2+'px',top:H/2+'px',width:'0px',height:'0px'});
  Object.assign(tip.style,{left:(W-tip.offsetWidth)/2+'px',top:(H-tip.offsetHeight)/2+'px'});
  svg.querySelectorAll('path:not(marker path)').forEach(p=>p.setAttribute('d',''));return;
 }
 const pad=8,s={x:r.x-pad,y:r.y-pad,w:r.w+pad*2,h:r.h+pad*2};
 Object.assign(spot.style,{left:s.x+'px',top:s.y+'px',width:s.w+'px',height:s.h+'px'});
 // La tarjeta va donde haya más sitio, separada para que la flecha tenga recorrido.
 const tw=tip.offsetWidth,th=tip.offsetHeight,room={below:H-(s.y+s.h),above:s.y,right:W-(s.x+s.w),left:s.x};
 const fits=(k,g)=>(k==='below'||k==='above')?room[k]>=th+g+m:room[k]>=tw+g+m,order=Object.keys(room).sort((a,b)=>room[b]-room[a]);
 // Primero con separación amplia; si no cabe en ningún lado, más pegada.
 let gap=Math.min(96,Math.max(54,H*.07)),side=order.find(k=>fits(k,gap));
 if(!side){gap=26;side=order.find(k=>fits(k,gap))||'below'}
 let x,y;
 if(side==='below'||side==='above'){x=s.x+s.w/2-tw/2+(s.x+s.w/2<W/2?tw*.3:-tw*.3);y=side==='below'?s.y+s.h+gap:s.y-gap-th}
 else{x=side==='right'?s.x+s.w+gap:s.x-gap-tw;y=s.y+s.h/2-th/2}
 x=Math.min(Math.max(x,m),W-tw-m);y=Math.min(Math.max(y,m),H-th-m);
 Object.assign(tip.style,{left:x+'px',top:y+'px'});
 // Flecha: de la tarjeta al borde de la zona, curvada hacia afuera.
 const c={x:x+tw/2,y:y+th/2},t0={x:s.x+s.w/2,y:s.y+s.h/2};
 const from=edge({x,y,w:tw,h:th},t0,6),to=edge(s,c,10);
 const mx=(from.x+to.x)/2,my=(from.y+to.y)/2,dx=to.x-from.x,dy=to.y-from.y,len=Math.hypot(dx,dy)||1,bend=Math.min(70,len*.28);
 const d=`M${from.x} ${from.y} Q${mx-dy/len*bend} ${my+dx/len*bend} ${to.x} ${to.y}`;
 svg.querySelector('.trail').setAttribute('d',d);const line=svg.querySelector('.line');line.setAttribute('d',d);
 const L=line.getTotalLength();line.style.strokeDasharray=L;line.style.strokeDashoffset=L;line.getBoundingClientRect();line.style.strokeDashoffset=0;
}
// Punto del borde de un rectángulo en la dirección de p, separado `out` px.
function edge(b,p,out){
 const cx=b.x+b.w/2,cy=b.y+b.h/2,dx=p.x-cx,dy=p.y-cy,k=Math.min(Math.abs((b.w/2)/(dx||1e-9)),Math.abs((b.h/2)/(dy||1e-9)));
 const n=Math.hypot(dx,dy)||1;return {x:cx+dx*k+dx/n*out,y:cy+dy*k+dy/n*out};
}
// Primera vez: espera a que la ventana se vea (con --bandeja nace oculta).
function maybeTour(){
 if(state.tour)return;
 const go=()=>setTimeout(()=>{if(!state.tour&&!$('modal').open)installLang?startTour():chooseLanguage()},700);
 if(document.visibilityState==='visible')go();
 else document.addEventListener('visibilitychange',function v(){if(document.visibilityState==='visible'){document.removeEventListener('visibilitychange',v);go()}});
}
// Primera vez, antes del tutorial: elegir idioma (salvo que ya se eligió en el instalador). Cerrar sin elegir deja el actual y sigue igual.
function chooseLanguage(){
 const sys=navigator.language.slice(0,2);
 dialog('Idioma · Language · 语言',...languageNames.map(([id,name])=>button(name,()=>{state.lang=id;language();$('modal').close()},id===sys?'accent':'quiet')));
 $('modal').addEventListener('close',startTour,{once:true});
}
