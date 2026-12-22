// 실행 중인 HTML 시안의 메시와 부모 기준 자세를 Blender용 JSON으로 내보낸다.
const fs=require('node:fs');
const {pathToFileURL}=require('node:url');
const {join}=require('node:path');
const {chromium}=require('playwright-core');

(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true,args:['--enable-unsafe-swiftshader','--use-angle=swiftshader']});
  try{
    const page=await browser.newPage();
    await page.goto(pathToFileURL(join(__dirname,'index.html')).href);
    const data=await page.evaluate(()=>{
      pause(true);
      selectTone(0);
      applyTone(0);
      const names=new Map([[root,'Penguin'],[torso,'Torso'],[head,'Head'],[arm,'Flipper.L'],[wing,'Flipper.R'],
        [gun,'Launcher'],[hat,'TopHat'],[pin,'Brooch'],[jaw,'Beak'],[feet[0],'Foot.R'],[feet[1],'Foot.L']]);
      const meshes=[],ids=new Map(),parts=[],objects=[];
      root.traverse(o=>{
        if(o===glint)return;
        const geo=o.geometry;
        if(geo&&!ids.has(geo)){
          ids.set(geo,meshes.length);
          meshes.push({points:Array.from(geo.attributes.position.array),faces:Array.from(geo.index.array)});
        }
        parts.push({name:names.get(o)||o.parent.type+'_'+objects.length,parent:objects.indexOf(o.parent),
          geometry:ids.get(geo),color:o.material?.color.toArray(),shine:o.material?.shininess,
          glow:o.material?.emissive.toArray()});
        objects.push(o);
      });
      const poses=[];
      for(const [a,t] of [['idle',0],['walk',.14],['attack',.16],['special',.59]]){
        mode=a;elapsed=t;
        for(let d=0;d<8;d++){
          yaw=d*PI/4;
          poseModel(specialPose(sample(d)));
          poses.push(objects.map(o=>[...o.position.toArray(),...o.quaternion.toArray(),...o.scale.toArray(),o.visible]));
        }
      }
      return {meshes,parts,poses};
    });
    fs.writeFileSync(process.argv[2],JSON.stringify(data));
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
