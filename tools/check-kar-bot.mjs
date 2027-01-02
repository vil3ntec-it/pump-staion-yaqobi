/* ══ آزمونِ رباتِ اپِ کارمندان ═══════════════════════════════════════════════
 *
 * ربات باید «هر شخص که اسم برد، هر بخش، هر ماه و همهٔ بخش‌ها» را جواب بدهد.
 * این فایل همان را می‌سنجد — بی مرورگر، با همان موتوری که در گوشی اجرا می‌شود.
 *
 *     node tools/check-kar-bot.mjs
 */
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const require = createRequire(import.meta.url);
const here = path.dirname(fileURLToPath(import.meta.url));
const bot = require(path.join(here, '..', 'kar', 'app.js'));

let bad = 0;
const ok = (cond, msg) => { if (!cond) { bad++; console.error('✗ ' + msg); } else console.log('✓ ' + msg); };

// ── یک ایستگاهِ نمونه، همان شکلی که ‎StationSnapshot‎ می‌سازد ────────────────
const DATA = {
  v: 1, seq: 1, at: '1405/06/22',
  gate: 'pbkdf2$sha256$210000$c2FsdA==$aGFzaA==',
  station: { name: 'پمپ یعقوبی' },
  tank: {
    petrol: { in: 10000, out: 2500, current: 7500, show: 7500, low: false, near: false },
    diesel: { in: 4000, out: 3900, current: 100, show: 100, low: true, near: false }
  },
  debtors: [
    { id: 1, name: 'هارون', phone: '0700', noinv: false, status: 'ok',
      bal: { money: 0, petrol: 200, diesel: 0 },
      accounts: [{ id: 2, title: '', unit: 'fuel', sum: [['الباقی', '200']], head: ['تاریخ'], rows: [['1405/06/10']] }] },
    { id: 3, name: 'محمد علی', phone: '', noinv: false, status: 'out',
      bal: { money: -500, petrol: 0, diesel: 0 }, accounts: [] }
  ],
  sections: {
    expense: {
      t: 'مصارف',
      head: ['تاریخ', 'عنوان', 'مقدار', 'یادداشت'],
      rows: [
        ['1405/05/03', 'برق', '1,200', ''],
        ['1405/06/04', 'نان', '800', ''],
        ['1405/06/20', 'ترمیم بابِ پمپ', '2,000', '']
      ],
      m: ['1405/05', '1405/06', '1405/06'],
      sum: [['جمله مصارف', '4,000']]
    },
    safe: {
      t: 'گاوصندوق', head: ['تاریخ', 'نوع', 'شرح', 'مقدار', 'واحد'],
      rows: [['1405/06/01', 'ماندگی', 'فروشِ روز', '9,000', 'افغانی']],
      m: ['1405/06'], sum: [['خالص افغانی', '9,000']]
    }
  }
};

const titles = (q) => bot.answer(q, DATA).map(b => b.title);
const block = (q, i = 0) => bot.answer(q, DATA)[i];

// ── ماه‌ها ────────────────────────────────────────────────────────────────
ok(bot.askedMonth('مصارف ماه 1405/06') === '1405/06', 'ماهِ «1405/06» خوانده می‌شود');
ok(bot.askedMonth('مصارف ماه ۱۴۰۵/۰۶') === '1405/06', 'رقمِ فارسی هم خوانده می‌شود');
ok(bot.askedMonth('مصارف سنبله') === '/06', 'نامِ ماهِ افغانی («سنبله») خوانده می‌شود');
ok(bot.askedMonth('مصارف شهریور ۱۴۰۵') === '1405/06', 'نامِ ماهِ ایرانی هم، با سال');
ok(bot.askedMonth('مصارف ماه ۶') === '/06', '«ماه ۶» یعنی ماهِ ششم');
//  ⛔ ۱۴۰۵/۰۷/۱۶: نامِ ماه باید واژهٔ کامل باشد — «دی» داخلِ «دیزل»، «مهر» داخلِ «مهرداد» ماه نیستند
ok(bot.askedMonth('دیزل احمد') === null, '«دیزل» ماهِ جدی خوانده نمی‌شود');
ok(bot.askedMonth('حساب مهرداد') === null && bot.askedMonth('اسدالله') === null, 'نامِ «مهرداد» و «اسدالله» ماه نیستند');
ok(bot.askedMonth('مصارف ماه دی ۱۴۰۴') === '1404/10', '«دی»ی تنها همچنان ماهِ دهم است');
{
  const d = { debtors: [{ name: 'کلیم', status: 'ok', bal: {} }], sections: {}, tank: {} };
  ok(bot.answer('کلیم', d)[0].title === 'کلیم', '⛔ «کلیم» حسابِ کلیم است، نه «کل»ِ خلاصهٔ ایستگاه');
  ok(bot.answer('گزارش کل', d)[0].title === 'خلاصهٔ ایستگاه', '«کل»ی تنها همچنان خلاصه است');
  ok(!bot.anyWord(bot.norm('قبل'), ['بل']) && bot.anyWord(bot.norm('بل ها'), ['بل']), 'واژهٔ دوحرفی فقط به‌تنهایی («بل» نه در «قبل»)');
  ok(bot.anyWord(bot.norm('پارچه‌ها'), ['پارچه']) && bot.anyWord(bot.norm('کارمندان'), ['کارمند']), 'واژهٔ بلند از سرِ واژه («پارچه‌ها»، «کارمندان»)');
}
ok(bot.askedMonth('سال ۱۴۰۵') === '1405/', 'سالِ تنها یعنی همهٔ ماه‌های آن سال');
ok(bot.askedMonth('حساب هارون') === null, 'جمله‌ای که ماه ندارد، ماه نمی‌سازد');
ok(bot.monthHit('1405/06', '/06') && !bot.monthHit('1404/06', '1405/06'), 'محکِ ماه درست می‌سنجد');

// ── شخص ──────────────────────────────────────────────────────────────────
ok(titles('حساب هارون')[0].indexOf('هارون') >= 0, 'نامِ قرض‌دار شناخته می‌شود');
ok(block('حساب هارون').person, 'حسابِ همان شخص با جدولش می‌آید');
ok(titles('محمد علی چطور است')[0].indexOf('محمد علی') >= 0, 'نامِ دوکلمه‌ای هم');
ok(String(block('هارون').kv[0][1]).indexOf('موجودی دارد') >= 0, 'حالِ «موجودی دارد» گفته می‌شود');
ok(String(block('محمد علی').kv[0][1]).indexOf('اضافه ندهید') >= 0,
   'برای حسابِ تمام‌شده صریح می‌گوید تیلِ اضافه ندهید');

// ── مخزن ─────────────────────────────────────────────────────────────────
ok(titles('مخزن').join('|') === 'مخزن پطرول|مخزن دیزل', 'مخزن‌ها دو پاسخ مستقل دارند');
ok(JSON.stringify(block('موجودی تیل دیزل').kv).includes('100 لیتر · کم'), 'کمبودِ دیزل هشدار می‌دهد');

// ── بخش‌ها و ماه ─────────────────────────────────────────────────────────
ok(titles('مصارف')[0] === 'مصارف', 'بخشِ مصارف با نامش پیدا می‌شود');
ok(block('مصارف').table.rows.length === 3, 'بی ماه، همهٔ ردیف‌ها می‌آیند');
const june = block('مصارف ماه 1405/06');
ok(june.table.rows.length === 2, 'با ماه، فقط ردیف‌های همان ماه می‌مانند');
ok(JSON.stringify(june.kv).indexOf('2,800') >= 0, 'جمعِ همان ماه درست است (1,200 کنار می‌رود)');
ok(block('گاوصندوق').title === 'گاوصندوق', 'گاوصندوق هم');

// ── همه بخش‌ها ───────────────────────────────────────────────────────────
const all = titles('همه بخش ها');
ok(all[0].indexOf('خلاصهٔ ایستگاه') >= 0, '«همه بخش‌ها» با خلاصهٔ ایستگاه شروع می‌شود');
ok(all.length >= 3, 'و هر بخش یک بلوک دارد');

// ── ماهِ تنها، بی نامِ بخش ────────────────────────────────────────────────
const onlyMonth = bot.answer('ماه 1405/05', DATA);
ok(onlyMonth[0].title.indexOf('همهٔ بخش‌ها') >= 0, 'ماهِ تنها یعنی همهٔ بخش‌ها در آن ماه');
ok(onlyMonth.length >= 2, 'و بخشی که در آن ماه ردیف دارد می‌آید');

// ── جست‌وجوی آزاد ────────────────────────────────────────────────────────
const free = bot.answer('ترمیم باب', DATA);
ok(free.length === 1 && free[0].table.rows.length === 1,
   'واژه‌ای که فقط داخلِ یک ردیف است، همان ردیف را می‌آورد');

