// The app's one window: introduction, cursor page, settings and the update screen. Every picture of him is a sheet of
// frames drawn by the cat program itself, so what you see here is exactly what walks around on the desktop.
const $=s=>document.querySelector(s),$$=s=>[...document.querySelectorAll(s)],still=matchMedia('(prefers-reduced-motion:reduce)').matches;
const T=window.__TAURI__;
/** What the page needs from outside. The app answers through Tauri; localhost has its own small version. */
const host=T?{
  sheet:q=>`http://cat.localhost/sheet?${q}`,clips:()=>fetch('http://cat.localhost/clips').then(r=>r.json()),
  info:()=>T.core.invoke('info'),save:look=>T.core.invoke('save',{look}),on:on=>T.core.invoke('set_on',{on}),startup:on=>T.core.invoke('set_startup',{on}),
  welcomed:()=>T.core.invoke('welcomed'),restore:()=>T.core.invoke('restore'),check:()=>T.core.invoke('check'),
  install:f=>{const c=new T.core.Channel();c.onmessage=f;return T.core.invoke('install',{progress:c})},ready:()=>T.core.invoke('ready'),
}:(await import('./live.js')).host;

/* ---------- characters: each has a fixed look and a portrait ---------- */
const cats=[{name:'Mumu (Mufasa)',icon:'mumu.webp',look:{coat:'ginger',eyes:'gold',fluff:1.35,belly:1.05}}];
const isCat=(c,l)=>Object.entries(c.look).every(([k,v])=>l[k]===v);

/* ---------- settings: `look` is the file the desktop cat follows, `sys` belongs to Windows ---------- */
const base={size:1,tip:'arrow',see:'text',...cats[0].look,bounce:1,tail:1,nap:1.5,effects:1,outline:'#fafaf6'};
let look={...base};const sys={on:0,startup:0};
const text=l=>Object.entries(l).map(e=>e.join('=')).join(';');
const parse=t=>{const l={...base};for(const r of t.split('\n')){const [k,v]=r.trim().split('=');if(k in base&&v!=='')l[k]=typeof base[k]==='number'?+v:v}return l};
const onoff=[[1,'On'],[0,'Off']];
const row={
  on:['on','Pointer','text',[[1,'Mumu'],[0,'Normal']]],
  size:['size','Size','text',[[.375,'XS','Extra small'],[.75,'S','Small'],[1,'M','Medium'],[1.4,'L','Large'],[1.9,'XL','Majestic']]],
  tip:['tip','Tip','text',[['arrow','Arrow'],['dot','Dot'],['none','None']]],
  see:['see','Fades','text',[['off','Never'],['text','Over text'],['always','Always']]],
  bounce:['bounce','Step','range',[.3,2]],tail:['tail','Tail','range',[0,2.5]],
  nap:['nap','Idles after','text',[[1.5,'1.5 s'],[10,'10 s'],[60,'1 min'],[0,'Never']]],
  effects:['effects','Effects','text',onoff],
  startup:['startup','Autostart','text',onoff]};
