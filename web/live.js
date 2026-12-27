// Localhost only. Stands in for the app: draws a live cat on the page and answers what Tauri would. The app never loads this file.
const cat=document.createElement('canvas'),cx=cat.getContext('2d');cat.id='cat';cat.setAttribute('aria-hidden','true');document.body.append(cat);
let ws,ready=false,on=!!localStorage.welcomed,hot=[0,0],mouse=null,kind='Arrow',look='',size=1;
const send=m=>{if(ws&&ws.readyState===1)ws.send(m)},ev=(n,v=0,f=0)=>send(`e ${n} ${v} ${f}`);
const kinds={text:'IBeam',pointer:'Hand','nwse-resize':'SizeNWSE','ew-resize':'SizeWE',move:'SizeAll','not-allowed':'No',wait:'Wait',progress:'AppStarting',help:'Help',crosshair:'Cross','zoom-in':'ZoomIn','zoom-out':'ZoomOut'};
const show=()=>document.body.classList.toggle('cat',!!(ready&&mouse&&on));
const place=()=>{if(mouse)cat.style.transform=`translate(${mouse.x-hot[0]/devicePixelRatio}px,${mouse.y-hot[1]/devicePixelRatio}px)`};
function pos(){const m=mouse||{x:innerWidth/2,y:innerHeight/2},f=n=>(n/size).toFixed(2);send(`m ${f(m.x)} ${f(m.y)} ${f(m.x)} ${f(m.y)} ${f(innerWidth-m.x)} ${f(innerHeight-m.y)} ${kind}`)}
function connect(){
  ws=new WebSocket(`ws://${location.host}/live`);ws.binaryType='arraybuffer';
  ws.onopen=()=>{if(look)send('l '+look);send('s '+(size*devicePixelRatio).toFixed(3));pos()};
  ws.onmessage=e=>{
    const [w,h,x,y]=new Int32Array(e.data,0,4);if(cat.width!==w||cat.height!==h){cat.width=w;cat.height=h;cat.style.width=w/devicePixelRatio+'px'}
    cx.putImageData(new ImageData(new Uint8ClampedArray(e.data,20),w),0,0);hot=[x,y];place();if(!ready){ready=true;show()}requestAnimationFrame(()=>send('a'));
  };
  ws.onclose=()=>{ready=false;show();setTimeout(connect,1000)};
}
addEventListener('pointermove',e=>{mouse={x:e.clientX,y:e.clientY};const b=e.buttons?null:e.target.closest?.('button,input');kind=b?kinds[b.style.cursor]||'Hand':e.target.closest?.('h2,p,span')?'IBeam':'Arrow';place();pos();show()},{passive:true});
document.documentElement.addEventListener('pointerleave',()=>{mouse=null;show()});
const names=['Left','Middle','Right'];
addEventListener('mousedown',e=>names[e.button]&&ev(names[e.button]+'Down'));addEventListener('mouseup',e=>names[e.button]&&ev(names[e.button]+'Up'));
addEventListener('wheel',e=>e.deltaY&&ev('Scroll',e.deltaY<0?1:-1,+e.ctrlKey),{passive:true});
addEventListener('visibilitychange',()=>send('v '+(document.hidden?0:1)));addEventListener('resize',pos);
connect();

const pause=ms=>new Promise(r=>setTimeout(r,ms)),fake=new URLSearchParams(location.search).get('update');   // ?update=1 plays the update screen, ?update=fail one that breaks off
export const host={
  sheet:q=>'/sheet?'+q,clips:()=>fetch('/clips').then(r=>r.json()),
  info:async()=>({version:'0.0.0',welcomed:!!localStorage.welcomed,on,startup:!!localStorage.startup,look:await (await fetch('/look')).text()}),
  wear:l=>{look=l;const s=+(/size=([\d.]+)/.exec(l)||[,1])[1];send('l '+l);if(s!==size){size=s;send('s '+(size*devicePixelRatio).toFixed(3));pos()}},
  save:async()=>send('w'),on:async v=>{on=v;show()},startup:async v=>{v?localStorage.startup=1:delete localStorage.startup},
  welcomed:async()=>{localStorage.welcomed=1},restore:async()=>{on=false;show()},check:async()=>{await pause(500);return fake?'1.0.9':null},
  install:async f=>{for(let p=0;p<=1;p+=.05){await pause(120);f(p);if(fake==='fail'&&p>.4)throw 0}},
};