// ── حالت‌های خالی ────────────────────────────────────────────────────────
ok(bot.answer('', DATA)[0].title === 'چه بپرسم؟', 'پرسشِ خالی راهنمایی می‌گیرد');
ok(bot.answer('حساب هارون', null)[0].title.indexOf('هنوز داده') >= 0, 'بی داده، صریح می‌گوید');
ok(bot.answer('یک چیزِ بی‌ربطِ نایاب', DATA)[0].title === 'چیزی پیدا نشد',
   'پرسشِ بی‌جواب، فهرستِ بلدی‌ها را می‌دهد');

// ── یکسان‌سازیِ نوشته ────────────────────────────────────────────────────
ok(bot.norm('كتاب ي') === bot.norm('کتاب ی'), 'ك/ی عربی با فارسی یکی شمرده می‌شود');
ok(bot.num('۱٬۲۳۴') === 1234, 'عددِ فارسیِ کاما‌دار خوانده می‌شود');

// ── قفلِ رمز — همان هشی که ‎PasswordHasher‎ی دات‌نت می‌سازد ────────────────
//
// ⚠️ این مهم‌ترین آزمونِ این فایل است: اگر شکلِ هش یا کدگذاریِ رمز یک سرِ سوزن
// فرق کند، کارمند رمزِ درستِ خودش را می‌زند و اپ بازش نمی‌کند — و هیچ‌کس
// نمی‌فهمد چرا. پس این‌جا یک هشِ واقعی با ‎PBKDF2-HMAC-SHA256‎ (۲۱۰٬۰۰۰ دور،
// رمزِ UTF-8) ساخته و با همان تابعی سنجیده می‌شود که در گوشی اجرا می‌شود.
// (‎crypto.subtle‎ در Node ۱۸ به بالا سراسری است، مثلِ مرورگر)
import { pbkdf2Sync } from 'node:crypto';

const PASS = 'رمزِ من 1234';
const salt = Buffer.from('0123456789abcdef');
const stored = 'pbkdf2$sha256$210000$' + salt.toString('base64') + '$' +
  pbkdf2Sync(Buffer.from(PASS, 'utf8'), salt, 210000, 32, 'sha256').toString('base64');

ok(await bot.verifyPassword(PASS, stored), 'رمزِ درست باز می‌کند');
ok(!(await bot.verifyPassword('1234', stored)), 'رمزِ غلط باز نمی‌کند');
ok(!(await bot.verifyPassword('x', 'not-a-hash')), 'رشتهٔ خراب هم باز نمی‌کند — نه استثنا');

// ── دو در به سرور ─────────────────────────────────────────────────────────
//
// ⚠️ چرا این‌جا قفل می‌شود: اپِ کارمند روی گوشیِ کسی است که هیچ‌وقت نمی‌تواند
// خطای شبکه را برای ما بخواند. اگر نشانی یک نویسه فرق کند، فقط یک صفحهٔ خالی
// می‌بیند. پس شکلِ هر دو نشانی و هر دو مسیر همین‌جا نوشته و سنجیده می‌شود.

{
  const d = bot.doorsFor({ srv: 'https://api.example.com', tok: 'k1', stn: 'pump2' });

  ok(d.length === 2, 'دو در دارد: پوشهٔ اختصاصی، و راهِ قدیمی');
  ok(d[0].name === 'station' && d[1].name === 'legacy', 'اول درِ تازه امتحان می‌شود');

  ok(d[0].url === 'wss://api.example.com/station?station=pump2&token=k1',
     'درِ تازه: /station با کد و رمزِ همان پمپ');
  ok(d[0].path === 'live', 'و مسیرش داخلِ پوشهٔ همان پمپ است');

  ok(d[1].url === 'wss://api.example.com/?token=k1', 'درِ قدیمی: همان ریشه با رمز');
  ok(d[1].path === 'stations/pump2-live', 'و مسیرِ قدیمیِ شاخهٔ مشترک');

  // هر پمپ باید نشانیِ خودش را بگیرد، وگرنه دو پمپ یک دفتر را می‌خوانند
  const other = bot.doorsFor({ srv: 'https://api.example.com', tok: 'k2', stn: 'pump3' });
  ok(other[0].url !== d[0].url && other[1].path !== d[1].path,
     'دو پمپ هرگز به یک نشانی نمی‌روند');

  ok(bot.doorsFor({ srv: 'api.example.com' })[0].url.startsWith('wss://'),
     'نشانیِ بی‌پیشوند، امن فرض می‌شود');
  ok(bot.doorsFor({ srv: 'http://192.168.1.9:4700' })[0].url.startsWith('ws://192.168.1.9:4700/station'),
     'شبکهٔ خانگی با ws:// می‌ماند — wss اجباری آن‌جا اصلاً وصل نمی‌شود');
  ok(bot.doorsFor({ srv: 'https://x/' })[1].url === 'wss://x',
     'اسلشِ آخر دو تا نمی‌شود');
  //  ⛔ کدِ پیش‌فرضِ مشترکی نیست (۱۴۰۵/۰۷/۱۳): کدِ نانوشته به هیچ پمپی نمی‌رود
  ok(!bot.doorsFor({ srv: 'https://x', tok: 'k' })[0].url.includes('pump1')
     && !bot.doorsFor({ srv: 'https://x', tok: 'k' })[1].path.includes('pump1'),
     'کدِ نانوشته دیگر «pump1» نمی‌شود');
  ok(!/\|\|\s*'pump1'/.test(require('node:fs').readFileSync(path.join(here, '..', 'kar', 'app.js'), 'utf8')),
     'اپِ کارمندان هیچ «|| pump1»ی ندارد');
}

// ══════════════════════════════════════════════════════════════════════════
//  «برنامه یک پیام بدهد» — کدام خبر تازه است
// ══════════════════════════════════════════════════════════════════════════
//
// خواستهٔ صریحِ صاحب ریپو: «وقتی که یک قرض‌دار اضافه برد یا کم مانده بود از
// حسابش، برنامه یک پیام بدهد — حتی اگر گوشی خاموش یا حتی اگر توی برنامه نبود
// هم پیام برود تا بفهمد.»
//
// ⚠️ قلبِ ماجرا همین تابع است. اگر اشتباه کند، یا هر بیست ثانیه زنگ می‌زند
// (و کارمند زنگ را بی‌صدا می‌کند) یا هیچ‌وقت زنگ نمی‌زند.

console.log('\n── خبرها ─────────────────────────────────────────────────');
{
  const A = { k: 'd7-stP-out', s: 'out', t: 'کریم — پطرولِ حسابش تمام شد' };
  const B = { k: 'd9-stD-low', s: 'low', t: 'سمیع — دیزلِ حسابش کم مانده' };

  const first = bot.freshAlerts([A, B], {});
  ok(first.fresh.length === 2, 'بارِ اول هر دو خبر تازه‌اند');

  const second = bot.freshAlerts([A, B], first.told);
  ok(second.fresh.length === 0, 'همان عکس دوباره ⇒ هیچ زنگی؛ وگرنه هر بیست ثانیه زنگ می‌زد');

  // حالِ بدتر ⇒ کلیدِ دیگر ⇒ خبرِ تازه
  const worse = bot.freshAlerts([{ k: 'd9-stD-out', s: 'out', t: 'سمیع — دیزلش تمام شد' }], second.told);
  ok(worse.fresh.length === 1, '«کم مانده ⇒ تمام شد» خبرِ تازهٔ خودش را می‌دهد');

  // تسویه، و بعد دوباره خراب شدن
  const cleared = bot.freshAlerts([], worse.told);
  ok(cleared.fresh.length === 0 && Object.keys(cleared.told).length === 0,
     'تسویه که شد، کلیدها فراموش می‌شوند');
  ok(bot.freshAlerts([A], cleared.told).fresh.length === 1,
     'حسابی که دوباره خراب شود، دوباره خبر می‌دهد — نه این‌که برای همیشه ساکت بماند');

  // فهرستِ خراب نباید چیزی را بخواباند
  ok(bot.freshAlerts(null, {}).fresh.length === 0, 'فهرستِ نبوده');
  ok(bot.freshAlerts([null, {}, { t: 'بی‌کلید' }], {}).fresh.length === 0,
     'خبرِ بی‌کلید شمرده نمی‌شود — وگرنه هر بار دوباره زنگ می‌زد');
}

// ══════════════════════════════════════════════════════════════════════
//  ابر — «دیگر از کسی آدرس نپرس»
// ══════════════════════════════════════════════════════════════════════
//
// خواستهٔ صریحِ صاحب ریپو: «برنامه پمپ یعقوبی کارمندان چرا ادرس اینترنتی
// میخان؟ این رو نخان.»
//
// چیزی که این‌جا قفل می‌شود: نشانیِ ابر دستی نمی‌شود، اپ اول ورود را
// نشان می‌دهد نه فرمِ نشانی، و راهِ کیو‌آر برداشته نشده.