const rows={setup:[row.size,row.nap,row.startup],cursor:[row.on,row.size,row.tip,row.see],animation:[row.bounce,row.tail,row.nap,row.effects],app:[row.startup]};
for(const [part,list] of Object.entries(rows))for(const [key,name,type,opts] of list){
  const r=document.createElement('div'),box=document.createElement('div'),id=`${part}-${key}`;r.className='row';box.className=type;r.innerHTML=`<span id="${id}">${name}</span>`;r.append(box);$('#'+part).append(r);
  if(type==='range'){box.innerHTML=`<input type="range" data-key="${key}" min="${opts[0]}" max="${opts[1]}" step="0.01" aria-labelledby="${id}">`;box.firstChild.oninput=e=>set(key,+e.target.value);continue}
  box.role='group';box.setAttribute('aria-labelledby',id);
  for(const [v,label,full] of opts){const b=document.createElement('button');b.dataset.key=key;b.dataset.value=v;b.textContent=label;if(full)b.setAttribute('aria-label',full);b.onclick=()=>set(key,v);box.append(b)}
}
function reflect(){
  const now=k=>k in sys?+sys[k]:look[k];
  $$('button[data-key]').forEach(b=>b.setAttribute('aria-pressed',b.dataset.value===String(now(b.dataset.key))));$$('input[data-key]').forEach(i=>i.value=look[i.dataset.key]);
  cats.forEach(c=>c.b.setAttribute('aria-pressed',isCat(c,look)));
}
let saveT=0;
function wear(l,save){
  look=l;reflect();host.wear?.(text(look));
  if(save){clearTimeout(saveT);saveT=setTimeout(()=>{saveT=0;host.save(text(look)).catch(()=>say('That setting could not be saved.'))},150)}
  clearTimeout(sheetT);sheetT=setTimeout(dress,120);
}
async function set(k,v){
  if(!(k in sys)){wear({...look,[k]:v},true);if(k==='bounce')play('walk',1800);if(k==='effects')play('right');return}
  const was=sys[k];sys[k]=v;reflect();
  try{await host[k](!!v)}catch{sys[k]=was;reflect();say(k==='on'?'He did not start. Try again.':'Windows did not allow that change.')}
}
$('#reset').onclick=()=>{wear({...base,...(cats.find(c=>isCat(c,look))||cats[0]).look,outline:look.outline},true);say('Settings are back to how they came.')};   // the outline is chosen in the tray, so it stays
$('#restore').onclick=async()=>{try{await host.restore();sys.on=0;reflect();say('The normal pointer is back.')}catch{say('That did not work. Signing out of Windows also brings it back.')}};
/** The tray and the shortcut change things too, so look again now and then while this window is in front. */
async function sync(){
  if(saveT||document.hidden)return;let i;try{i=await host.info()}catch{return}
  if(saveT)return;sys.on=+i.on;sys.startup=+i.startup;const l=parse(i.look),own=cats.some(c=>isCat(c,l));if(text(l)!==text(look)||!own)wear(own?l:{...l,...cats[0].look},!own);else reflect();return i;
}

/* ---------- pages ---------- */
let at='',sayT;
const say=t=>{$('#status').textContent=t;clearTimeout(sayT);if(t)sayT=setTimeout(()=>$('#status').textContent='',6000)};
function go(to,quiet){
  if(at===to)return;const first=!at;at=to;
  const swap=()=>{
    document.body.dataset.at=to;$$('section').forEach(s=>s.hidden=s.dataset.view!==to);$$('#nav button').forEach(b=>b.dataset.go===to?b.setAttribute('aria-current','page'):b.removeAttribute('aria-current'));
    shut();say('');once=null;open(to==='try'?'Try':tab==='Try'?'Mouse':tab);if(!first&&!quiet)$(`section[data-view=${to}] h2`)?.focus();
  };
  if(document.startViewTransition&&!first&&!still)document.startViewTransition(swap);else swap();
}
$$('[data-go]').forEach(b=>b.onclick=()=>go(b.dataset.go));
$('#wake').onclick=async()=>{
  const b=$('#wake');b.disabled=true;$('#meet-error').textContent='';
  try{await host.on(true);sys.on=1;reflect();play('wake');await new Promise(r=>setTimeout(r,still?0:1000));go('try')}
  catch{$('#meet-error').textContent='He did not start. Try again.'}finally{b.disabled=false}
};
$('#done').onclick=()=>{host.welcomed();go('cursor')};

/* ---------- his animations ---------- */
const groups={
  Try:[['walk','Move'],['left','Left click'],['right','Right click'],['middle','Middle click'],['drag','Drag'],['scrollup','Scroll'],['sleep','Keep still']],
  Mouse:[['walk','Walk'],['run','Run'],['left','Left click'],['right','Right click'],['middle','Middle click'],['drag','Drag'],['scrollup','Scroll up'],['scrolldown','Scroll down']],
  Idle:[['sleep','Nap'],['loaf','Loaf'],['sploot','Sploot'],['knead','Knead'],['watch','Watch'],['groom','Wash'],['sit','Purr'],['ball','Ball'],['yawn','Yawn'],['wake','Wake up']],
  Pointers:[['text','Text','text'],['link','Link','pointer'],['working','Working','progress'],['busy','Loading','wait'],['help','Help','help'],['precise','Precise','crosshair'],['no','Blocked','not-allowed'],['move','Move','move'],['resize','Resize','nwse-resize'],['widen','Widen','ew-resize'],['zoomin','Zoom in','zoom-in'],['zoomout','Zoom out','zoom-out']],
  Volume:[['volup','Louder'],['voldown','Quieter'],['mute','Mute']]};
