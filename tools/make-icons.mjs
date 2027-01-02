// Generate desktop, Android and web icons from the approved FuelBas3 mark.
// Run node tools/make-icons.mjs with Playwright installed. PLAYWRIGHT may point
// to its entry module, CHROMIUM to a browser executable.
import { readFileSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const read = file => readFileSync(join(root, file), 'utf8');
const write = (file, data) => writeFileSync(join(root, file), data);
const native = 'native/PumpYaqobi.App/Assets/';
const svg = read('icons/logo.svg').replace('#1235E8', '#FFFFFF');
const { chromium } = await import(process.env.PLAYWRIGHT || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM ? { executablePath: process.env.CHROMIUM } : {});
try {
  const page = await browser.newPage();
  async function draw(size, style = 'tile') {
    const b64 = await page.evaluate(async ({ svg, size, style }) => {
      // Retain enough margin in the Android safe circle. Apple clips the square itself.
      const scale = style === 'mask' ? .70 : style === 'badge' ? .96 : size <= 32 ? .86 : .80;
      const radius = style === 'tile' ? 56 : 0;
      const plate = style === 'badge' ? '' :
        '<defs><linearGradient id="blue" x2="0" y2="1"><stop stop-color="#2556FA"/><stop offset="1" stop-color="#102FDC"/></linearGradient></defs>' +
        '<rect width="256" height="256" rx="' + radius + '" fill="url(#blue)"/>';
      const outer = '<svg xmlns="http://www.w3.org/2000/svg" width="' + size + '" height="' + size +
        '" viewBox="0 0 256 256">' + plate + '<g transform="translate(128 128) scale(' + scale +
        ') translate(-128 -128)">' + svg + '</g></svg>';
      const img = new Image();
      img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(outer);
      await img.decode();
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = size;
      const ctx = canvas.getContext('2d');
      ctx.drawImage(img, 0, 0);
      return canvas.toDataURL('image/png').split(',')[1];
    }, { svg, size, style });
    return Buffer.from(b64, 'base64');
  }

  const large = await draw(512);
  const small = await draw(192);
  for (const file of [native + 'logo.png', native + 'logo-mark.png', 'desktop/build/icon.png']) write(file, large);
  for (const dir of ['icons/', 'kar/icons/']) {
    write(dir + 'icon-512.png', large);
    write(dir + 'icon-192.png', small);
    write(dir + 'icon-maskable-512.png', await draw(512, 'mask'));
    write(dir + 'apple-touch-icon.png', await draw(180, 'square'));
  }
  write('icons/icon-maskable-192.png', await draw(192, 'mask'));
  for (const dir of ['icons/', 'kar/icons/']) write(dir + 'badge-96.png', await draw(96, 'badge'));
  write('favicon.png', await draw(128));

  // The employee APK can run without the external icons folder.
  const html = read('kar/index.html');
  const embedded = /--logo:url\(data:image\/png;base64,[A-Za-z0-9+/=]+\)/;
  if (!embedded.test(html)) throw Error('Employee app inline mark missing');
  write('kar/index.html', html.replace(embedded, '--logo:url(data:image/png;base64,' + small.toString('base64') + ')'));

  // Windows accepts PNG-compressed 32-bit frames. Render each one directly
  // from paths, including the intermediate Windows display scaling sizes.
  const sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
  const header = Buffer.alloc(6 + sizes.length * 16);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(sizes.length, 4);
  const frames = [header];
  let offset = header.length;
  for (const [index, size] of sizes.entries()) {
    const png = await draw(size);
    const pos = 6 + 16 * index;
    header[pos] = header[pos + 1] = size % 256;
    header.writeUInt16LE(1, pos + 4);
    header.writeUInt16LE(32, pos + 6);
    header.writeUInt32LE(png.length, pos + 8);
    header.writeUInt32LE(offset, pos + 12);
    frames.push(png);
    offset += png.length;
  }
  write(native + 'app.ico', Buffer.concat(frames));
} finally {
  await browser.close();
}
