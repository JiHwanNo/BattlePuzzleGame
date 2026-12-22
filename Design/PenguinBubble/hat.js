// 머리와 같은 좌표에서 회전하는 01 먹빛 전용 실크해트.
const hat=group(head,-.12,.935,-.035);
hat.rotation.z=.14;
hat.rotation.x=.035;
hat.scale.z=.93;
function silkPart(profile,color,specular,shine){
  const geometry=new THREE.LatheGeometry(profile.map(([r,y])=>new THREE.Vector2(r,y)),80);
  const part=mesh(hat,geometry,color,0,0,0,shine);
  part.material.specular.setHex(specular);
  part.material.side=THREE.DoubleSide;
  return part;
}
silkPart([[0,-.064],[.74,-.055],[.91,-.022],[.955,.01],[.957,.043],[.925,.071],
  [.84,.064],[.68,.043],[0,.045]],0x171a27,0x484858,32);
silkPart([[.602,0],[.585,.25],[.575,.43],[.595,.66],[.646,.88],
  [.64,.935],[.606,.966],[.55,.97],[0,.963]],0x202330,0x4a495b,26);
silkPart([[.611,.052],[.609,.095],[.594,.254],[.594,.285],[.57,.287]],
  0xb32244,0x6b3035,24);
silkPart([[.593,.247],[.598,.254],[.596,.281],[.59,.288]],0xf6bd4e,0xffdf91,42);
const pin=group(hat);
pin.rotation.y=-.71;
oval(pin,0xffc14e,0,.164,.599,.127,.128,.046);
oval(pin,0x03bcb6,0,.164,.631,.085,.085,.033);
dot(pin,-.023,.195,.662,.021,.019,.009);
let wearHat=true;
$('#hat').onclick=()=>{
  wearHat=!original&&(selected!==0||!wearHat);
  selectTone(0);
};
function hatLabel(){
  $('.badge').textContent='0'+(selected+1)+' '+tones[selected].name;
  const on=original||(wearHat&&selected===0);
  $('#hat').setAttribute('aria-pressed',on);
  $('#hat').textContent=on?'실크해트 벗기':'실크해트 씌우기';
}
original=true;
updateLabels();