const idles=groups.Idle.slice(0,7).map(g=>g[0]),faces={right:1.2,volup:1.2,voldown:1.2,mute:1.2,zoomin:1.57,zoomout:1.57};
const clips={idle:{}},lit={};for(const [id] of Object.values(groups).flat())clips[id]={};
let tab='Mouse',sheetT;
const acts=Object.entries(groups).flatMap(([g,list])=>list.map(([id,name,cursor])=>{
  const b=document.createElement('button'),cv=document.createElement('canvas');b.append(cv,name);if(cursor)b.style.cursor=cursor;$('#acts').append(b);   // hovering shows the real thing: Windows reports that pointer to him
  const a={id,g,name,b,cv,c:cv.getContext('2d'),shown:-1};b.onpointerenter=()=>a.over=true;b.onpointerleave=()=>a.over=false;b.onclick=()=>at==='try'?play(id):watch(a);return a;
}));
for(const g of Object.keys(groups).slice(1)){const b=document.createElement('button');b.textContent=g;b.dataset.tab=g;b.onclick=()=>open(g);$('#tabs').append(b)}
function open(g){tab=g;$$('[data-tab]').forEach(b=>b.setAttribute('aria-pressed',b.dataset.tab===g));acts.forEach(a=>a.b.hidden=a.g!==g);$('#acts').style.setProperty('--n',Math.max(7,groups[g].length));fit();dress()}

/* sheets are drawn on demand, once per look */
const worn=()=>text(Object.fromEntries(Object.entries(look).filter(([k])=>!['size','nap','tip','see'].includes(k))));
async function sheet(id,q,t){const im=new Image();im.crossOrigin='anonymous';im.src=host.sheet(`id=${id}&${q}&look=${encodeURIComponent(t)}`);try{await im.decode();return im}catch{return null}}
async function need(id){
  const c=clips[id],t=worn();if(!c.frames||c.worn===t||c.asked===t)return;c.asked=t;
  const im=await sheet(id,`yaw=${faces[id]||2.3}&w=240`,t);if(c.asked!==t)return;c.asked=null;if(im){c.im=im;c.worn=t;acts.forEach(a=>a.id===id&&(a.shown=-1))}
}
function dress(){if(!at)return;if(film&&film.worn!==worn())reel();if(document.body.dataset.at==='try'||at==='cursor'||at==='settings')for(const a of acts)if(a.g===tab)need(a.id)}
const cell=(im,f)=>{const w=im.width/6,h=w*5/6;return [f%6*w,Math.floor(f/6)*h,w,h]};

/* ---------- the big one: does what your mouse does, then something quiet of his own ---------- */
let once=null,moved=-9e9,last=performance.now(),idle='',idleTill=0,down=null,shown='',from=0;
const done=new Set();
const play=(id,ms)=>{once={id,till:performance.now()+(ms||(clips[id].secs||1)*1000)};from=performance.now()};
function did(id,ms=900){
  lit[id]=performance.now()+ms;if(at!=='try'||!sys.on||done.has(id))return;
  done.add(id);acts.forEach(a=>a.g==='Try'&&a.id===id&&a.b.classList.add('done'));$('#tried').textContent=done.size<7?`${done.size} of 7`:'That is everything. There is more to see inside.';
}
function pick(t){
  if(once&&t<once.till)return once.id;
  if(at==='meet'||at==='update')return at==='meet'?'sleep':'run';
  if(!sys.on)return 'sleep';                                 // the normal pointer is in use, so he has the day off
  if(down&&down.far)return 'drag';if(t-moved<250)return 'walk';
  if(!look.nap||t-last<look.nap*1000)return 'idle';
  if(t>idleTill){const n=idles.filter(i=>i!==idle);idle=done.has('sleep')||at!=='try'?n[Math.floor(Math.random()*n.length)]:'sleep';idleTill=t+12000+Math.random()*8000}
  did(at==='try'?'sleep':idle,120);return idle;
}
const work=document.createElement('canvas'),wc=work.getContext('2d',{willReadFrequently:true});let lastT=0,frameNo=-1,frameIm;
function loop(t){
  requestAnimationFrame(loop);if(t-lastT<30)return;lastT=t;                 // 30 a second is plenty for a window that mostly sits still
  for(const a of acts){
    const c=clips[a.id],on=lit[a.id]>t;if(on!==a.on){a.on=on;a.b.classList.toggle('on',on)}
    if(!c.im||a.b.hidden||!a.cv.width)continue;const run=(on||a.over)&&!still;if(run&&!a.from)a.from=t;if(!run)a.from=0;
    const f=run?Math.floor((t-a.from)/1000/c.secs*c.frames)%c.frames:c.at;if(f===a.shown)continue;a.shown=f;
    const [x,y,w,h]=cell(c.im,f);a.c.clearRect(0,0,a.cv.width,a.cv.height);a.c.imageSmoothingQuality='high';a.c.drawImage(c.im,x+w*.1,y+h*.055,w*.8,w*.8*11/13,0,0,a.cv.width,a.cv.height);
  }
  $('[data-tab=Idle]').classList.toggle('on',tab!=='Idle'&&acts.some(a=>a.g==='Idle'&&a.on));
  if(film)return reelFrame(t);
  const id=pick(t);need(id);let c=clips[id];if(id!==shown){if(!c.im&&shown)c=clips[shown];else{shown=id;if(!once||once.id!==id)from=t}}
  if(!c.im||!type)return;const f=still?c.at:Math.floor((t-from)/1000/c.secs*c.frames)%c.frames;
  if((f===frameNo&&c.im===frameIm&&!moving)||t-drawn<(document.hasFocus()?48:120))return;frameNo=f;frameIm=c.im;
  const [x,y,w,h]=cell(c.im,f);work.width=w;work.height=h;wc.drawImage(c.im,x,y,w,h,0,0,w,h);ascii(work,wc.getImageData(0,0,w,h).data,w,h,2.85*w/600);
}

