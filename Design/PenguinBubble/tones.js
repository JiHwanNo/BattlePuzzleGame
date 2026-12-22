// 동일한 모델과 동작을 유지하고 재질, 조명만 교체한다.
const tones=[
  {name:'먹빛',finish:'무광 깃털',body:0x26354b,wing:0x495d71,ivory:0xfff8e8,
   beak:0xf49b30,horn:0x278485,rim:0x77dfca,shine:0x13151a,gloss:8,light:0xfff5e8,fill:1.6},
  {name:'밤송이',finish:'포근한 기모',body:0x814735,wing:0xb6784d,ivory:0xffe9bc,
   beak:0xffad25,horn:0x28766a,rim:0xf6cd75,shine:0x100b08,gloss:5,light:0xffe6c4,fill:1.85},
  {name:'청자',finish:'옥빛 유약',body:0x299990,wing:0x7dd2b8,ivory:0xfff9d7,
   beak:0xf49147,horn:0x125772,rim:0xffcd61,shine:0x737978,gloss:64,light:0xe7fffc,fill:1.35},
  {name:'코발트',finish:'또렷한 명암',body:0x2049bc,wing:0x379cfc,ivory:0xfffcfc,
   beak:0xff960d,horn:0x00b4ab,rim:0x62f6e9,shine:0x34324a,gloss:26,light:0xfffaff,fill:1.55},
  {name:'오로라',finish:'보랏빛 펄',body:0x513895,wing:0x9584ea,ivory:0xffefff,
   beak:0xff8365,horn:0x3881c3,rim:0x77fffb,shine:0x656590,gloss:42,light:0xffdefe,fill:1.4}
];
const styleUniform={value:0};
const surfaces=[];
root.traverse(part=>{
  if(!part.isMesh)return;
  const mat=part.material;
  const key=mat.color.getHex();
  const role=new Map([[blue,'body'],[sky,'wing'],[orange,'beak'],[0xf07709,'beak'],
    [0xfffbfa,'ivory'],[0xfffaf6,'ivory'],[0x00bfae,'horn'],[0x008778,'horn'],[mint,'rim']]).get(key);
  if(!role)return;
  surfaces.push({mat,role,dark:key===0xf07709||key===0x008778});
  if(role!=='body'&&role!=='wing')return;
  mat.onBeforeCompile=shader=>{
    shader.uniforms.toneIndex=styleUniform;
    shader.fragmentShader='uniform float toneIndex;\n'+shader.fragmentShader.replace('#include <opaque_fragment>',`
      float edge = 1.0 - clamp(normal.z,0.0,1.0);
      float lightSide = dot(normal,normalize(vec3(-0.58,0.85,0.45)));
      if(toneIndex < 1.5){
        float grain = fract(52.982 * fract(dot(gl_FragCoord.xy, vec2(0.06711,0.00583))));
        outgoingLight *= 0.92 + 0.16 * grain;
        vec3 fuzz = toneIndex < 0.5 ? vec3(0.06,0.09,0.13) : vec3(0.58,0.32,0.14);
        outgoingLight += fuzz * pow(edge,2.7) * (0.52 + grain*0.48);
      }else if(toneIndex < 2.5){
        outgoingLight += vec3(0.08,0.31,0.21)*pow(edge,2.8);
        outgoingLight *= 0.84+0.20*smoothstep(-0.9,0.6,normal.y);
      }else if(toneIndex < 3.5){
        float band = 0.43 + 0.36*smoothstep(-0.20,-0.17,lightSide)
                          + 0.38*smoothstep(0.54,0.57,lightSide);
        outgoingLight = mix(outgoingLight,diffuseColor.rgb*band,0.85);
        outgoingLight *= 1.0-0.66*smoothstep(0.77,0.93,edge);
      }else{
        vec3 iridescence=mix(vec3(0.70,0.13,0.46),vec3(0.03,0.78,0.96),
                              smoothstep(-0.75,0.65,normal.x + normal.y*0.6));
        outgoingLight += iridescence * pow(edge,1.8)*0.96;
      }
      #include <opaque_fragment>
    `);
  };
});
const [ambient,keyLight,rimLight]=scene.children;
function applyTone(i){
  const t=tones[i];
  styleUniform.value=i;
  ambient.intensity=t.fill;
  keyLight.color.setHex(t.light);
  rimLight.intensity=[1.3,1.15,2.85,1.9,3][i];
  glint.visible=i>=2;
  hat.visible=i===0&&wearHat;
  for(const {mat,role,dark} of surfaces){
    mat.color.setHex(t[role]);
    if(dark)mat.color.multiplyScalar(.61);
    mat.specular.setHex(role==='ivory'?0x18181c:t.shine);
    mat.shininess=t.gloss;
  }
}
let selected=0;
const cards=tones.map((t,i)=>{
  const b=document.createElement('button');
  b.innerHTML='<canvas width="208" height="208"></canvas><span><small>0'+(i+1)+'</small><b>'+t.name+'</b><em>'+t.finish+'</em></span>';
  b.title=t.name+' · '+t.finish;
  b.onclick=()=>selectTone(i);
  $('#tones').append(b);
  return {button:b,ctx:b.querySelector('canvas').getContext('2d')};
});
function updateLabels(){
  const title='0'+(selected+1)+' '+tones[selected].name;
  $('#swap').textContent=(original?'게임 시트':title)+' ⇄';
  $('#other').textContent=original?title+' 시안':'게임 시트';
  cards.forEach(({button},i)=>button.setAttribute('aria-pressed',selected===i));
  if(typeof hatLabel==="function")hatLabel();
}
function selectTone(i){
  selected=i;
  original=false;
  updateLabels();
}
window.addEventListener('keydown',e=>{
  if(e.target.matches('input,select')||e.altKey||e.ctrlKey||e.metaKey)return;
  if(/^[1-5]$/.test(e.key))selectTone(Number(e.key)-1);
});
selectTone(0);

// 한 프레임을 한 번에 복사하도록 큰 모델 옆에 4개의 축소 렌더를 배치한다.
const atlasSize=640;
const regions=tones.map(()=>({}));
renderer.setSize(atlasSize+atlasSize/4,atlasSize,false);
renderer.autoClear=false;
function renderTones(){
  renderer.clear();
  let slot=0;
  for(let i=0;i<tones.length;i++){
    const r=regions[i];
    r.size=i===selected?atlasSize:atlasSize/4;
    r.x=i===selected?0:atlasSize;
    r.y=i===selected?0:r.size*slot++;
    applyTone(i);
    renderer.setViewport(r.x,atlasSize-r.y-r.size,r.size,r.size);
    renderer.render(scene,camera);
  }
}
