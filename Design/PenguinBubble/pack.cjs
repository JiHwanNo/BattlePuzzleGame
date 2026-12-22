// 승인된 실크햇과 기존 유닛을 같은 포즈로 렌더링해 공용 Animator용 아틀라스를 만든다.
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright-core');

async function exportSheet() {
  const browser = await chromium.launch({ channel: 'chrome', headless: true });
  try {
    const page = await browser.newPage();
    const inputs = ['original.png', '1.png'].map(file =>
      'data:image/png;base64,' + fs.readFileSync(path.join(__dirname, '03/assets', file)).toString('base64'));
    const result = await page.evaluate(async urls => {
      const [penguin, hat] = await Promise.all(urls.map(async url => {
        const image = new Image();
        image.src = url;
        await image.decode();
        return image;
      }));
      const sheet = document.createElement('canvas');
      sheet.width = 2048;
      sheet.height = 1024;
      if (penguin.width !== sheet.width || penguin.height !== sheet.height ||
          hat.width !== 1254 || hat.height !== 1254) {
        throw new Error('원화 또는 실크햇 크기가 다릅니다.');
      }
      const atlas = sheet.getContext('2d');
      const frame = document.createElement('canvas');
      frame.width = frame.height = 256;
      const ctx = frame.getContext('2d', { willReadFrequently: true });
      ctx.imageSmoothingQuality = 'high';

      // 남쪽부터 북쪽까지 대기·걷기·일반 공격·특수 자세의 모자 중심과 기울기.
      // 서쪽 세 방향은 본체와 같은 규칙으로 반전한다. 발의 기준점은 원본 그대로 둔다.
      const anchors = [
        [[154,34,12],[151,34,10],[145,34,8],[138,34,5],[128,34,0]],
        [[153,33,10],[149,33,9],[144,33,7],[138,33,5],[128,34,0]],
        [[130,36,-4],[138,36,5],[143,38,7],[147,40,9],[149,39,10]],
        [[131,37,-4],[140,37,10],[142,39,8],[145,42,8],[148,41,10]]
      ];
      for (let row = 0; row < 4; row++) {
        for (let dir = 0; dir < 8; dir++) {
          const x = dir * 256, y = row * 256;
          ctx.clearRect(0, 0, 256, 256);
          ctx.drawImage(penguin, x, y, 256, 256, 0, 0, 256, 256);
          const mirror = dir > 4;
          const [cx, cy, angle] = anchors[row][mirror ? 8 - dir : dir];
          ctx.save();
          ctx.translate(mirror ? 256 - cx : cx, cy);
          ctx.scale(mirror ? -1 : 1, 1);
          ctx.rotate(angle * Math.PI / 180);
          ctx.drawImage(hat, 168, 260, 898, 741, -40, -30, 80, 60);
          ctx.restore();
          const pixels = ctx.getImageData(0, 0, 256, 256).data;
          let solid = 0;
          for (let i = 0; i < 65536; i++) {
            if (pixels[i * 4 + 3] < 32) continue;
            if (i < 512 || i >= 254 * 256 || i % 256 < 2 || i % 256 >= 254) {
              throw new Error('칸 경계 확인 ' + [row, dir, i % 256, i >> 8]);
            }
            solid++;
          }
          if (solid < 18000) throw new Error('빈 포즈 ' + [row, dir]);
          atlas.drawImage(frame, x, y);
        }
      }
      return sheet.toDataURL('image/png').split(',')[1];
    }, inputs);
    fs.writeFileSync(process.argv[2], Buffer.from(result, 'base64'));
  } finally {
    await browser.close();
  }
}
exportSheet().catch(error => { console.error(error); process.exitCode = 1; });