/* ---------- one animation, large, frame by frame ---------- */
let film=null;
function watch(a){
  const c=clips[a.id];if(!c.frames)return;if(film)film.a.b.removeAttribute('aria-current');
  film={a,c,at:0,shown:-1,playing:!still,speed:1,yaw:faces[a.id]||2.3,bones:0,t:performance.now()};a.b.setAttribute('aria-current','true');
  $('#film').hidden=false;$('#status').hidden=true;$('#fname').textContent=a.name;$('#frame').max=c.frames-1;$('#turn').value=film.yaw;tools();reel();
}
function reelFrame(t){
  const f=film;if(f.im&&!f.live&&f.playing)f.at=(f.at+Math.min(.1,(t-f.t)/1000)*f.speed*f.c.frames/f.c.secs)%f.c.frames;f.t=t;
  const i=Math.floor(f.at),src=f.live||f.im;if(!src||(i===f.shown&&src===f.src))return;f.shown=i;f.src=src;
  const [x,y,w,h]=f.live?[0,0,600,500]:cell(src,i),W=art.width,H=art.height,k=Math.min(W/w,H/h)*1.15;ac.clearRect(0,0,W,H);ac.imageSmoothingQuality='high';ac.drawImage(src,x,y,w,h,(W-w*k)/2,(H-h*k)/2,w*k,h*k);
  $('#frame').value=i;$('#fcount').textContent=`${i+1}/${f.c.frames}`;
}
function tools(){$('#play').textContent=film.playing?'Pause':'Play';$('#bones').setAttribute('aria-pressed',!!film.bones);$$('[data-speed]').forEach(b=>b.setAttribute('aria-pressed',+b.dataset.speed===film.speed))}
async function reel(){const f=film,n=f.n=(f.n||0)+1,t=f.worn=worn(),im=await sheet(f.a.id,`yaw=${f.yaw}&w=600&bones=${f.bones}`,t);if(film===f&&f.n===n&&im){f.im=im;f.live=null}}
async function turn(){   // shows the current frame straight away, then loads the rest
  const f=film;f.n=(f.n||0)+1;if(f.busy)return;f.busy=true;
  for(let y;y!==f.yaw&&film===f;){y=f.yaw;const im=await sheet(f.a.id,`yaw=${y}&w=600&bones=${f.bones}&only=${Math.floor(f.at)}`,worn());if(im)f.live=im}
  f.busy=false;if(film===f)reel();
}
function shut(){if(!film)return;film.a.b.removeAttribute('aria-current');film=null;frameNo=-1;ac.clearRect(0,0,art.width,art.height);$('#film').hidden=true;$('#status').hidden=false}
$('#play').onclick=()=>{film.playing=!film.playing;tools()};$('#shut').onclick=shut;
$('#frame').oninput=e=>{film.playing=false;film.at=+e.target.value;tools()};
$('#turn').oninput=e=>{film.yaw=+e.target.value;turn()};
$$('[data-speed]').forEach(b=>b.onclick=()=>{film.speed=+b.dataset.speed;tools()});
$('#bones').onclick=()=>{film.bones=1-film.bones;tools();reel()};

