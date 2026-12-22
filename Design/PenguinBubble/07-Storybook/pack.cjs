// 게임 시트의 위쪽부터 대기, 걷기, 공격, 웃는 점프 순서다.
// 사용법: node pack.cjs 출력경로.png (Chrome, playwright-core 필요)
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright-core');

async function pack() {
  const inputs = ['S', 'SE', 'E', 'NE', 'N', 'E-Walk'].map(name =>
    'data:image/png;base64,' + fs.readFileSync(path.join(__dirname, name + '.png')).toString('base64'));
  const browser = await chromium.launch({channel: 'chrome', headless: true});
  try {
    const page = await browser.newPage();
    const output = await page.evaluate(async urls => {
      const sources = await Promise.all(urls.map(async url => {
        const image = new Image();
        image.src = url;
        await image.decode();
        if (image.width !== image.height || image.width % 2) throw Error('원화 크기를 확인하세요.');
        return image;
      }));
      const sheet = document.createElement('canvas');
      sheet.width = 2048;
      sheet.height = 1024;
      const atlas = sheet.getContext('2d', {willReadFrequently:true});
      atlas.imageSmoothingQuality = 'high';
      const tile = document.createElement('canvas');
      const ctx = tile.getContext('2d', {willReadFrequently:true});
      // 발바닥을 245px에 맞춘다. 원화별 머리 중심은 칸 왼쪽 기준 픽셀이다.
      const centers = [[330,288,330,274],[325,295,323,279],[296,297,295,251],
                       [312,282,316,281],[312,293,309,283]];
      for (let pose=0; pose<4; pose++) {
        for (let col=0; col<8; col++) {
          const dir = col>4 ? 8-col : col;
          // 옆모습 걷기는 발이 분리된 단독 원화를 사용한다.
          const walkingSide = dir===2 && pose===1;
          const src = sources[walkingSide ? 5 : dir];
          const n = walkingSide ? src.width : src.width/2;
          tile.width = tile.height = n;
          ctx.drawImage(src, walkingSide ? 0 : (pose%2)*n, (pose>>1)*n, n,n,0,0,n,n);
          const pixels = ctx.getImageData(0,0,n,n).data;
          let l=n,t=n,r=0,b=0;
          for(let i=0;i<n*n;i++) {
            if(pixels[i*4+3]<96) continue;
            const x=i%n, y=Math.floor(i/n);
            l=Math.min(l,x); r=Math.max(r,x);
            t=Math.min(t,y); b=Math.max(b,y);
          }
          if(b-t<n*.7 || r-l<n*.45) throw Error('포즈 누락 '+[pose,col]);
          const anchor = centers[dir][pose]*n/627;
          const scale = Math.min(237/(b-t+1),238/(r-l+1));
          const x = Math.min(247-(r+1)*scale,Math.max(9-l*scale,128-anchor*scale));
          atlas.save();
          atlas.translate((col+(col>4?1:0))*256, pose*256);
          atlas.scale(col>4?-1:1,1);
          atlas.beginPath();
          atlas.rect(0,0,256,256);
          atlas.clip();
          atlas.drawImage(tile,x,246-(b+1)*scale,n*scale,n*scale);
          atlas.restore();
        }
      }
      for (let y=0;y<4;y++) for (let x=0;x<8;x++) {
        const data = atlas.getImageData(x*256,y*256,256,256).data;
        let count=0;
        for(let i=0;i<65536;i++) {
          if(data[4*i+3]<32) continue;
          if(i%256<3||i%256>252||i<768||i>=253*256) throw Error('여백 부족 '+[x,y]);
          count++;
        }
        if(count<18000) throw Error('빈 칸 '+[x,y]);
      }
      return sheet.toDataURL().split(',')[1];
    }, inputs);
    fs.writeFileSync(process.argv[2], Buffer.from(output,'base64'));
    console.log('32칸 검사 통과');
  } finally {
    await browser.close();
  }
}
pack().catch(err=>{console.error(err); process.exitCode=1;});
