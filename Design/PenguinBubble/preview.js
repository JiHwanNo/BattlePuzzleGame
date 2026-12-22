'use strict';
const $ = s => document.querySelector(s);
const canvas = $('#model');
let renderer;
try {
  renderer = new THREE.WebGLRenderer({alpha:true, antialias:true});
} catch (error) {
  $('#err').hidden=false;
  throw error;
}
const scene = new THREE.Scene();
const camera = new THREE.OrthographicCamera(-4,4,2.4,-2.4,0.1,50);
camera.position.set(0,3.2,12);
camera.lookAt(0,1.5,0);
const {PI,sin,cos,max,min} = Math;
const tau=2*PI;
const blue=0x203997, sky=0x309cff, orange=0xff920e, mint=0x08d4bc;
const sphere=new THREE.SphereGeometry(1,64,40);
function group(parent,x=0,y=0,z=0) {
  const obj=new THREE.Group();
  parent.add(obj);
  obj.position.set(x,y,z);
  return obj;
}
function mesh(parent,geometry,color,x=0,y=0,z=0,shine=24) {
  const mat=new THREE.MeshPhongMaterial({color,shininess:shine,specular:0x37374a});
  const m=new THREE.Mesh(geometry,mat);
  parent.add(m);
  m.position.set(x,y,z);
  return m;
}
function oval(parent,color,x,y,z,w,h,d) {
  const o=mesh(parent,sphere,color,x,y,z);
  o.scale.set(w,h,d);
  return o;
}
function dot(parent,x,y,z,w,h,d) {
  const o=oval(parent,0xffffff,x,y,z,w,h,d);
  o.material.emissive.setHex(0xeeeeff);
  return o;
}
scene.add(new THREE.HemisphereLight(0xfffcff,0xb8b0da,1.59));
for(const [x,y,z,power] of [[-4,7,4,2.65],[3,3,-4,2.3],[4,1,5,.88]]) {
  const light=new THREE.DirectionalLight(0xffffff,power);
  light.position.set(x,y,z);
  scene.add(light);
}
const root=group(scene), torso=group(root), head=group(torso,0,1.965,.03);
head.scale.set(1.09,1.035,1.08);
oval(torso,blue,0,.77,0,.705,.735,.615);
oval(torso,0xfffaf6,0,.73,.32,.53,.55,.35);
oval(head,blue,0,0,0,1.2,1.055,1.04);

// 얼굴 무늬가 측면에서도 머리 표면을 따라가게 만든다.
function facePoint(u,v,r=1) {
  return new THREE.Vector3(1.2*r*sin(u)*cos(v),1.055*r*sin(v),1.04*r*cos(u)*cos(v));
}
const points=[],triangles=[];
for(let j=0;j<=32;j++) {
  for(let i=0;i<=96;i++) {
    const x=i/48-1;
    const edge=Math.sqrt(max(0,1-x*x));
    const top=-.35+edge*(.58+.31*(1-Math.exp(-7*Math.abs(x))));
    const v=THREE.MathUtils.lerp(-.35-.91*edge,top,j/32);
    points.push(...facePoint(1.04*x,v,1.006).toArray());
    const k=j*97+i;
    if(i*j)triangles.push(k-98,k-97,k,k-98,k,k-1);
  }
}
const face=new THREE.BufferGeometry();
face.setAttribute('position',new THREE.Float32BufferAttribute(points,3));
face.setIndex(triangles);
face.computeVertexNormals();
mesh(head,face,0xfffbfa);
const eyes=[],feet=[],brows=[];
for(const side of [-1,1]) {
  const eye=group(head,...facePoint(.405*side,-.115,1.012).toArray());
  eye.rotation.order='YXZ';
  eye.rotation.y=.36*side;
  eye.rotation.x=.11;
  oval(eye,0x432310,0,0,0,.171,.231,.064);
  dot(eye,-.038,.084,.058,.049,.052,.018);
  eyes.push(eye);
  const brow=oval(head,0x392118,...facePoint(.403*side,.11,1.04).toArray(),.168,.034,.04);
  brow.rotation.y=.36*side;
  brow.rotation.z=.36*side;
  brows.push(brow);
  const cheek=oval(head,0xffb3b1,...facePoint(.765*side,-.34,1.008).toArray(),.162,.098,.029);
  cheek.rotation.order='YXZ';
  cheek.rotation.y=.69*side;
  cheek.rotation.x=.33;
  const foot=oval(root,orange,.387*side,.135,.18,.307,.15,.375);
  foot.rotation.y=side*.24;
  feet.push(foot);
}
oval(head,orange,0,-.285,1.035,.167,.109,.166);
const jaw=oval(head,0xf07709,0,-.336,1.03,.141,.082,.139);
const glint=dot(head,0,0,0,.285,.128,.038);
const wing=group(torso,-.59,1.07,0);
oval(wing,sky,-.19,-.25,.02,.199,.399,.246).rotation.z=-.63;
const arm=group(torso,.58,1.015,.035);
oval(arm,sky,.125,-.104,.255,.205,.212,.446).rotation.y=.36;
const gun=group(arm,.235,.012,.495);
gun.rotation.order='YXZ';
gun.rotation.y=.06;
gun.scale.setScalar(.87);
function tube(r1,r2,len,z,c){
  const part=mesh(gun,new THREE.CylinderGeometry(r2,r1,len,64,1,true),c,0,0,z);
  part.rotation.x=PI/2;
  part.material.side=THREE.DoubleSide;
}
tube(.14,.287,.55,.275,0x00bfae);
tube(.14,.25,.28,.41,0x006666);
oval(gun,0x003c49,0,0,.27,.15,.15,.01);
oval(gun,0x008778,0,0,.02,.152,.152,.11);
mesh(gun,new THREE.TorusGeometry(.277,.044,20,64),mint,0,0,.55);
const mini=[...document.querySelectorAll('.sizes canvas')].map(c=>c.getContext('2d'));
const ctx=canvas.getContext("2d");
const reference=$("#reference").getContext("2d");

