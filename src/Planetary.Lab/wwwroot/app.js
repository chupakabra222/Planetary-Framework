const canvas = document.querySelector('#globe');
const ctx = canvas.getContext('2d');
let state, running = false, busy = false, yaw = -0.2, pitch = 0.1, zoom = 0.85, dragging;
const play = document.querySelector('#play');
const stats = document.querySelector('#stats');
const layerMode = !location.pathname.endsWith('tracer.html');
const api = layerMode ? '/api/layer' : '/api';
for (const id of ['depth','gravity','rotation','amplitude']) {
  const input = document.getElementById(id);
  if(input) input.oninput=()=>document.getElementById(id+'Value').textContent=input.value;
}
function parameters() {
  return {depthMeters:Number(document.querySelector('#depth').value),
    gravity:Number(document.querySelector('#gravity').value),
    rotationHours:document.querySelector('#noRotation').checked?0:Number(document.querySelector('#rotation').value),
    perturbationMeters:Number(document.querySelector('#amplitude').value)};
}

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
    [layerMode?'Макс. скорость':'Масса', layerMode?`${state.maximumSpeed.toFixed(3)} м/с`:`${state.massKg.toExponential(5)} кг`],
    ['Ошибка массы', state.relativeMassError.toExponential(2)],
    ['Минимум / максимум', `${state.minimum.toFixed(5)} / ${state.maximum.toFixed(5)}`],
    ['Расчёт последнего шага', `${state.lastStepMilliseconds.toFixed(3)} мс`]
  ];
  if(layerMode) entries.push(['Дрейф энергии',state.relativeEnergyError.toExponential(3)],['Подшаги',String(state.substeps)]);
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
    const i=y*state.width+x;
    const speedField=layerMode&&document.querySelector('#field').value==='speed';
    let value=state.values[i];
    if(layerMode) value=speedField?Math.hypot(state.east[i],state.north[i])/Math.max(.01,Math.sqrt(state.parameters.gravity/state.parameters.depthMeters)*state.parameters.perturbationMeters):.5+.5*value/Math.max(1,state.parameters.perturbationMeters);
    value=Math.max(0,Math.min(1,value));
    ctx.fillStyle=`hsl(${210-165*value} ${55+25*value}% ${21+44*value}%)`;
    ctx.beginPath();corners.forEach((p,i)=>i?ctx.lineTo(cx+p[0]*radius,cy-p[1]*radius):ctx.moveTo(cx+p[0]*radius,cy-p[1]*radius));ctx.closePath();ctx.fill();
    if(showGrid){ctx.strokeStyle='#ffffff12';ctx.lineWidth=.5;ctx.stroke();}
  }
  if(layerMode&&document.querySelector('#arrows').checked) {
    ctx.strokeStyle='#f4f9ffb0';ctx.lineWidth=1;
    for(let y=1;y<state.height;y+=3)for(let x=0;x<state.width;x+=3){
      const lat=Math.asin(-1+2*(y+.5)/state.height),lon=-Math.PI+(x+.5)*2*Math.PI/state.width;
      const p=project(lon,lat);if(p[2]<.15)continue;
      const i=y*state.width+x,u=state.east[i],v=state.north[i],speed=Math.hypot(u,v);if(speed<.001)continue;
      const q=project(lon+.02*u/speed/Math.cos(lat),lat+.02*v/speed);
      const sx=cx+p[0]*radius,sy=cy-p[1]*radius,dx=(q[0]-p[0])*radius,dy=-(q[1]-p[1])*radius;
      ctx.beginPath();ctx.moveTo(sx,sy);ctx.lineTo(sx+dx,sy+dy);
      ctx.lineTo(sx+dx*.6-dy*.3,sy+dy*.6+dx*.3);ctx.moveTo(sx+dx,sy+dy);
      ctx.lineTo(sx+dx*.6+dy*.3,sy+dy*.6-dx*.3);ctx.stroke();
    }
  }
  if(layerMode)document.querySelector('#legend').textContent=document.querySelector('#field').value==='speed'?'Скорость: 0 → масштаб начального возмущения':'Толщина: −A → 0 → +A м (A — начальное возмущение)';
}
async function advance() {
  if(busy) return;busy=true;
  try {accept(await request(api+'/step',{seconds:Number(document.querySelector('#delta').value)}));}
  catch(error){document.querySelector('#error').textContent=error.message;running=false;play.textContent='Запустить';}
  finally{busy=false;}
}
play.onclick=()=>{running=!running;play.textContent=running?'Пауза':'Запустить';};
document.querySelector('#step').onclick=advance;
document.querySelector('#reset').onclick=async()=>{
  if(busy)return;running=false;play.textContent='Запустить';busy=true;
  try{accept(await request(api+'/reset',layerMode?parameters():{}));document.querySelector('#error').textContent='';}
  catch(error){document.querySelector('#error').textContent=error.message;}
  finally{busy=false;}
};
document.querySelector('#grid').onchange=draw;
if(layerMode){document.querySelector('#field').onchange=draw;document.querySelector('#arrows').onchange=draw;}
canvas.onpointerdown=e=>{dragging=[e.clientX,e.clientY];canvas.setPointerCapture(e.pointerId);};
canvas.onpointermove=e=>{if(!dragging)return;yaw+=(e.clientX-dragging[0])*.006;pitch=Math.max(-1.4,Math.min(1.4,pitch+(e.clientY-dragging[1])*.006));dragging=[e.clientX,e.clientY];draw();};
canvas.onpointerup=canvas.onpointercancel=()=>dragging=null;
canvas.addEventListener('wheel',e=>{e.preventDefault();zoom=Math.max(.4,Math.min(1.7,zoom-e.deltaY*.001));draw();},{passive:false});
window.addEventListener('resize',draw);
setInterval(()=>{if(running)advance();},150);
request(api+'/state').then(accept).catch(error=>document.querySelector('#error').textContent=error.message);