/* ---------- your mouse ---------- */
const act=()=>{last=performance.now();idleTill=0};
let mx=0,my=0;
addEventListener('pointermove',e=>{
  if(e.clientX===mx&&e.clientY===my)return;mx=e.clientX;my=e.clientY;act();
  if(!down){moved=last;did('walk',250)}else if(down.far||Math.hypot(mx-down.x,my-down.y)>8){down.far=true;did('drag',300)}
},{passive:true});
const buttons=['left','middle','right'];
addEventListener('mousedown',e=>{const id=buttons[e.button];if(!id)return;act();did(id);if(!film)play(id);if(!e.button)down={x:e.clientX,y:e.clientY};if(e.button===1)e.preventDefault()});
addEventListener('mouseup',e=>{if(!e.button)down=null});addEventListener('blur',()=>down=null);
addEventListener('contextmenu',e=>e.preventDefault());
addEventListener('wheel',e=>{if(!e.deltaY)return;act();const id=e.deltaY<0?'scrollup':'scrolldown';did(at==='try'?'scrollup':id);if(!film)play(id,700)},{passive:true});
addEventListener('keydown',e=>{if(e.key==='Escape')shut()});

/* ---------- colour: soft gradients broken up by noise, each painted once ---------- */
const rgb=h=>[1,3,5].map(i=>parseInt(h.substr(i,2),16));
function grain(cv,w,h,a,b,shape,rough){
  if(!w||!h)return cv;cv.width=w;cv.height=h;const c=cv.getContext('2d'),im=c.createImageData(w,h),d=im.data;a=rgb(a);b=rgb(b);
  for(let y=0,o=0;y<h;y++)for(let x=0;x<w;x++,o+=4){const g=shape(x/w,y/h),t=g+(Math.random()+Math.random()-1)*rough*(.17+g);for(let i=0;i<3;i++)d[o+i]=a[i]+(b[i]-a[i])*t;d[o+3]=255}
  c.putImageData(im,0,0);return cv;
}
const sky=$('#sky'),paint=()=>grain(sky,sky.clientWidth,sky.clientHeight,'#edf3f4','#a8cbd6',(x,y)=>{const q=Math.max(0,1-Math.hypot((x-.56)/.78,(y-.46)/.72));return q*q*(3-2*q)},.3);
for(const c of cats){
  const b=c.b=document.createElement('button'),cv=grain(document.createElement('canvas'),176,176,'#d5e5ea','#a8cbd6',(x,y)=>y,.3),im=new Image();
  im.onload=()=>{const g=cv.getContext('2d');g.imageSmoothingQuality='high';g.drawImage(im,0,0,176,176)};im.src=c.icon;b.append(cv,c.name);b.onclick=()=>wear({...look,...c.look},true);$('#cats').append(b);
}