Object.assign(camera,{left:-2.36,right:2.36,top:2.98,bottom:-1.82});
camera.updateProjectionMatrix();
let width,height;
function resize(){
  const ratio=min(devicePixelRatio,2);
  width=canvas.clientWidth; height=canvas.clientHeight;
  canvas.width=width*ratio;canvas.height=height*ratio;
  ctx.setTransform(ratio,0,0,ratio,0,0);
}
new ResizeObserver(resize).observe(canvas);
resize();
const durations={auto:1.4,idle:1.2,walk:.6,attack:1.05,special:1.65};
let mode='auto',playing=true,elapsed=0,angle=PI/4,yaw=angle,drag=null,once=false;
const lengthOf=()=>durations[mode];
function pause(stop){
  playing=!stop;
  $('#play').textContent=playing?'❚❚':'▶';
  $('#play').ariaLabel=playing?'일시정지':'재생';
}
function setMode(value){
  mode=value;
  elapsed=0;
  once=false;
  $('#seek').max=Math.round(lengthOf()*1000);
  document.querySelectorAll('nav button').forEach(b=>b.setAttribute('aria-pressed',b.dataset.mode===mode));
  pause(false);
}
document.querySelectorAll('nav button').forEach(b=>b.onclick=()=>setMode(b.dataset.mode));
$('#play').onclick=()=>pause(playing);
$('#fire').onclick=()=>{setMode('special');once=true;};
$('#seek').oninput=e=>{pause(true);elapsed=Number(e.target.value)/1000;};
$('#prev').onclick=()=>angle-=PI/4;
$('#next').onclick=()=>angle+=PI/4;
canvas.onpointerdown=e=>{
  canvas.setPointerCapture(e.pointerId);
  drag={x:e.clientX,from:yaw};
};
canvas.onpointermove=e=>{
  if(drag) yaw=angle=drag.from+(e.clientX-drag.x)*tau/width;
};
canvas.onlostpointercapture=()=>{
  drag=null;
  angle=Math.round(angle*4/PI)*PI/4;
};

const imagePaths=['04_Resources/Images/LobbyBrookMeadow','04_Resources/Images/LobbyBrookGround',
  '04_Resources/Images/LobbyRaiders','Resources/Texture/LobbyRoster/PenguinBubble'];
