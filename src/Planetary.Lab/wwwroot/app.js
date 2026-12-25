const canvas = document.querySelector('#globe');
const ctx = canvas.getContext('2d');
let state, running = false, busy = false, yaw = -0.2, pitch = 0.1, zoom = 0.85, dragging;
const play = document.querySelector('#play');
const stats = document.querySelector('#stats');

async function request(path, body) {
  const response = await fetch(path, body === undefined ? {} : {
    method: 'POST', headers: {'Content-Type':'application/json'}, body: JSON.stringify(body)
  });
  if (!response.ok) throw new Error(await response.text());
  return response.json();
}
function accept(next) {
  state = next;
  const entries = [
    ['Физическое время', `${(state.seconds / 3600).toFixed(2)} ч`],
    ['Сетка', `${state.width} × ${state.height}`],
    ['Масса', `${state.massKg.toExponential(5)} кг`],
    ['Ошибка массы', state.relativeMassError.toExponential(2)],
    ['Минимум / максимум', `${state.minimum.toFixed(5)} / ${state.maximum.toFixed(5)}`],
    ['Расчёт последнего шага', `${state.lastStepMilliseconds.toFixed(3)} мс`]
  ];
  stats.replaceChildren(...entries.flatMap(([key,value]) => {
    const dt=document.createElement('dt'), dd=document.createElement('dd');
    dt.textContent=key; dd.textContent=value; return [dt,dd];
  }));
  draw();
}
function project(lon, lat) {
  const x = Math.cos(lat)*Math.sin(lon+yaw), z = Math.cos(lat)*Math.cos(lon+yaw), y=Math.sin(lat);
  return [x, y*Math.cos(pitch)-z*Math.sin(pitch), z*Math.cos(pitch)+y*Math.sin(pitch)];
}
function draw() {
  const w=canvas.clientWidth,h=canvas.clientHeight,dpr=devicePixelRatio;
  canvas.width=Math.round(w*dpr); canvas.height=Math.round(h*dpr); ctx.scale(dpr,dpr);
  ctx.clearRect(0,0,w,h);
  if (!state) return;
  const radius=Math.min(w,h)*0.46*zoom,cx=w/2,cy=h/2;
  ctx.fillStyle='#163958';ctx.beginPath();ctx.arc(cx,cy,radius,0,Math.PI*2);ctx.fill();
  const showGrid=document.querySelector('#grid').checked;
  for(let y=0;y<state.height;y++) for(let x=0;x<state.width;x++) {
    const lon0=-Math.PI+x*2*Math.PI/state.width,lon1=lon0+2*Math.PI/state.width;
    const lat0=Math.asin(-1+2*y/state.height),lat1=Math.asin(-1+2*(y+1)/state.height);
    const corners=[[lon0,lat0],[lon1,lat0],[lon1,lat1],[lon0,lat1]].map(([lon,lat])=>project(lon,lat));
    // Hide polygons crossing the silhouette; the dark sphere fills their narrow gaps.
    if(corners.some(p=>p[2]<0)) continue;
    const value=Math.max(0,Math.min(1,state.values[y*state.width+x]));
    ctx.fillStyle=`hsl(${210-165*value} ${55+25*value}% ${21+44*value}%)`;
    ctx.beginPath();corners.forEach((p,i)=>i?ctx.lineTo(cx+p[0]*radius,cy-p[1]*radius):ctx.moveTo(cx+p[0]*radius,cy-p[1]*radius));ctx.closePath();ctx.fill();
    if(showGrid){ctx.strokeStyle='#ffffff12';ctx.lineWidth=.5;ctx.stroke();}
  }
}
async function advance() {
  if(busy) return;busy=true;
  try {accept(await request('/api/step',{seconds:Number(document.querySelector('#delta').value)}));}
  catch(error){document.querySelector('#error').textContent=error.message;running=false;play.textContent='Запустить';}
  finally{busy=false;}
}
play.onclick=()=>{running=!running;play.textContent=running?'Пауза':'Запустить';};
document.querySelector('#step').onclick=advance;
document.querySelector('#reset').onclick=async()=>{
  if(busy)return;running=false;play.textContent='Запустить';busy=true;
  try{accept(await request('/api/reset',{}));document.querySelector('#error').textContent='';}
  catch(error){document.querySelector('#error').textContent=error.message;}
  finally{busy=false;}
};
document.querySelector('#grid').onchange=draw;
canvas.onpointerdown=e=>{dragging=[e.clientX,e.clientY];canvas.setPointerCapture(e.pointerId);};
canvas.onpointermove=e=>{if(!dragging)return;yaw+=(e.clientX-dragging[0])*.006;pitch=Math.max(-1.4,Math.min(1.4,pitch+(e.clientY-dragging[1])*.006));dragging=[e.clientX,e.clientY];draw();};
canvas.onpointerup=canvas.onpointercancel=()=>dragging=null;
canvas.addEventListener('wheel',e=>{e.preventDefault();zoom=Math.max(.4,Math.min(1.7,zoom-e.deltaY*.001));draw();},{passive:false});
window.addEventListener('resize',draw);
setInterval(()=>{if(running)advance();},150);
request('/api/state').then(accept).catch(error=>document.querySelector('#error').textContent=error.message);