console.log('\n── ابر و ورود ────────────────────────────────────────────');
{
  const { readFileSync } = await import("node:fs");
  const cloudSrc = readFileSync(new URL('../kar/cloud.js', import.meta.url), 'utf8');
  const htmlSrc  = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const appSrc   = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  const swSrc    = readFileSync(new URL('../kar/sw.js', import.meta.url), 'utf8');

  // ── نشانیِ ابر قفل است ───────────────────────────────────────────
  //  اگر روزی از localStorage یا نوارِ نشانی خوانده شود، هر کسی می‌تواند
  //  اپِ کارمند را به سرورِ خودش ببرد و توکنِ گوگلِ او را برداردَ.
  ok(/var CLOUD = 'https:\/\/api\.vill3n\.top'/.test(cloudSrc),
     'نشانیِ ابر در خودِ کد نوشته شده است');
  const afterCloud = cloudSrc.slice(cloudSrc.indexOf('var CLOUD'));
  ok(!/CLOUD\s*=\s*(localStorage|params|p\.get|location)/.test(afterCloud),
     'نشانیِ ابر از تنظیمات یا نوارِ نشانی خوانده نمی‌شود');

  // ── اپ اول ورود را نشان می‌دهد، نه فرمِ نشانی ────────────────────
  ok(/id="signinPane"/.test(htmlSrc), 'صفحهٔ ورود هست');
  ok(/show\('signinPane'\)/.test(appSrc), 'اپ صفحهٔ ورود را باز می‌کند');
  ok(!/show\(cfg\.srv \? 'lockPane' : 'setupPane'\)/.test(appSrc),
     'دیگر با نبودِ نشانی، فرمِ نشانی باز نمی‌شود');

  // ── ولی راهِ کیو‌آر برداشته نشده ─────────────────────────────────
  //  ⚠️ این سنجه عمدی است. پمپی که برنامه‌اش به‌روز نشده و جایی که
  //  اینترنت نیست، فقط همین را دارند.
  ok(/id="setupPane"/.test(htmlSrc), 'راهِ کیو‌آر هنوز هست');
  ok(/btnManual/.test(appSrc) && /btnManual/.test(htmlSrc),
     'دکمهٔ «اینترنت ندارم» به راهِ کیو‌آر می‌برد');
  ok(/readUrl\s*\(\s*\)/.test(appSrc), 'نشانیِ داخلِ کیو‌آر هنوز خوانده می‌شود');

  // ── کارمند رمزِ فقط‌خواندنی می‌گیرد، نه رمزِ برنامه ──────────────
  ok(/home\.readKey/.test(appSrc), 'رمزِ فقط‌خواندنیِ سرور از ابر برداشته می‌شود');

  // ── سرویس‌ورکر فایلِ تازه را می‌شناسد ─────────────────────────────
  //  بی این، گوشیِ کارمند نسخهٔ قدیمی را نگه می‌دارد و cloud.js هرگز
  //  نمی‌رسد — اپ بی‌صدا همان فرمِ قدیمی را نشان می‌دهد.
  ok(/'\.\/cloud\.js'/.test(swSrc), 'cloud.js در فهرستِ سرویس‌ورکر هست');
  ok(!/pump-kar-v1'/.test(swSrc), 'شمارهٔ کش بالا رفته است');

  // ── اپ می‌گوید کدام برنامه است ───────────────────────────────────
  //
  // ⛔ باگی که این می‌بندد: سرور نشست را به بخشِ برنامه مهر می‌زند
  //    (`tokens.app`) و توکنِ یک بخش در بخشِ دیگر **پیدا نمی‌شود**.
  //    این اپ هیچ‌وقت نمی‌گفت کیست، پس نشستش «دکان» می‌شد و همان
  //    لحظه `GET /api/pump/me` می‌گفت «چنین نشستی نیست» — یعنی
  //    «صاحبِ پمپ هستم» تا امروز اصلاً کار نمی‌کرد.
  const calls = [];
  const realFetch = globalThis.fetch;
  globalThis.fetch = async (url, opt) => {
    calls.push({ url: String(url), opt });
    if (/\/auth\/google$/.test(url)) {
      return new Response(JSON.stringify({
        accessToken: 'tok-a', refreshToken: 'tok-r', accessExpiresAt: Date.now() + 3600e3,
        user: { name: 'کارمند', email: 'k@example.com' },
      }), { status: 200 });
    }
    if (/\/pump\/me$/.test(url)) {
      return new Response(JSON.stringify({
        home: { url: 'wss://home.example', readKey: 'read-k', station: 'ac-one' },
      }), { status: 200 });
    }
    return new Response('{}', { status: 404 });
  };
  try {
    const cloud = require(path.join(here, '..', 'kar', 'cloud.js'));
    await cloud.signInWithGoogle('id-token-from-google');
    const login = calls.find(c => /\/auth\/google$/.test(c.url));
    ok(!!login, 'ورود با گوگل به همان مسیرِ ابر می‌رود');
    ok(JSON.parse(login.opt.body).app === 'pump',
       'بدنهٔ ورود می‌گوید این برنامه پمپ است');
    ok((login.opt.headers || {})['X-App-Id'] === 'tohid-pump-app',
       'هدرِ X-App-Id هم روی همان درخواست هست');

    //  و روی **هر** درخواست، نه فقط ورود
    //  (مستقیم `call`، چون `myStation` نشستِ ذخیره‌شده می‌خواهد و
    //   این‌جا localStorage نیست)
    await cloud.call('GET', '/api/pump/me').catch(() => {});
    const home = calls.find(c => /\/pump\/me$/.test(c.url));
    ok(home && (home.opt.headers || {})['X-App-Id'] === 'tohid-pump-app',
       'هر درخواستِ دیگری هم شناسهٔ برنامه را می‌برد');
  } finally { globalThis.fetch = realFetch; }
}

// ══════════════════════════════════════════════════════════════════════
//  ورود با ایمیل و رمز — «صاحبِ پمپ هستم» بی گوگل
// ══════════════════════════════════════════════════════════════════════
//
// ⛔ دو دلیلِ سنجیده، نه حدس:
//   ۱) `googleClientId` روی سرور می‌تواند **خالی** باشد (پیش‌فرضش همین
//      است؛ `/api/config` را زدیم و دیدیم). آن وقت صفحهٔ ورود فقط
//      می‌گفت «ورود با گوگل روی این سرور تنظیم نشده است» و صاحبِ پمپ
//      هیچ دری نداشت.
//   ۲) حسابی که در برنامهٔ کامپیوتر با **ایمیل و رمز** ساخته می‌شود
//      اصلاً حسابِ گوگلی نیست — پس همان آدم روی گوشی‌اش وارد نمی‌شد،
//      در حالی که قاعدهٔ «یک سرور، یک حساب» می‌گوید باید بتواند.

console.log('\n── ورود با ایمیل و رمز ───────────────────────────────────');
{
  const { readFileSync } = await import("node:fs");
  const htmlSrc = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const appSrc  = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');

  ok(/id="inEmail"/.test(htmlSrc) && /id="inPw"/.test(htmlSrc),
     'کادرِ ایمیل و رمز در صفحهٔ ورود هست');
  //  ⚠️ `inPass` مالِ صفحهٔ قفل است و شناسهٔ تکراری یعنی یکی از دو کادر
  //  بی‌صدا از کار می‌افتد — همین یک بار پیش آمد و همین‌جا گرفته شد.
  ok((htmlSrc.match(/id="inPass"/g) || []).length === 1,
     'شناسهٔ کادرِ رمزِ قفل تکراری نشده است');
  ok(/btnPassIn/.test(appSrc) && /btnForgot/.test(appSrc),
     'دکمهٔ ورود و «رمزم را فراموش کرده‌ام» سیم‌کشی شده‌اند');
  //  ⛔ راهِ گوگل برداشته نشد
  ok(/id="gBtn"/.test(htmlSrc) && /signInWithGoogle/.test(appSrc),
     'راهِ گوگل هنوز سرِ جایش است');

  const calls = [];
  const realFetch = globalThis.fetch;
  globalThis.fetch = async (url, opt) => {
    calls.push({ url: String(url), opt });
    if (/\/auth\/login$/.test(url)) {
      return new Response(JSON.stringify({
        accessToken: 'tok-a', refreshToken: 'tok-r', accessExpiresAt: Date.now() + 3600e3,
        user: { name: 'صاحبِ پمپ', email: 'p@example.com' },
      }), { status: 200 });
    }
    if (/password\/forgot$/.test(url)) return new Response('{"ok":true}', { status: 200 });
    return new Response('{}', { status: 404 });
  };
  try {
    const cloud = require(path.join(here, '..', 'kar', 'cloud.js'));
    const s = await cloud.signInWithPassword(' p@example.com ', 'Salam12345');
    const login = calls.find(c => /\/auth\/login$/.test(c.url));
    ok(!!login, 'ورود با رمز به /api/auth/login می‌رود');
    const body = JSON.parse(login.opt.body);
    ok(body.app === 'pump', 'بدنه می‌گوید این برنامه پمپ است');
    ok(body.email === 'p@example.com', 'فاصله‌های دورِ ایمیل بریده می‌شوند');
    ok((login.opt.headers || {})['X-App-Id'] === 'tohid-pump-app',
       'هدرِ X-App-Id روی ورودِ رمزی هم هست');
    ok(s && s.token === 'tok-a' && s.refresh === 'tok-r', 'نشست نشست');

    await cloud.forgotPassword('p@example.com');
    const forgot = calls.find(c => /password\/forgot$/.test(c.url));
    ok(!!forgot && JSON.parse(forgot.opt.body).app === 'pump',
       '«رمزم را فراموش کرده‌ام» هم به بخشِ پمپ می‌رود');

    //  ⛔ رمز هیچ‌جا ذخیره نمی‌شود — نه در نشست، نه در حافظهٔ ماژول
    ok(!JSON.stringify(s).includes('Salam12345'), 'رمز در نشست نمی‌نشیند');
  } finally { globalThis.fetch = realFetch; }
}

// ══════════════════════════════════════════════════════════════════════
//  کدِ پمپ — «هر کسی که برنامه را نصب می‌کند باید آن کد را بزند»
// ══════════════════════════════════════════════════════════════════════
//
// خواستهٔ صریحِ صاحب ریپو (۱۴۰۵/۰۶/۲۶): «برای هر پمپ یک کد باشد که در
// اندروید و آیفون بزند، حساب‌های همان پمپ را نشان بدهد و با پمپ‌های دیگر
// قاطی نشود — این را خیلی جدی بگیر.»

console.log('\n── کدِ پمپ و جداسازیِ پمپ‌ها ─────────────────────────────');
{
  const { readFileSync } = await import("node:fs");
  const cloudSrc = readFileSync(new URL('../kar/cloud.js', import.meta.url), 'utf8');
  const htmlSrc  = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const appSrc   = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  const swSrc    = readFileSync(new URL('../kar/sw.js', import.meta.url), 'utf8');
  const apkYml   = readFileSync(new URL('../.github/workflows/build-kar-apk.yml', import.meta.url), 'utf8');
  const cloud    = require(path.join(here, '..', 'kar', 'cloud.js'));

  // ── صفحهٔ اول کدِ پمپ است ─────────────────────────────────────────
  ok(/id="codePane"/.test(htmlSrc) && /id="inCode"/.test(htmlSrc) && /id="btnJoin"/.test(htmlSrc),
     'صفحهٔ «کدِ پمپ» با کادر و دکمه هست');
  const bootPart = appSrc.slice(appSrc.indexOf('function boot()'));
  ok(/else \{[\s\S]{0,400}show\('codePane'\)/.test(bootPart),
     'بی هیچ تنظیمی، اولین صفحه کدِ پمپ است — نه گوگل، نه فرمِ نشانی');
  ok(/btnGoogleWay/.test(htmlSrc) && /btnGoogleWay/.test(appSrc), 'راهِ گوگل از همان صفحه در دسترس است');
  ok(htmlSrc.indexOf('id="codePane"') < htmlSrc.indexOf('id="signinPane"'), 'کدِ پمپ پیش از ورودِ گوگل می‌آید');

  // ── کد به ابر می‌رود و فقط نشانی و رمزِ خواندنِ همان پمپ برمی‌گردد ──
  ok(/\/api\/pump\/public\/join/.test(cloudSrc), 'کد از درِ عمومیِ join می‌رود');
  ok(!/\/api\/pump\/public\/join[^\n]*token/.test(cloudSrc), 'برای join هیچ توکنی فرستاده نمی‌شود');
  ok(cloud.normalizeCode(' k7pm-3xq2 ') === 'K7PM3XQ2', 'کدِ کوچک و خط‌تیره‌دار یکسان می‌شود');
  ok(cloud.formatCode('K7PM3XQ2') === 'K7PM-3XQ2', 'کد برای نمایش خط‌تیره می‌گیرد');
  //  ⛔ کدِ هشت‌رقمی (۱۴۰۵/۰۷/۱۴): رقمِ فارسی و عربی هم پذیرفته است
  ok(cloud.normalizeCode('۴۸۲۹-۱۷۳۶') === '48291736', 'رقمِ فارسی لاتین می‌شود');
  ok(cloud.normalizeCode('٤٨٢٩ ١٧٣٦') === '48291736', 'رقمِ عربی و فاصله هم');
  ok(cloud.formatCode('48291736') === '4829-1736', 'کدِ هشت‌رقمی برای نمایش خط‌تیره می‌گیرد');

  // ── رفتار با سرورِ ساختگی ──────────────────────────────────────────
  const calls = [];
  const realFetch = globalThis.fetch;
  globalThis.fetch = async (url, opt) => {
    calls.push({ url: String(url), opt });
    const body = opt && opt.body ? JSON.parse(opt.body) : {};
    if (/\/join$/.test(url)) {
      if (body.code === 'K7PM3XQ2')
        return new Response(JSON.stringify({ ok: true, station: { code: 'ac-one', name: 'پمپِ یک' },
          home: { url: 'wss://a.example', readKey: 'read-a', station: 'ac-one' }, cloudLiveAt: 5 }), { status: 200 });
      return new Response(JSON.stringify({ error: { code: 'bad_access_code', message: 'این کد به هیچ پمپی نمی‌رسد' } }), { status: 404 });
    }
    if (/\/live\?code=K7PM3XQ2$/.test(url))
      return new Response(JSON.stringify({ ok: true, updatedAt: 7, live: { seq: 9, station: { name: 'پمپِ یک' } } }), { status: 200 });
    return new Response('{}', { status: 404 });
  };
  try {
    const st = await cloud.joinWithCode('k7pm-3xq2');
    ok(st && st.code === 'ac-one' && st.home.url === 'wss://a.example' && st.home.readKey === 'read-a',
       'کدِ درست ⇒ نشانی و رمزِ خواندنِ همان پمپ');
    ok(st.accessCode === 'K7PM3XQ2' && st.cloudLiveAt === 5, 'کد و تازگیِ عکسِ ابری همراهش می‌آید');
    ok(calls[0].url === 'https://api.vill3n.top/api/pump/public/join' && !(calls[0].opt.headers || {}).Authorization,
       'join به نشانیِ قفل‌شدهٔ ابر و بی‌توکن می‌رود');
    let failed = null;
    try { await cloud.joinWithCode('AAAA-AAAA'); } catch (e) { failed = e; }
    ok(failed && failed.status === 404, 'کدِ غلط ⇒ خطای ۴۰۴ با پیامِ سرور');
    let short = null;
    try { await cloud.joinWithCode('ABC'); } catch (e) { short = e; }
    ok(short && short.code === 'bad_access_code' && calls.length === 2, 'کدِ کوتاه اصلاً به سرور نمی‌رود');
    const lv = await cloud.cloudLive('k7pm-3xq2');
    ok(lv && lv.live.seq === 9 && lv.updatedAt === 7, 'عکسِ ابری با همان کد می‌آید');
  } finally { globalThis.fetch = realFetch; }

  // ── جداسازی: هر پمپ کلیدِ خودش ──────────────────────────────────────
  ok(/function stnKey\(suffix\)/.test(appSrc) && /stnKey\('snap'\)/.test(appSrc) && /stnKey\('told'\)/.test(appSrc),
     'عکس و خبرهای گفته‌شده زیرِ کلیدِ همان پمپ می‌نشینند');
  ok(!/localStorage\.setItem\(KEY \+ '\.snap'/.test(appSrc), 'کلیدِ مشترکِ قدیمیِ عکس دیگر نوشته نمی‌شود');
  ok(/function switchStation\(stn\)[\s\S]{0,600}removeItem\(stnKey\('snap'\)\)/.test(appSrc),
     'رفتن به پمپِ دیگر عکسِ پمپِ قبلی را پاک می‌کند');
  ok(/function forgetAll\(/.test(appSrc) && /function askLeave\(\)[\s\S]{0,600}askSure\([\s\S]{0,400}if \(yes\) forgetAll\(''\)/.test(appSrc),
     '«پمپِ دیگر» همه‌چیز را پاک می‌کند و به صفحهٔ کد برمی‌گردد — فقط پس از «بله»');
  //  ⛔ صاحب ریپو (۱۴۰۵/۰۷/۱۶): «⇄ را می‌زنم بیرون می‌شود و تایید نمی‌آید»
  ok(/btnForget[\s\S]{0,300}askLeave\(\)/.test(appSrc) && /\$\('btnOther'\)\.addEventListener\('click', askLeave\)/.test(appSrc)
     && !/addEventListener\('click', function \(\) \{ forgetAll\(''\); \}\)/.test(appSrc),
     '⛔ هر دو درِ خروج (⇄ و صفحهٔ قفل) پیش از پاک کردن تایید می‌خواهند');
  //  ⛔ «حساب‌ها» رمزِ برنامهٔ کامپیوتر را هر بار می‌خواهد؛ بی رمز باز نمی‌شود
  //  عکسِ رمزشده (۱۴۰۵/۰۷/۲۳): همان قاعده، و کلید فقط در حافظهٔ همین اجرا
  ok(/function ownerOk\(\) \{\s*if \(isSealed\(data\)\) return !!ownerKey && !!ownerOpen && ownerPassed === data\.gate;\s*return !!data && !!data\.gate && ownerPassed === data\.gate;/.test(appSrc)
     && !/localStorage\.setItem\(stnKey\('ok'\)/.test(appSrc)
     && !/localStorage\.setItem\([^)]*ownerKey/.test(appSrc),
     '⛔ «حساب‌ها» فقط با رمزِ درستِ همین اجرا باز است؛ بی رمزِ برنامه باز نمی‌شود و رمز روی گوشی نمی‌ماند');
  //  ⛔ نشانِ برنامه داخلِ صفحه است — پوشهٔ icons در فایلِ نصبِ اندروید نیست
  {
    const html = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
    ok(!/<img[^>]+icons\//.test(html) && /--logo:url\(data:image\/png;base64,/.test(html),
       '⛔ نشانِ سربرگ و صفحهٔ کد از خودِ صفحه است، نه ./icons (در اندروید شکسته دیده می‌شد)');
  }
  //  ⛔ هر حساب دو دفتر دارد و گوشی هر دو را نشان می‌دهد
  ok(/function shownBooks\(a\)/.test(appSrc) && !/data-book=/.test(appSrc) && /var bs = shownBooks\(a\), bk = bs\[k \|\| 0\]/.test(appSrc),
     '⛔ یک حساب = یک واحد از روی داده (بی دکمهٔ «واحد تیل / واحد پول») و PDF همان دفترِ روی صفحه است');
  ok(/function acceptSnapshot\(/.test(appSrc) && /\(v\.seq \|\| 0\) < data\.seq/.test(appSrc),
     'عکسِ کهنه (چه از ابر چه از خانه) جای تازه را نمی‌گیرد');
  ok(/function cloudFallback\(/.test(appSrc) && /if \(!wsLive\) \{ live\(false, waitingText\(\)\); cloudPoll\(true\); \}/.test(appSrc),
     'عکسِ سرورِ حساب هم‌زمان با سوکت پرسیده می‌شود، نه پس از چند شکست');
  ok(/openTimer = setTimeout\([\s\S]{0,80}nextDoor\(my\)[\s\S]{0,20}OpenWait\)/.test(appSrc),
     'سوکتی که جواب نمی‌دهد مهلت دارد — مرورگر خودش هیچ‌وقت نمی‌گوید');
  ok(/function blockedDoor\(/.test(appSrc) && /location\.protocol !== 'https:'/.test(appSrc),
     'درِ ws:// روی صفحهٔ https امتحان نمی‌شود (Mixed Content)');
  ok(/name: 'tunnel'/.test(appSrc) && /doorsFor\(\{ srv: TUNNEL/.test(appSrc),
     'درِ سوم همان سرورِ خانگی از راهِ تونلِ قفل‌شده است');
  ok(/viaCloud && data && !fromCloud/.test(appSrc),
     'عکسِ سرورِ حساب جای عکسِ زندهٔ هم‌شماره را نمی‌گیرد');
  ok(/signal: ctl \? ctl\.signal/.test(cloudSrc) && /CallWait/.test(cloudSrc),
     'درخواستِ سرورِ حساب مهلت دارد و تا ابد منتظر نمی‌گذارد');
  ok(/status === 404[\s\S]{0,120}forgetAll\(/.test(appSrc), 'کدِ عوض‌شده ⇒ این گوشی بیرون می‌رود');

  // ── فایلِ نصبِ اندروید cloud.js را دارد ─────────────────────────────
  ok(/cp kar\/index\.html kar\/app\.js kar\/cloud\.js kar\/update\.js kar\/manifest\.json/.test(apkYml),
     'cloud.js داخلِ فایلِ نصبِ اندروید می‌رود — بی آن، کدِ پمپ در اپِ نصبی کار نمی‌کرد');
  ok(!/pump-kar-v3'/.test(swSrc), 'شمارهٔ کشِ سرویس‌ورکر بالا رفته است');
}

// ══════════════════════════════════════════════════════════════════════
//  دو در: «حساب‌های پمپ» و «کارمندان»
// ══════════════════════════════════════════════════════════════════════
console.log('\n── دو در ─────────────────────────────────────────────────');
{
  const { readFileSync } = await import("node:fs");
  const htmlSrc = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const appSrc  = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  ok(/id="paneHome"/.test(htmlSrc) && /class="door owner"/.test(htmlSrc) && /class="door staff"/.test(htmlSrc),
     'صفحهٔ خانه دو در دارد: حساب‌های پمپ و کارمندان');
  ok(/id="paneDash"/.test(htmlSrc) && /id="bannerBox"/.test(htmlSrc), 'داشبوردِ حساب‌ها با چهار عددِ نوار هست');
  ok(/id="paneStaff"/.test(htmlSrc) && /id="staffList"/.test(htmlSrc), 'درِ کارمندان چراغِ هر قرض‌دار را دارد');
  ok(/var NAVS = \{[\s\S]*owner:[\s\S]*staff:/.test(appSrc), 'هر در نوارِ خودش را دارد');
  ok(/stnKey\('mode'\)/.test(appSrc), 'درِ انتخاب‌شده زیرِ کلیدِ همان پمپ می‌ماند');
  ok(/mode = '';\s*\}/.test(appSrc.slice(appSrc.indexOf('function switchStation'))), 'رفتن به پمپِ دیگر در را فراموش می‌کند');
  ok(/PumpAndroid\.boot\('ready'\)/.test(appSrc), 'پردهٔ لودینگِ اندروید با «ready» برداشته می‌شود');
  // ربات بخش‌های تازه را می‌شناسد
  for (const id of ['parcha', 'waraq', 'debtrasid', 'parcharasid', 'attendance'])
    ok(new RegExp(id + ':\\s*\\[').test(appSrc), 'ربات واژه‌های بخشِ ' + id + ' را دارد');
  ok(!/pump-kar-v4'/.test(readFileSync(new URL('../kar/sw.js', import.meta.url), 'utf8')), 'شمارهٔ کش بالا رفته');
}

// ══════════════════════════════════════════════════════════════════════
//  به‌روزرسانیِ خودکار از گیت‌هاب — برنامه و سایت
// ══════════════════════════════════════════════════════════════════════
console.log('\n── به‌روزرسانیِ خودکار ───────────────────────────────────');
{
  const { readFileSync } = await import("node:fs");
  const updSrc  = readFileSync(new URL('../kar/update.js', import.meta.url), 'utf8');
  const htmlSrc = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const swSrc   = readFileSync(new URL('../kar/sw.js', import.meta.url), 'utf8');
  const apkYml  = readFileSync(new URL('../.github/workflows/build-kar-apk.yml', import.meta.url), 'utf8');
  const pagesYml= readFileSync(new URL('../.github/workflows/deploy-pages.yml', import.meta.url), 'utf8');
  const javaSrc = readFileSync(new URL('../android/app/src/main/java/top/yaqobipump/app/MainActivity.java', import.meta.url), 'utf8');
  const upd = require(path.join(here, '..', 'kar', 'update.js'));

  ok(/var SITE = 'https:\/\/yaqobipump\.top\/kar\/'/.test(updSrc), 'نشانیِ سایت در خودِ کد قفل است');
  ok(!/SITE\s*=\s*(localStorage|location|p\.get)/.test(updSrc.slice(updSrc.indexOf('var SITE'))), 'نشانی از تنظیمات خوانده نمی‌شود');
  ok(/<script src="\.\/update\.js">/.test(htmlSrc) && /id="updBar"/.test(htmlSrc), 'update.js و نوارِ نسخهٔ تازه در صفحه‌اند');
  ok(/'\.\/update\.js'/.test(swSrc) && !/pump-kar-v5'/.test(swSrc), 'update.js در سرویس‌ورکر و شمارهٔ کش بالا رفته');
  ok(/version\.json\(\\\?\|\$\)/.test(swSrc) || /version\\\.json/.test(swSrc), 'version.json هیچ‌وقت از کش نمی‌آید');
  ok(/kar\/update\.js/.test(apkYml) && /assets\/www\/version\.json/.test(apkYml) && /git rev-list --count HEAD/.test(apkYml),
     'فایلِ نصب update.js و version.json (شمارِ کامیت‌ها) را دارد');
  ok(/kar\/version\.json/.test(pagesYml) && /git rev-list --count HEAD/.test(pagesYml) && /kar-latest', 'version\.txt'/.test(pagesYml),
     'سایت kar/version.json را با همان شماره و نسخهٔ فایلِ نصب می‌سازد');
  ok(/updateOk\(\)/.test(updSrc), 'سالم بالا آمدن به پوسته گفته می‌شود (وگرنه آپدیت دور می‌ریخت)');
  for (const m of ['updateFileBegin', 'updateFileCommit', 'updateFinish', 'openUrl', 'multiComplete'])
    ok(javaSrc.includes(m + '('), 'پوسته ' + m + ' دارد');
  ok(javaSrc.includes('www/version.json'), 'پوسته نسخهٔ همراهِ نصب را از version.json می‌خواند');
  //  ⛔ ۱۴۰۵/۰۷/۱۶: کفِ ۲۰۰ بایتیِ یکسان version.json را (~۱۲ بایت) رد می‌کرد و هیچ آپدیتِ وبی نمی‌نشست
  ok(/static long minBytes\(String name\)\s*\{\s*return "version\.json"\.equals\(name\) \? 5 : 200;/.test(javaSrc)
     && /part\.length\(\) < minBytes\(currentName\)/.test(javaSrc) && /x\.length\(\) < minBytes\(name\)/.test(javaSrc)
     && !/length\(\) < 200\)/.test(javaSrc),
     '⛔ پوسته version.json ِ چندبایتی را رد نمی‌کند (کفِ اندازه برای هر فایل)');
  ok(JSON.stringify({ v: '1234' }).length >= 5 && JSON.stringify({ v: '1234' }).length < 200, 'version.json واقعاً زیرِ ۲۰۰ بایت است');
  ok(/if \(v > runningV && v > staged\)/.test(updSrc) && /staged = v;/.test(updSrc),
     '⛔ نسخه‌ای که همین اجرا نوشته، دوباره گرفته نمی‌شود');
  ok(upd.verCmp('1.0.12', '1.0.8') === 1 && upd.verCmp('1.0.8', '1.0.8') === 0 && upd.num('1234') === 1234, 'مقایسهٔ نسخه درست است');
  ok(JSON.stringify(upd.FILES) === JSON.stringify(['index.html', 'app.js', 'cloud.js', 'update.js', 'manifest.json']),
     'هر پنج فایلِ اپ با هم به‌روز می‌شوند');
}

// ══ خبر به گوشیِ بسته — پوش (آیفون) و تونل (اندروید) ═══════════════════════
//  ۱۴۰۵/۰۷/۱۳: تا امروز سرویس‌ورکر رویدادِ ‎push‎ نداشت و هیچ گوشی‌ای جایی
//  ثبت نمی‌شد، پس آیفونِ بسته هیچ‌وقت خبر نمی‌گرفت؛ و کارِ پس‌زمینهٔ اندروید
//  فقط نشانیِ شبکهٔ پمپ را می‌زد. سنجهٔ زنده‌اش (سرورِ واقعی + کرومیوم +
//  بازکردنِ بستهٔ رمزشده) ‎test/station-push.mjs‎ در ریپوی ‎server‎ است.
console.log('\n— خبر به گوشیِ بسته');
{
  const { readFileSync } = await import("node:fs");
  const appSrc = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  const swSrc  = readFileSync(new URL('../kar/sw.js', import.meta.url), 'utf8');
  const alerts = readFileSync(new URL('../android/app/src/main/java/top/yaqobipump/app/Alerts.java', import.meta.url), 'utf8');
  const kar = require(path.join(here, '..', 'kar', 'app.js'));

  ok(kar.TUNNEL === 'https://api.vill3n.top', 'نشانیِ تونل همان نشانیِ قفل‌شدهٔ cloud.js است');
  ok(!/TUNNEL\s*=\s*(localStorage|location|p\.get|cfg)/.test(appSrc), 'نشانیِ تونل از تنظیمات خوانده نمی‌شود');
  const b = kar.pushBases({ srv: 'ws://192.168.1.9:4701' });
  ok(b[0] === 'http://192.168.1.9:4701' && b[1] === kar.TUNNEL && b.length === 2, 'ثبتِ پوش اول نشانیِ خانگی، بعد تونل');
  ok(kar.pushBases({ srv: 'wss://api.vill3n.top' }).length === 1, 'نشانیِ تکراری دو بار امتحان نمی‌شود');
  ok(kar.pushBases({}).join() === kar.TUNNEL, 'بی نشانیِ خانگی هم (فقط کدِ پمپ) از تونل ثبت می‌شود');
  ok(kar.b64uBytes('AQID_-8').length === 5 && kar.b64uBytes('AQID_-8')[3] === 0xff, 'کلیدِ VAPID درست به بایت می‌رسد');
  ok(/self\.addEventListener\('push'/.test(swSrc) && /showNotification/.test(swSrc), 'سرویس‌ورکر رویدادِ push دارد و اعلان نشان می‌دهد');
  ok(/notificationclick/.test(swSrc), 'زدنِ اعلان اپ را باز می‌کند');
  ok(!/pump-kar-v8'/.test(swSrc), 'شمارهٔ کشِ سرویس‌ورکر بالا رفته');
  ok(/\/api\/stations\/' \+ encodeURIComponent\(stn\) \+ '\/push\?token='/.test(appSrc), 'ثبت با رمزِ خواندنِ همان پمپ');
  ok(/if \(cfg\.stn && cfg\.stn !== next\) dropPush\(cfg\)/.test(appSrc) && /sub\.unsubscribe\(\)/.test(appSrc),
     '⛔ رفتن به پمپِ دیگر اشتراکِ پوشِ پمپِ قبلی را باطل می‌کند');
  ok(/!hasBackground\(\)/.test(appSrc.slice(appSrc.indexOf('function pushCan'))), 'روی اندروید کارِ پس‌زمینهٔ خودش؛ پوش دوباره نمی‌رود');
  ok(/static final String TUNNEL = "https:\/\/api\.vill3n\.top";/.test(alerts), 'اندروید: نشانیِ تونل در کد قفل است');
  ok(/alerts = fetch\(TUNNEL, token, station\)/.test(alerts), 'اندروید: نشانیِ خانگی جواب نداد ⇒ همان سرور از تونل');
  ok(/if \(\(s\.isEmpty\(\) && t\.isEmpty\(\)\) \|\| st\.isEmpty\(\)\) cancel\(c\); else schedule\(c\);/.test(alerts),
     'اندروید: بی نشانیِ خانگی ولی با رمز، کار چیده می‌ماند');
  ok(!/"pump1"/.test(alerts) && /if \(station\.isEmpty\(\)\) return 0;/.test(alerts),
     '⛔ اندروید: کدِ خالی به هیچ پمپی نمی‌رود — دیگر «pump1»ی پیش‌فرض نیست');
}

// ══ بازبینیِ دومِ ۱۴۰۵/۰۷/۱۶ — پنج باگِ اپِ گوشی ═════════════════════════════
console.log('\n— بازبینیِ دوم (۱۴۰۵/۰۷/۱۶)');
{
  const { readFileSync } = await import("node:fs");
  const appSrc = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  const alerts = readFileSync(new URL('../android/app/src/main/java/top/yaqobipump/app/Alerts.java', import.meta.url), 'utf8');
  const loadFn = appSrc.slice(appSrc.indexOf('function load()'), appSrc.indexOf('function save()'));
  ok(/toldKeys = JSON\.parse\(localStorage\.getItem\(stnKey\('told'\)\)/.test(loadFn),
     '⛔ «خبرهای گفته‌شده» پس از خواندنِ کدِ پمپ خوانده می‌شوند (وگرنه هر باز شدن دوباره اعلان)');
  ok(!/^\s*try \{ toldKeys = JSON\.parse\(localStorage\.getItem\(TOLD\(\)\)/m.test(appSrc),
     'خواندنِ پیش از ‎load()‎ (با کلیدِ خالی) دیگر نیست');
  const cf = appSrc.slice(appSrc.indexOf('function cloudFallback'), appSrc.indexOf('ورود با گوگل'));
  ok(/var my = \+\+cloudGen, asked = cfg\.code;/.test(cf) && (cf.match(/my !== cloudGen \|\| asked !== cfg\.code/g) || []).length === 2,
     '⛔ جوابِ دیررسِ سرورِ حساب برای پمپِ قبلی روی پمپِ تازه نمی‌نشیند');
  const rl = appSrc.slice(appSrc.indexOf('function resetLink'), appSrc.indexOf('function chips'));
  ok(/cloudGen\+\+; cloudBusy = false;/.test(rl), 'پمپِ تازه درخواستِ ابرِ قبلی را بی‌اثر می‌کند و منتظرش نمی‌ماند');
  const nd = appSrc.slice(appSrc.indexOf('function nextDoor'), appSrc.indexOf('function schedule'));
  ok(/\}\s*[\s\S]*rejected = 0;\s*schedule\(\);/.test(nd) && nd.indexOf('rejected = 0;') > nd.indexOf('} else {'),
     '⛔ شمارِ ردِ درها مالِ همان دور است («رمز پذیرفته نشد»ِ دروغ نیست)');
  const ad = appSrc.slice(appSrc.indexOf('function adoptStation'), appSrc.indexOf('function resetLink'));
  ok(/var moved = nextStn !== cfg\.stn;/.test(ad) && /if \(moved && \$\('appPane'\)[\s\S]*\) openApp\(\);/.test(ad),
     '⛔ پوشهٔ پمپ عوض شد وقتی اپ باز است ⇒ اپ از نو برای پمپِ تازه، نه اپِ یخ‌زده روی عکسِ قبلی');

  //  ⛔ «کارمندان آزاد، حساب‌ها با رمزِ برنامه» (۱۴۰۵/۰۷/۱۶)
  const sm = appSrc.slice(appSrc.indexOf('function setMode'), appSrc.indexOf('function buildNav'));
  ok(/if \(m === 'owner' && !ownerOk\(\)\) \{ askOwner\(\); return; \}/.test(sm),
     '⛔ درِ «حساب‌ها» بی رمزِ برنامه باز نمی‌شود');
  ok(!/staff'[^\n]*askOwner/.test(sm), 'درِ «کارمندان» هیچ رمزی نمی‌پرسد');
  const rd = appSrc.slice(appSrc.indexOf('  function renderActive() {'), appSrc.indexOf('function clearOwnerPanes'));
  const guarded = rd.match(/else if \(mode === 'owner' && ownerOk\(\)\) \{([^}]+)\}/);
  ok(guarded && ['renderDebtors', 'renderSections', 'renderDash'].every(name =>
      guarded[1].includes(name + '();') && rd.split(name + '();').length === 2) &&
      rd.includes("if (mode !== 'owner' || !ownerOk()) clearOwnerPanes();"),
     '⛔ دادهٔ «حساب‌ها» پیش از رمز حتی در صفحهٔ پنهان هم نوشته نمی‌شود');
  ok(/answer\(q, mode === 'owner' && ownerOk\(\) \? data : staffView\(data\)\)/.test(appSrc),
     '⛔ ربات در درِ کارمندان فقط قرض‌داران و مخزن را می‌بیند');
  ok(appSrc.indexOf("show('lockPane')") === appSrc.lastIndexOf("show('lockPane')") && /function askOwner/.test(appSrc),
     'صفحهٔ رمز فقط از یک در باز می‌شود (‎askOwner‎)');
  const sh = appSrc.slice(appSrc.indexOf('function show(which)'), appSrc.indexOf('function show(which)') + 600);
  ok(/if \(!st\.equals\(prefs\(c\)\.getString\(K_STATION, ""\)\)\) ed\.remove\(K_SEEN\);/.test(alerts),
     '⛔ اندروید: پمپِ دیگر ⇒ «گفته‌شده»های پمپِ قبلی پاک');
}

// ══ ⛔ اپِ گوشی پیام‌رسان ندارد (۱۴۰۵/۰۷/۱۶) ═══════════════════════════════
// خواستهٔ صاحب ریپو: «پیام‌رسان‌های برنامهٔ اندروید و آیفون را بردار، لازمشان
// ندارم؛ ولی از سایتِ کیو‌آر و خودِ برنامهٔ کامپیوتر باشند.»
{
  console.log('\n══ اپِ گوشی پیام‌رسان ندارد');
  const { readFileSync } = await import("node:fs");
  const appSrc = readFileSync(new URL('../kar/app.js', import.meta.url), 'utf8');
  const html = readFileSync(new URL('../kar/index.html', import.meta.url), 'utf8');
  const kar = require(path.join(here, '..', 'kar', 'app.js'));
  const code = appSrc.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1');
  ok(!/paneChat|chatUrl|chatSend|mergeChat|\/chat\b/.test(code), 'در کدِ اپ هیچ گفت‌وگو و هیچ درخواستی به «/chat» نیست');
  ok(!/paneChat|btnChat|chatList/.test(html), 'در صفحه هیچ درِ «گروه» و کادرِ پیامی نیست');
  ok(kar.chatUrl === undefined && kar.mergeChat === undefined, 'تابع‌های گفت‌وگو صادر نمی‌شوند');
  ok(/indexOf\(KEY \+ '\.chat'\) === 0\) localStorage\.removeItem/.test(appSrc) && /deleteDatabase\('pump-kar-media'\)/.test(appSrc),
     'پیام‌ها و رسانهٔ گروهِ نسخه‌های پیشین از گوشی پاک می‌شوند');
}

// ══ نام و آیکونِ بیرونِ اپ (۱۴۰۵/۰۷/۱۵) ══════════════════════════════════════
// «ببین ایکون برنامه تغییر کرده؟ بیرون از برنامه — روی دسکتاپ یا اپ اندروید.»
// نامِ «FuelBas3» و نشانِ F و ۳ روی صفحهٔ اصلیِ گوشی (آیفون از manifest و
// apple-touch-icon، اندروید از mipmapی که build-kar-apk از logo-mark می‌سازد).
{
  console.log('\n══ نام و آیکونِ بیرونِ اپ');
  const { readFileSync, existsSync } = await import('node:fs');
  const read = (f) => readFileSync(new URL('../' + f, import.meta.url), 'utf8');
  const man = JSON.parse(read('kar/manifest.json'));
  const html = read('kar/index.html');
  const apk = read('.github/workflows/build-kar-apk.yml');
  const png = (f) => { const b = readFileSync(new URL('../kar/' + f, import.meta.url));
    return b.readUInt32BE(16) + 'x' + b.readUInt32BE(20); };
  ok(man.name === 'FuelBas3' && man.short_name === 'FuelBas3', 'نامِ اپ روی صفحهٔ اصلی «FuelBas3» است');
  ok(!/یعقوبی|دستیار/.test(man.name + man.short_name) && !/<title>[^<]*(یعقوبی|دستیار)/.test(html)
     && !/apple-mobile-web-app-title" content="[^"]*(یعقوبی|دستیار)/.test(html), 'نامِ کهنه نه در manifest نه در سرِ صفحه');
  ok(man.icons.every(i => i.src.startsWith('./icons/') && existsSync(new URL('../kar/' + i.src.slice(2).split('?')[0], import.meta.url))),
     'آیکون‌ها مالِ خودِ اپ‌اند (kar/icons)، نه قطرهٔ نارنجیِ سایتِ قدیم');
  ok(man.icons.some(i => i.purpose === 'maskable'), 'اندرویدِ نصب از مرورگر هم آیکونِ تمام‌قد (maskable) دارد');
  ok(png('icons/icon-192.png') === '192x192' && png('icons/icon-512.png') === '512x512'
     && png('icons/icon-maskable-512.png') === '512x512' && png('icons/apple-touch-icon.png') === '180x180', 'اندازهٔ هر آیکون درست است');
  ok(/rel="apple-touch-icon" href="\.\/icons\/apple-touch-icon\.png\?v=f3"/.test(html), 'آیفون («افزودن به صفحهٔ اصلی») آیکونِ تازه را می‌گیرد');
  ok(/-PappLabel='FuelBas3'/.test(apk) && /logo-mark\.png/.test(apk), 'فایلِ نصبِ اندروید: نامِ «FuelBas3» و نشانِ F و ۳');
  ok(!/pump-kar-v14'/.test(read('kar/sw.js')), 'شمارهٔ کشِ سرویس‌ورکر بالا رفته (manifestِ تازه به گوشی‌ها برسد)');
}

// ══ ساعتِ جلورفتهٔ کامپیوترِ پمپ گوشی را قفل نکند (۱۴۰۵/۰۷/۱۵) ═══════════════
//  گزارشِ صاحب ریپو: «با تغییرِ تاریخ تمامِ سیستم به هم می‌خوره.» عکسی که زیرِ ساعتِ
//  جلورفته منتشر شده بود شماره‌ای از آینده داشت و گوشی هر عکسِ درستِ بعدی را «کهنه»
//  می‌دید — تا رسیدنِ همان آینده.
{
  console.log('\n— ساعتِ جلورفتهٔ کامپیوتر');
  const { readFileSync } = await import('node:fs');
  const read = (f) => readFileSync(new URL('../' + f, import.meta.url), 'utf8');
  const src = read('kar/app.js').replace(/\r\n/g, '\n');
  const i = src.indexOf('function acceptSnapshot(');
  const body = src.slice(i, src.indexOf('\n  }\n', i) + 4);
  const run = new Function('now', `
    var data = null, fromCloud = false, shown = 0;
    function stnKey(k) { return k; }
    function render() { shown++; }
    function attachOwner() {} function refreshSeal() {}   // «حساب‌ها»ی رمزشده — این‌جا بی‌اثر
    var localStorage = { setItem() {} };
    var Date = { now: function () { return now; } };
    ${body}
    return { accept: acceptSnapshot, get: function () { return data; } };`);
  const now = 1_790_000_000_000;
  const a = run(now);
  ok(a.accept({ seq: now }), 'عکسِ اول می‌نشیند');
  ok(!a.accept({ seq: now - 5000 }), 'عکسِ کهنه‌تر (با ساعتِ درست) همچنان رد می‌شود');
  const b = run(now);
  b.accept({ seq: now + 365 * 86400000 });                  // زیرِ ساعتِ یک سال جلورفته
  ok(b.accept({ seq: now + 1000 }) && b.get().seq === now + 1000,
     'پس از درست شدنِ ساعت، عکسِ درست جای عکسِ «آینده» را می‌گیرد');
  const v = read('view/index.html');
  ok(/liveAt > Date\.now\(\) \+ 600000/.test(v) && /live\.t > Date\.now\(\) \+ 600000 \? 0 : live\.t/.test(v),
     'صفحهٔ کیو‌آرِ مشتری هم زمانِ «آینده» را قفل نمی‌کند');
  ok(!/pump-kar-v15'/.test(read('kar/sw.js')), 'شمارهٔ کشِ سرویس‌ورکر بالا رفته (app.jsِ تازه به گوشی‌ها برسد)');
}

// ══════════════════════════════════════════════════════════════════════
//  ⛔ فقط دیدن — اپِ گوشی و صفحهٔ کیو‌آر هیچ راهی به نوشتنِ حساب ندارند
// ══════════════════════════════════════════════════════════════════════
//
// خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۵): «این یک واسطه برای دیدن است فقط؛ هرچقدر
// یارو بلد هم باشد نتواند کاری کند یا حسابی عوض شود.» هر درخواستی که این دو
// صفحه می‌زنند این‌جا فهرست شده؛ درخواستِ تازه‌ای که به دفتر برسد سرخ می‌شود.
console.log('\n══ فقط دیدن — هیچ راهی به نوشتنِ حساب');
{
  const { readFileSync } = await import('node:fs');
  const read = (f) => readFileSync(new URL('../' + f, import.meta.url), 'utf8');
  const app = read('kar/app.js'), cl = read('kar/cloud.js'), view = read('view/index.html');
  const code = (t) => t.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1');
  const A = code(app), C = code(cl), V = code(view);
  //  هیچ مسیری به دفتر، فایل‌های ابریِ پمپ یا کارهای دستگاه
  for (const [n, t] of [['kar/app.js', A], ['kar/cloud.js', C], ['view/index.html', V]]) {
    ok(!/\/api\/sync\//.test(t), n + ': هیچ درخواستی به همگام‌سازیِ دفتر (/api/sync) نیست');
    ok(!/\/api\/pump\/files|\/api\/pump\/device\//.test(t), n + ': هیچ درخواستی به فایل‌ها یا کارهای دستگاه نیست');
  }
  //  نشستِ حساب فقط برای خواندنِ /api/pump/me — هیچ نوشتنی با آن
  const authedCalls = [...C.matchAll(/authed\('([A-Z]+)',\s*'([^']+)'/g)].map(m => m[1] + ' ' + m[2]);
  ok(authedCalls.length === 1 && authedCalls[0] === 'GET /api/pump/me',
     'با نشستِ حساب فقط «/api/pump/me» خوانده می‌شود: ' + JSON.stringify(authedCalls));
  ok(!/postInbox/.test(C) && !/postInbox/.test(A), 'درِ نوشتنِ صندوقِ ابری (postInbox) نیست');
  //  ⛔ هر جا نشانیِ پمپ از حساب گرفته شد، همان لحظه نشست پاک می‌شود
  const myStation = (A.match(/PumpCloud\.myStation\(\)/g) || []).length;
  const drops = (A.match(/PumpCloud\.dropSession\(\)/g) || []).length;
  ok(myStation >= 4 && drops >= myStation, 'پس از هر گرفتنِ نشانی از حساب نشست پاک می‌شود (' + drops + '/' + myStation + ')');
  ok(/function dropSession[\s\S]{0,300}saveSession\(null\)[\s\S]{0,200}\/api\/auth\/logout/.test(C),
     'پاک کردنِ نشست محلی است و روی سرور هم باطل می‌شود');
  //  سوکت فقط گوش می‌دهد
  const sends = [...A.matchAll(/\.send\(([^)]*\))/g)].map(m => m[1]);
  ok(sends.length === 1 && /op: 'sub'/.test(sends[0]), 'سوکت فقط «sub» می‌فرستد، هیچ «set»ی نه');
  //  فهرستِ همهٔ نوشتن‌های مستقیم: فقط ثبت و لغوِ اعلان — اپ پیام‌رسان ندارد
  //  ⛔ نشانیِ هر نوشتن از خودِ ‎fetch(…)‎ پیشِ آن خوانده می‌شود، نه شمرده
  const kWriteUrls = [...A.matchAll(/method:\s*'(POST|PUT|DELETE|PATCH)'/g)].map((m) => {
    const back = A.slice(Math.max(0, m.index - 260), m.index);
    const f = back.lastIndexOf('fetch(');
    return m[1] + ' ' + (f < 0 ? '?' : back.slice(f + 6).split(',\n')[0].split(', {')[0].trim());
  });
  ok(kWriteUrls.length === 2 && /method: 'POST'[\s\S]{0,120}subscription/.test(A) && /&endpoint='[\s\S]{0,120}method: 'DELETE'/.test(A),
     'اپِ گوشی فقط دو نوشتن دارد: ثبت و لغوِ اعلان — هیچ‌کدام حساب یا پیام نیست: ' + JSON.stringify(kWriteUrls));
  //  کیو‌آرِ مشتری: عکسِ حساب فقط خوانده می‌شود؛ نوشتن‌ها همه زیرِ «/chat»
  const vWrites = [...V.matchAll(/fetch\((chatUrl\([^)]*\)|liveUrl\(\))\s*(,\s*\{\s*method:\s*'([A-Z]+)')?/g)]
    .map(m => (m[3] || 'GET') + ' ' + m[1]);
  ok(vWrites.length >= 5 && vWrites.every(w => w.startsWith('GET liveUrl') || /chatUrl/.test(w)) &&
     vWrites.filter(w => /liveUrl/.test(w)).every(w => w.startsWith('GET')),
     'صفحهٔ کیو‌آر حساب را فقط می‌خواند؛ نوشتن‌ها فقط پیامِ پشتیبانی‌اند: ' + JSON.stringify(vWrites));
  ok(/'\/api\/pump\/public\/' \+ encodeURIComponent\(live\.s\)/.test(V), 'عکسِ حساب از درِ عمومیِ فقط‌خواندنی می‌آید');
  //  و خودِ صفحه‌ها همین را می‌گویند
  ok(/👁 فقط دیدن/.test(read('kar/index.html')) && /👁 فقط دیدن/.test(view), 'هر دو صفحه روی خودشان «👁 فقط دیدن» دارند');
}

// ══ شورا، چ۴ — «پمپ‌هایم»: فهرست و خلاصه، خالص ═══════════════════════════
{
  const { pumpListAdd, pumpListDrop, pumpSummary } = bot;
  let l = pumpListAdd([], { code: '11112222', stn: 'ac-a', name: 'الف' });
  l = pumpListAdd(l, { code: '33334444', stn: 'ac-b', name: 'ب' });
  l = pumpListAdd(l, { code: '11112222', stn: 'ac-a', name: '' });
  ok(l.length === 2 && l[0].name === 'الف', 'پمپ‌هایم: همان پمپ دوباره ⇒ یک ردیف، نامش نمی‌رود');
  l = pumpListAdd(l, { code: '99990000', stn: 'ac-a', name: 'الفِ تازه' });
  ok(l.length === 2 && l[0].code === '99990000', 'پمپ‌هایم: کدِ عوض‌شدهٔ همان پمپ جای قبلی را می‌گیرد');
  ok(pumpListAdd(l, { stn: 'x' }).length === 2, 'پمپ‌هایم: بی کد هیچ ردیفی');
  ok(pumpListDrop(l, 'ac-a').length === 1 && pumpListDrop(l, 'ac-a')[0].stn === 'ac-b', 'پمپ‌هایم: خروج فقط همان پمپ را برمی‌دارد');
  ok(Object.keys(l[0]).sort().join() === 'code,name,stn', '⛔ پمپ‌هایم: هر ردیف فقط کد و نام');

  const snap = { at: '1405/07/20', gate: 'g-A', station: { name: 'الف' },
    banner: [['قرض کل', '91,111', 'danger']],
    tank: { petrol: { show: '7,000', low: false }, diesel: { show: 10, low: true } },
    debtors: [{ name: 'هارون', status: 'out' }, { name: 'کریم', status: 'ok' }, { name: 'علی', status: 'low' }] };
  const s0 = pumpSummary(snap, '');
  ok(s0.tank.petrol.show === 7000 && s0.tank.diesel.low && s0.counts.out === 1 && s0.counts.ok === 1 && s0.counts.low === 1,
     'پمپ‌هایم: مخزن و شمارِ قرض‌داران از عکسِ همان پمپ');
  ok(s0.banner === null, '⛔ پمپ‌هایم: بی رمز، چهار عددِ «حساب‌ها» نه');
  ok(pumpSummary(snap, 'g-B').banner === null, '⛔ پمپ‌هایم: رمزِ پمپِ دیگر (هشِ دیگر) هیچ عددی را باز نمی‌کند');
  ok(pumpSummary(snap, 'g-A').banner[0][1] === '91,111', 'پمپ‌هایم: رمزِ همان پمپ ⇒ عددهای همان پمپ');
  ok(!JSON.stringify(pumpSummary(snap, 'g-A')).includes('هارون'), '⛔ پمپ‌هایم: نامِ هیچ قرض‌داری در خلاصه نیست');
  ok(pumpSummary({ gate: '' , banner: [['x', '1', '']] }, '').banner === null, '⛔ پمپ‌هایم: پمپِ بی‌رمز هم عددِ «حساب‌ها» را بی‌رمز نمی‌دهد');
  ok(pumpSummary(null, 'g') === null, 'پمپ‌هایم: بی عکس ⇒ هیچ');
}

console.log(bad ? '\n' + bad + ' آزمون شکست خورد' : '\nهمه درست');
process.exit(bad ? 1 : 0);