const images=imagePaths.map(path=>{
  const img=new Image();
  img.src='../../Client/Assets/'+path+'.png';
  return img;
});
const [field,soil,atlas,sheet]=images;
let original=false;
$('#swap').onclick=()=>{
  original=!original;
  updateLabels();
};
const smiles=eyes.map(eye=>{
  const arc=mesh(head,new THREE.TorusGeometry(.138,.033,10,28,PI),0x3c210d);
  arc.position.copy(eye.position);
  arc.rotation.copy(eye.rotation);
  arc.position.z+=.052;
  return arc;
});
// Unity의 UV는 계단식으로 바뀌고, 기울기가 0인 위치·배율 키는 부드럽게 보간된다.
function sample(dir,action=mode==='auto'?'attack':mode,t=elapsed){
  const end=clips[action][dir].at(-1)[0];
  if(t>=end && (action==='attack'||action==='special')){
    action='idle'; t-=end;
  }
  const frames=clips[action][dir];
  const i=frames.findLastIndex(key=>key[0]<=t);
  const a=frames[i],b=frames[i+1]||a;
  const f=(t-a[0])/(b[0]-a[0]||1);
  const [,row,rot,sx,sy,x,y]=a.map((value,k)=>k===1?value:value+(b[k]-value)*f*f*(3-2*f));
  return {action,t,row,rot,sx,sy,x,y,dir};
}
function poseModel(p){
  const step=p.action==='walk'?sin(tau*p.t/.6):0;
  const shot=p.action==='attack'||p.action==='special';
  const strength=shot?(p.sy-1)*10:0;
  const special=mode==='special'&&elapsed>=.24&&elapsed<1.14;
  const joy=mode==='special'?arc(elapsed,.39,1.12):0;
  head.rotation.z=joy*.11;
  hat.rotation.z=.14+(p.jump||0)*.046;
  hat.position.y=.935+.065*(p.jump||0);
  root.rotation.y=yaw;
  head.rotation.y=-.18*sin(yaw*2);
  head.rotation.x=.027*strength;
  const keyLight=-yaw-head.rotation.y-.78;
  glint.position.copy(facePoint(keyLight,.91,1.006));
  glint.quaternion.setFromUnitVectors(new THREE.Vector3(0,0,1),glint.position.clone().normalize());
  eyes.forEach(e=>e.visible=!special);
  smiles.forEach(e=>e.visible=special);
  brows.forEach(b=>b.visible=p.row===2);
  jaw.position.y=special ? -.403:-.336;
  feet.forEach((foot,i)=>{
    const lift=max(0,(i?1:-1)*step);
    foot.position.y=.135+.145*lift;
    foot.position.z=.18+(i?1:-1)*.157*step;
    foot.rotation.x=-.45*lift;
  });
  wing.rotation.x=.46*step-.13;
  wing.rotation.z=-1.54*joy-.29*joy*sin(29*elapsed)-.26*strength-(p.row===2 ? .61:0);
  arm.position.x=.58+.19*joy;
  arm.rotation.x=-.15-.25*joy-.12*step+.09*strength;
  arm.position.z=.035+.108*strength+.17*joy;
  gun.rotation.x=p.row===2 ? .16:-.32+.38*strength;
}
function drawModel(p){
  poseModel(p);
  renderTones();
}
function actor(c,x,y,size,p,useSheet,tone=selected){
  c.save();
  if(!useSheet && tone===0 && wearHat && c!==ctx){
    y+=size*.082;
    size*=.745;
  }
  c.translate(x+p.x*size/256,y+(.4-p.y/256)*size);
  c.rotate(-p.rot*PI/180);
  c.scale(p.sx,p.sy);
  if(useSheet)c.drawImage(sheet,p.dir*256,p.row*256,256,256,-size/2,-size*.9,size,size);
  else {
    const span=size*camera.right/1.82;
    const tall=size*(camera.top-camera.bottom)/3.64;
    const r=regions[tone];
    c.drawImage(renderer.domElement,r.x,r.y,r.size,r.size,-span/2,size*.1-tall,span,tall);
    if(p.row>=2){
      c.scale(p.dir>=5?-1:1,1);
      c.translate(size*.35,-size*.68);
      c.fillStyle=p.row===2?'#ffba00':'#06cab9';
      for(const angle of [-1.04,-.53,-.02]){
        c.save();
        c.rotate(angle);
        c.beginPath();
        c.roundRect(.025*size,-.016*size,.078*size,.032*size,.009*size);
        c.fill();
        c.restore();
      }
    }
  }
  c.restore();
}
function render(){
  const dir=(Math.round(yaw*4/PI)%8+8)%8;
  const base=sample(dir);
  const p=specialPose(base);
  drawModel(p);
  cards.forEach(({ctx:c},i)=>{
    const s=c.canvas.width;
    c.clearRect(0,0,s,s);
    actor(c,s/2,s/2,s,p,false,i);
  });
  const w=width,h=height;
  const size=min(w*.43,h*.492)*(wearHat&&selected===0&&!original ? .93:1);
  const x=w/2,y=h*.477;
  const tile=size/1.92,ground=y+tile*.76;
  const zoom=max(w/1430,h/880);
  ctx.drawImage(field,(w-1536*zoom)/2,(h-1024*zoom)/2,1536*zoom,1024*zoom);
  ctx.drawImage(soil,x-tile/2,ground-tile/2,tile,tile);
  ctx.fillStyle='rgba(92,44,11,.23)';
  ctx.beginPath();ctx.ellipse(x,ground+tile*.035,tile*.48,tile*.145,0,0,tau);ctx.fill();
  const dx=sin(dir*PI/4),dy=cos(dir*PI/4);
  const combat=mode!=='idle'&&mode!=='walk'&&!(original&&mode==='special');
  const finishing=original&&mode==='attack';
  const impact=clamp01((elapsed-(mode==='special'&&!original?impactAt:.48))/.30);
  const recoil=combat?sin(impact*PI):0;
  const tx=x+dx*(min(size*1.26,w*.374)+recoil*5);
  const ty=y+dy*(min(size*.96,h*.29)+recoil*4);
  const enemy=size*.4;
  if(combat){
    ctx.save();
    ctx.translate(tx,ty);
    if(dx>0)ctx.scale(-1,1);
    ctx.drawImage(atlas,0,0,256,256,-enemy/2,-enemy/2,enemy,enemy);
    ctx.restore();
  }
  const behind=dy<-.5;
  if(mode==='special'&&behind&&!original)specialShot(x,y,size,tx,ty,p);
  const lift=mode==='special'?20*arc(elapsed,.26,.51)+8*arc(elapsed,.51,.70):0;
  const gamePose={...base,y:base.y+lift};
  actor(ctx,x,y,size,original?gamePose:p,original);
  if(finishing)sheetShot(x,y,size,tx,ty,dir);
  if(mode==='special'&&!behind&&!original)specialShot(x,y,size,tx,ty,p);
  // LobbyDefenseView.Combat.RenderProjectile의 발사·착탄 시각과 아틀라스 영역.
  if(!finishing&&mode!=='special'&&combat&&elapsed>=.12&&elapsed<.78){
    const f=min(1,.2+.8*(elapsed-.12)/.36);
    const hit=elapsed>=.48;
    const s=tile*38/37.2*(hit ? .65+.95*impact : 1);
    ctx.save();
    ctx.translate(x+(tx-x)*f,y+(ty-y)*f);
    ctx.globalAlpha=(1-impact)*min(1,(elapsed-.12)/.065);
    ctx.rotate(hit?-impact*24*PI/180:Math.atan2(ty-y,tx-x));
    ctx.drawImage(atlas,hit?512:256,256,256,256,-s/2,-s/2,s,s);
    ctx.restore();
  }
  for(const c of [reference,...mini]){
    const s=c.canvas.width;
    c.clearRect(0,0,s,s);
    c.imageSmoothingQuality='high';
    const useSheet=c===reference?!original:original;
    actor(c,s/2,s/2,s,useSheet?gamePose:p,useSheet);
  }
  $('#dir').textContent=['남','남동','동','북동','북','북서','서','남서'][dir];
}
// 이전 3D 시안의 특수 동작에만 쓰는 발사·착탄 시각이다.
const release=.37;
const impactAt=.98;
const clamp01=v=>min(1,max(0,v));
const arc=(t,start,end)=>sin(PI*clamp01((t-start)/(end-start)));
// BattleHitGraphic의 총구 위치와 착탄 시각을 시트와 함께 검토한다.
const tips=[[.113,-.174],[.328,-.131],[.392,-.069],[.358,-.012],[.380,.018],[-.358,-.012],[-.392,-.069],[-.328,-.131]];
function sheetShot(x,y,size,tx,ty,dir){
  if(elapsed<=.16||elapsed>=.78)return;
  const [dx,dy]=tips[dir],travel=clamp01((elapsed-.16)/.32);
  const r=size*(.085+.045*travel);
  if(elapsed<=.48){
    const sx=x+dx*size,sy=y-dy*size;
    fountain(ctx,sx+(tx-sx)*travel,sy+(ty-sy)*travel-.16*size*sin(PI*travel),r);
    return;
  }
  const f=(elapsed-.48)/.3;
  for(let i=0;i<8;i++){
    const a=i*PI/4,d=r*(1+1.6*f);
    fountain(ctx,tx+cos(a)*d,ty+sin(a)*d,.33*r*(1-f));
  }
}
function specialPose(p){
  if(mode!=='special')return p;
  const jump=arc(elapsed,.43,.81)+.39*arc(elapsed,.81,1.07);
  const land=arc(elapsed,.76,.88)+.42*arc(elapsed,1.03,1.13);
  return {...p,jump,y:p.y+20*jump-2*land,sy:p.sy-.055*land,sx:p.sx+.042*land};
}
function fountain(c,x,y,r,opacity=1){
  if(r<.25)return;
  c.save();
  c.globalAlpha=opacity;
  c.translate(x,y);c.scale(r,r);
  const tint=original?c.createRadialGradient(0,0,0,0,0,1):c.createRadialGradient(-.21,-.25,.03,0,0,1);
  if(original){
    tint.addColorStop(0,'#a9faeceb');
    tint.addColorStop(1,'#2db1b1f5');
  }else{
    tint.addColorStop(0,'#defffbdd');
    tint.addColorStop(.54,'#65fff3c9');
    tint.addColorStop(.84,'#10c5c9ee');
    tint.addColorStop(1,'#86fff6');
  }
  c.beginPath();c.arc(0,0,1,0,tau);
  c.fillStyle=tint;c.fill();
  c.fillStyle='white';
  c.beginPath();c.ellipse(-.36,-.51,.28,.14,-.55,0,tau);c.fill();
  if(original){c.restore();return;}
  c.beginPath();c.arc(0,0,1,0,tau);
  c.strokeStyle='#087e9b';c.lineWidth=.043;c.stroke();
  c.beginPath();c.arc(-.67,-.14,.075,0,tau);c.fill();
  c.beginPath();c.arc(0,0,.82,.45,1.48);
  c.lineWidth=.065;c.strokeStyle='#dafffb';c.lineCap='round';c.stroke();
  c.restore();
}
function specialShot(x,y,size,tx,ty,p){
  if(elapsed<.12||elapsed>1.3)return;
  // 총구를 카메라와 발 피벗의 화면 좌표로 옮긴다.
  const t=min(elapsed,release);
  const charge=clamp01((t-.12)/(release-.12));
  const launch=sample(p.dir,'special',t);
  poseModel(launch);
  const tip=gun.localToWorld(new THREE.Vector3(0,0,.54+.42*charge)).project(camera);
  const angle=-launch.rot*PI/180;
  const dx=tip.x*camera.right/3.64*launch.sx;
  const dy=(.1-(tip.y+1)*(camera.top-camera.bottom)/7.28)*launch.sy;
  const sx=x+size*(launch.x/256+dx*cos(angle)-dy*sin(angle));
  const sy=y+size*(.4-launch.y/256+dy*cos(angle)+dx*sin(angle));
  const flight=clamp01((elapsed-release)/(impactAt-release));
  const u=flight*(1.24-.24*flight);
  const px=sx+(tx-sx)*u;
  const py=sy+(ty-sy)*u-size*.17*sin(PI*u);
  const burst=clamp01((elapsed-impactAt)/.32);
  const radius=size*(.086+.042*flight)*charge;
  if(!burst){
    fountain(ctx,px,py,radius);
    for(let i=1;i<=2;i++){
      const v=u-i*.115;
      if(v<=0)continue;
      fountain(ctx,sx+(tx-sx)*v,sy+(ty-sy)*v-size*.17*sin(PI*v),radius*(.26-.07*i),.78);
    }
  }else{
    ctx.save();
    ctx.strokeStyle='rgba(233,255,255,'+(1-burst)+')';
    ctx.lineWidth=size*.025*(1-burst);
    ctx.beginPath();ctx.arc(tx,ty,radius*(1+burst),0,tau);ctx.stroke();
    ctx.restore();
    for(let i=0;i<8;i++){
      const a=i*tau/8+.16;
      const dist=radius*(.85+burst*(1.05+.32*(i%2)));
      fountain(ctx,tx+dist*cos(a),ty+dist*sin(a)+radius*burst*burst*.68,radius*(.25+.13*(i%2))*(1-burst),1-burst);
    }
  }
}

let last=performance.now();
function tick(now){
  const dt=min(.09,(now-last)/1000);
  last=now;
  if(playing){
    elapsed+=dt*Number($('#speed').value);
    if(elapsed>=lengthOf()){
      if(once)setMode('idle');
      else elapsed%=lengthOf();
    }
  }
  yaw+=(angle-yaw)*(1-Math.exp(-20*dt));
  $('#seek').value=Math.round(elapsed*1000);
  $('#time').textContent=elapsed.toFixed(2)+' / '+lengthOf().toFixed(2);
  render();
  requestAnimationFrame(tick);
}
window.addEventListener("DOMContentLoaded",()=>setMode("special"));
window.addEventListener("DOMContentLoaded",()=>Promise.all(images.map(i=>i.decode())).then(()=>requestAnimationFrame(tick)).catch(()=>{
  $('#err').textContent='전장 이미지를 읽지 못했습니다. 프로젝트 안에서 index.html을 열어 주세요.';
  $('#err').hidden=false;
}));