/* ---------- each frame again, large, in Poppins characters and his own colours ---------- */
const art=$('#ascii'),ac=art.getContext('2d'),ramp=[...' .:;+*oa%#@'];
let type=null,zoom=1,cw=0,ch=0,cen=null,dark=.35,drawn=0,moving=false;
function glyphs(){
  const d=devicePixelRatio;if(!art.clientWidth||!art.clientHeight)return;art.width=art.clientWidth*d;art.height=art.clientHeight*d;zoom=Math.min(art.width/135,art.height/118);
  const u=Math.min(9,5+zoom/d*.35);cw=Math.round(u*d);ch=Math.round(u*1.17*d);type=document.createElement('canvas');type.width=cw*ramp.length;type.height=ch;
  const c=type.getContext('2d');c.font=`500 ${u*1.4*d}px Poppins`;c.textAlign='center';c.textBaseline='middle';c.fillStyle='#12303a';ramp.forEach((g,i)=>c.fillText(g,(i+.5)*cw,ch*.54));
  fit();frameNo=-1;drawn=0;if(film)film.shown=-1;
}
const fit=()=>acts.forEach(a=>{const w=Math.round(a.cv.clientWidth*devicePixelRatio);if(a.b.hidden||!w||w===a.cv.width)return;a.cv.width=w;a.cv.height=Math.round(w*11/13);a.shown=-1});
const shade=(px,o)=>1-(px[o]*.3+px[o+1]*.59+px[o+2]*.11)/255;
function ascii(src,px,w,h,s){                              // s: frame pixels per cat unit
  let l=w,r=0,t=h,b=0,sum=0,n=0;
  for(let y=0;y<h;y+=3)for(let x=0;x<w;x+=3){const o=(y*w+x)*4;if(px[o+3]>200){if(x<l)l=x;if(x>r)r=x;if(y<t)t=y;if(y>b)b=y;sum+=shade(px,o);n++}}
  if(!n)return;drawn=performance.now();dark+=(sum/n-dark)*.3;            // exposure follows the coat, so black and white cats keep their detail
  const to=[(l+r)/2/s,(t+b)/2/s];moving=!!cen&&Math.hypot(to[0]-cen[0],to[1]-cen[1])>.4;cen=cen?cen.map((c,i)=>c+(to[i]-c)*.25):to;
  const W=art.width,H=art.height,ux=cw/zoom*s,uy=ch/zoom*s,cols=Math.floor(W/cw),rows=Math.floor(H/ch),st=Math.max(1,Math.floor(ux/2)),X=cen[0]*s-cols/2*ux,Y=cen[1]*s-rows/2*uy,gain=.43/Math.max(.05,dark);
  ac.clearRect(0,0,W,H);
  for(let j=0;j<rows;j++)for(let i=0;i<cols;i++){
    const x0=X+i*ux,y0=Y+j*uy;if(x0>r||y0>b||x0+ux<l||y0+uy<t)continue;let sum=0,n=0,solid=0;
    for(let y=Math.round(y0);y<y0+uy;y+=st)for(let x=Math.round(x0);x<x0+ux;x+=st){n++;if(x<0||y<0||x>=w||y>=h)continue;const o=(y*w+x)*4;if(px[o+3]>200){solid++;sum+=shade(px,o)}}   // solid pixels only, so no shadow
    const v=n?Math.min(1,sum/n*gain):0,g=Math.max(solid*2>n?2:0,Math.round(v*v*(3-2*v)*(ramp.length-1)));if(g)ac.drawImage(type,g*cw,0,cw,ch,i*cw,j*ch,cw,ch);
  }
  ac.globalCompositeOperation='source-in';ac.drawImage(src,X,Y,cols*ux,rows*uy,0,0,cols*cw,rows*ch);
  ac.globalCompositeOperation='source-atop';ac.globalAlpha=Math.min(.7,Math.max(.04,.8-2*dark));ac.fillStyle='#12303a';ac.fillRect(0,0,W,H);ac.globalAlpha=1;ac.globalCompositeOperation='source-over';
}

/* ---------- updates: found, downloaded and installed without asking ---------- */
async function update(){
  $('#up-failed').hidden=true;$('#bar').hidden=false;$('#up-text').textContent='He will be back in a moment.';bar(0);
  try{await host.install(p=>bar(p))}                         // on success the installer closes this window and opens the new one
  catch{$('#bar').hidden=true;$('#up-text').textContent='The download did not finish. Check your connection.';$('#up-failed').hidden=false}
}
const bar=p=>{$('#bar i').style.transform=`scaleX(${p})`;$('#bar').setAttribute('aria-valuenow',Math.round(p*100))};
async function check(asked){
  if(asked)$('#check').textContent='Checking';let v;
  try{v=await host.check()}catch{if(asked){$('#check').textContent='Check now';say('GitHub could not be reached. He will try again later.')}return}
  $('#check').textContent=asked&&!v?'Up to date':'Check now';if(!v)return;
  back=at;$('#up-title').textContent=`Updating to ${v}`;go('update');update();
}
let back='cursor';
$('#check').onclick=()=>check(true);$('#again').onclick=update;$('#later').onclick=()=>go(back);

/* ---------- start ---------- */
if(T){const w=T.window.getCurrentWindow();$('#win').hidden=false;$('#min').onclick=()=>w.minimize();$('#close').onclick=()=>w.close();T.event.listen('check',()=>check())}
reflect();const i=await sync();$('#version').textContent=i?i.version:'';
host.clips().then(l=>{for(const c of l)if(clips[c.id])Object.assign(clips[c.id],c);dress()}).catch(()=>say('His pictures did not load. Restart the app.'));
go(new URLSearchParams(location.search).get('page')||(i&&i.welcomed?'cursor':'meet'),true);paint();if(i?.updated)say(`Updated to ${i.version}`);
await document.fonts.load('500 12px Poppins');glyphs();requestAnimationFrame(loop);host.ready?.();
let settle;new ResizeObserver(()=>{glyphs();clearTimeout(settle);settle=setTimeout(paint,120)}).observe(art);
addEventListener('focus',sync);setInterval(()=>document.hasFocus()&&sync(),1500);
check();
