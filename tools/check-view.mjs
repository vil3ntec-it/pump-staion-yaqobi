// ══ آزمونِ صفحهٔ «حسابِ من» (view/) ══════════════════════════════════════════
//
// گزارشِ صاحب ریپو (۱۴۰۵/۰۶/۲۴): «بعضی جدول‌ها یا کادرهای جدول‌ها نیست؛ یارو
// نمی‌تواند ببیند که واحدِ پول چقدر قرض‌دار است یا تیل چقدر… شرکت‌ها هم
// نمی‌دانند دیزل چقدر از من می‌خواهند یا پطرول چقدر… آرشیوها یادم نرود، و ماه
// و سال… و فقط خواندنی باشد ولی بتواند با دکمه‌ها عوض کند.»
//
// این فایل همان صفحه را واقعاً اجرا می‌کند — با یک DOMِ کوچکِ ساختگی — و
// می‌سنجد که هر کدام از آن خواسته‌ها روی صفحه هست. اگر کسی روزی یکی از
// جدول‌ها را بردارد، این‌جا قرمز می‌شود.
//
// ⚠️ «کد را بخوان و دنبالِ رشته بگرد» کافی نیست: باگِ واقعیِ قبلی این بود که
// جدول در کد **بود** ولی داده‌اش هیچ‌وقت به صفحه نمی‌رسید. پس صفحه اجرا
// می‌شود و به خروجیِ واقعی نگاه می‌کنیم.
//
//   node tools/check-view.mjs

import { readFileSync } from 'node:fs';
import { deflateRawSync } from 'node:zlib';
import vm from 'node:vm';

let bad = 0;
const ok = (c, m) => { if (!c) { bad++; console.error('  ✗ ' + m); } else console.log('  ✓ ' + m); };

// ── DOMِ کوچک ────────────────────────────────────────────────────────────────
// فقط همان چند چیزی که صفحه به کار می‌برد. هر چیزِ بیشتری یعنی آزمونی که
// خودش را می‌سنجد نه صفحه را.
function makePage(hash, fetchImpl, extra) {
  const app = {
    innerHTML: '<div class="card"></div>',
    _click: null,
    addEventListener(type, fn) { if (type === 'click') this._click = fn; },
  };
  // عنصرِ ساختگی برای صفحهٔ چت: ‎innerHTML‎ می‌گیرد و ‎querySelector('#id')‎ یک
  // کادرِ تایپ با ‎value‎ی ماندگار می‌دهد — همین‌قدر که چت واقعاً اجرا شود.
  function fakeEl() {
    const el = {
      className: '', innerHTML: '', _attrs: {}, _inputs: {},
      setAttribute(k, v) { this._attrs[k] = v; },
      addEventListener() {},
      appendChild() {},
      querySelector(sel) {
        const id = String(sel).replace(/^#/, '');
        if (!this.innerHTML.includes('id="' + id + '"')) return null;
        if (!this._inputs[id]) this._inputs[id] = { id, value: '', scrollTop: 0 };
        return this._inputs[id];
      },
    };
    return el;
  }
  const body = { children: [], appendChild(el) { this.children.push(el); } };
  const ctx = {
    document: {
      getElementById: (id) => (id === 'app' ? app : null), title: '',
      createElement: () => fakeEl(), body,
    },
    location: { hash },
    window: { print() { ctx.window._printed = true; }, _printed: false },
    atob, Blob, Response, DecompressionStream, console,
    setTimeout, Promise, Uint8Array,
  };
  // ‎fetch‎ فقط وقتی هست که آزمون بدهد — صفحهٔ بی‌‎fetch‎ باید بی‌صدا ایستا بماند.
  if (fetchImpl) ctx.fetch = fetchImpl;
  if (extra) extra(ctx);
  ctx.window.document = ctx.document;
  vm.createContext(ctx);

  const html = readFileSync(new URL('../view/index.html', import.meta.url), 'utf8');
  const src = html.slice(html.indexOf('<script>') + 8, html.lastIndexOf('</script>'));
  vm.runInContext(src, ctx);

  // دکمه‌ای که همان ‎data-act/data-v‎ را دارد — عینِ چیزی که مرورگر می‌دهد.
  const click = (act, v) => {
    const el = { getAttribute: (k) => (k === 'data-act' ? act : k === 'data-v' ? v : null) };
    app._click({ target: { closest: () => el } });
  };
  return { app, ctx, click, body, get html() { return app.innerHTML; },
           get chat() { return body.children[0] || null; } };
}

const encode = (obj) =>
  deflateRawSync(Buffer.from(JSON.stringify(obj), 'utf8'))
    .toString('base64').replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');

const settle = () => new Promise((r) => setTimeout(r, 60));

// ── دادهٔ نمونه: همان شکلی که ‎AcctSnapshots‎ می‌سازد ─────────────────────────
const fuelBook = {
  k: 'واحد تیل', u: 'لیتر', dc: 0, fc: 3,
  s: [['جمله بردگی', '1,500'], ['جمله رسید', '500'], ['فیصدی ما', '40'], ['الباقی', '1,040']],
  fh: ['تیل', 'بردگی', 'رسید', 'فیصدی', 'الباقی'],
  f: [['پطرول (٪10)', '1,000', '400', '40', '640'], ['دیزل', '500', '100', '0', '400']],
  h: ['تاریخ', 'نام', 'حواله', 'تیل', 'مقدار تیل', 'فی', 'بردگی', 'رسید تیل'],
  r: [
    ['1404/12/03', 'الف', '', 'پطرول', '600', '', '600', '200'],
    ['1405/05/03', 'ب', '', 'پطرول', '400', '', '400', '200'],
    ['1405/06/11', 'ج', '', 'دیزل', '500', '', '500', '100'],
  ],
  g: [['1404/12', '600', '200', '400'], ['1405/05', '400', '200', '200'], ['1405/06', '500', '100', '400']],
};
const moneyBook = {
  k: 'واحد پول', u: 'افغانی', dc: 0, fc: 3,
  s: [['جمله بردگی', '9,000'], ['جمله رسید', '2,000'], ['فیصدی ما', '0'], ['الباقی', '7,000']],
  fh: ['تیل', 'بردگی', 'رسید', 'فیصدی', 'الباقی'],
  f: [['پطرول', '9,000', '2,000', '0', '7,000'], ['دیزل', '0', '0', '0', '0']],
  h: ['تاریخ', 'نام', 'حواله', 'تیل', 'مقدار (افغانی)', 'فی', 'بردگی', 'رسید'],
  r: [['1405/06/12', 'د', '', 'پطرول', '', '', '9,000', '2,000']],
  g: [['1405/06', '9,000', '2,000', '7,000']],
};
const snapV2 = {
  t: 'قرض‌دار — واحد تیل', n: 'محمد هارون', d: '1405/06/24',
  b: [fuelBook, moneyBook],
  s: fuelBook.s, h: fuelBook.h, r: fuelBook.r,
};

// ══════════════════════════════════════════════════════════════════════════
console.log('\n۱) هر دو دفتر — «واحد پول چقدر، تیل چقدر»');
const p = makePage('#d=' + encode(snapV2));
await settle();

ok(p.html.includes('محمد هارون'), 'نامِ حساب روی صفحه است');
ok(p.html.includes('واحد تیل') && p.html.includes('واحد پول'), 'هر دو دفتر تب دارند');
ok(p.html.includes('1,040'), 'الباقیِ دفترِ تیل دیده می‌شود');
ok(p.html.includes('لیتر'), 'واحدِ دفترِ باز نوشته شده');

console.log('\n۲) تفکیکِ پطرول و دیزل — «دیزل چقدر یا پطرول چقدر»');
ok(p.html.includes('پطرول (٪10)') && p.html.includes('640'), 'ردیفِ پطرول با عددهایش');
ok(p.html.includes('فیصدی'), 'ستونِ فیصدی در جدولِ تفکیک هست');

console.log('\n۳) آرشیوِ ماه و سال');
ok(p.html.includes('آرشیو'), 'کادرِ آرشیو هست');
ok(p.html.includes('سنبله 1405') && p.html.includes('حوت 1404'), 'ماه‌ها با نامِ شمسی');
ok(p.html.includes('سال‌به‌سال') && p.html.includes('>1404<'), 'جدولِ سال‌به‌سال با سالِ ۱۴۰۴');
ok(p.html.includes('جمعِ کل'), 'جمعِ کلِ آرشیو');

console.log('\n۴) فقط‌خواندنی، ولی با دکمه');
ok(p.html.includes('فقط خواندنی'), 'روی جدول نوشته «فقط خواندنی»');
ok(!/<input|<textarea|contenteditable/i.test(p.html), 'هیچ کادرِ تایپ‌شدنی‌ای روی صفحه نیست');

console.log('\n۵) دکمهٔ تیل واقعاً فیلتر می‌کند');
p.click('fuel', 'دیزل');
// ⚠️ دنبالِ خودِ واژهٔ «پطرول» نگرد — دکمهٔ فیلتر هم همان را رویش نوشته.
// محکِ درست، تاریخِ یک ردیفِ پطرول است.
ok(!p.html.includes('1404/12/03'), 'با فیلترِ دیزل، ردیفِ پطرول رفت');
ok(p.html.includes('1 ردیف از 3'), 'شمارِ ردیف‌های دیده‌شده نوشته می‌شود');
p.click('fuel', '');
ok(p.html.includes('1404/12/03'), 'با «هر دو» برگشت');

console.log('\n۶) دکمهٔ ماه واقعاً فیلتر می‌کند');
p.click('month', '1405/05');
ok(p.html.includes('1405/05/03') && !p.html.includes('1405/06/11'), 'فقط ردیفِ همان ماه ماند');

console.log('\n۷) عوض کردنِ دفتر — و صفر شدنِ فیلترها');
p.click('book', '1');
ok(p.html.includes('7,000') && p.html.includes('افغانی'), 'دفترِ پول باز شد');
ok(p.html.includes('1405/06/12'), 'ردیفِ دفترِ پول دیده می‌شود — یعنی فیلترِ ماه صفر شد');
ok(!p.html.includes('1,040'), 'عددِ دفترِ تیل دیگر روی صفحه نیست');

console.log('\n۸) کیو‌آرهای چاپ‌شدهٔ قدیمی هنوز باز می‌شوند');
const old = makePage('#d=' + encode({
  t: 'قرض‌دار — واحد تیل', n: 'حسابِ قدیمی', u: 'لیتر', d: '1405/01/01',
  s: [['الباقی', '250']],
  h: ['تاریخ', 'نام'], r: [['1405/01/01', 'کهنه']], m: 'فقط ۵ ردیفِ آخر',
}));
await settle();
ok(old.html.includes('حسابِ قدیمی'), 'نام');
ok(old.html.includes('250') && old.html.includes('لیتر'), 'کادرِ خلاصه با واحدش');
ok(old.html.includes('کهنه'), 'جدولِ قدیمی');
ok(old.html.includes('فقط ۵ ردیفِ آخر'), 'پیامِ پایینِ جدول');
ok(!old.html.includes('آرشیو'), 'کدِ قدیم آرشیو ندارد و صفحه هم چیزی از خودش نمی‌سازد');

console.log('\n۹) نشانیِ بی‌داده');
const empty = makePage('');
await settle();
ok(empty.html.includes('باز نشد'), 'پیامِ روشن، نه صفحهٔ سفید');

console.log('\n۱۰) کیو‌آرِ زنده — «هر دقیقه بتونه چک کنه و بفهمه»');
// همان چهار پارامتر که ‎AcctLive.Fragment‎ پیش از ‎d=‎ می‌گذارد.
const liveHash = '#s=pump1&a=d7&k=abc123&t=1000&d=' + encode(snapV2);
const okJson = (body, status = 200) => ({
  ok: status < 300, status, json: async () => body,
});
const calls = [];
const newer = { ...snapV2, n: 'محمد هارون (تازه)', d: '1405/06/25' };
//  ⚠️ چت هم از همان ‎fetch‎ می‌پرسد؛ این‌جا فقط درخواست‌های خودِ کیو‌آرِ زنده شمرده می‌شوند.
const liveCalls = () => calls.filter((u) => /\/acct\/d7\?k=/.test(u));
const fresh = makePage(liveHash, async (url) => {
  calls.push(url);
  return /\/chat/.test(url) ? okJson({ ok: true, messages: [] }) : okJson({ at: 2000, d: newer });
});
await settle();
ok(fresh.html.includes('محمد هارون (تازه)'), 'عکسِ تازه‌ترِ ابر جای دادهٔ داخلِ کد نشست');
ok(fresh.html.includes('زنده — آخرین بررسی'), 'نشانِ سبزِ «زنده» با ساعتِ بررسی');
ok(liveCalls().length === 1 && liveCalls()[0].startsWith('https://api.vill3n.top/api/pump/public/pump1/acct/d7?k=abc123'),
   'از نشانیِ قفل‌شدهٔ ابر، با کدِ پمپ و شناسه و رمزِ همین حساب می‌پرسد: ' + liveCalls()[0]);
fresh.click('refresh');
await settle();
ok(liveCalls().length === 2, 'دکمهٔ «به‌روز کن» دوباره می‌پرسد');

const older = makePage(liveHash, async () => okJson({ at: 500, d: newer }));
await settle();
ok(older.html.includes('محمد هارون') && !older.html.includes('(تازه)'),
   'عکسِ کهنه‌تر از خودِ کد (t) نادیده می‌ماند');

const off = makePage(liveHash, async () => { throw new Error('network'); });
await settle();
ok(off.html.includes('محمد هارون'), 'بی‌اینترنت، دادهٔ داخلِ کد همچنان دیده می‌شود');
ok(off.html.includes('به اینترنت نرسید'), '…و صفحه می‌گوید که نتوانست بپرسد');

const none = makePage(liveHash, async () => okJson({ error: 'not_found' }, 404));
await settle();
ok(none.html.includes('هنوز نسخهٔ تازه‌تری نیامده'), '۴۰۴ یعنی هنوز منتشر نشده، نه خطا');

let staticCalls = 0;
const still = makePage('#d=' + encode(snapV2), async () => { staticCalls++; return okJson({}); });
await settle();
ok(staticCalls === 0 && !still.html.includes('به‌روز کن'), 'کیو‌آرِ ایستا (بی s/a/k) هیچ درخواستی نمی‌زند');

const tailFirst = makePage('#d=' + encode(snapV2) + '&s=pump1&a=d7&k=abc123&t=1',
                           async () => okJson({ at: 2, d: newer }));
await settle();
ok(tailFirst.html.includes('(تازه)'), 'پارامترها بعد از d= هم خوانده می‌شوند');

console.log('\n۱۱) چتِ پشتیبانی — «داخلِ کیو‌آر یک چت با من داشته باشد»');
{
  const calls = [];
  let seq = 0;
  const serverMsgs = [];
  let ownerSeen = 0, postFail = false;
  const fetchChat = async (url, opt = {}) => {
    calls.push({ url, method: opt.method || 'GET', body: opt.body, headers: opt.headers || {} });
    const u = String(url);
    if (u.includes('/acct/d7?k=')) return okJson({ at: 500, d: snapV2 });           // کیو‌آرِ زنده — کهنه‌تر
    if (u.includes('/chat/seen')) return okJson({ ok: true });
    if (u.includes('/chat/push')) return okJson({ ok: true }, 201);
    if (u.includes('/chat/media?')) return okJson({ ok: true, mediaId: 'med1', kind: 'image' }, 201);
    if (/\/chat\/msg\d+\?k=/.test(u) && opt.method === 'DELETE') {
      const id = /\/chat\/(msg\d+)\?/.exec(u)[1];
      const m = serverMsgs.find((x) => x.id === id);
      m.deleted = true; m.text = '';
      return okJson({ ok: true, message: m });
    }
    if (u.includes('/chat?k=') && opt.method === 'POST') {
      if (postFail) return okJson({ error: 'server' }, 500);
      const b = JSON.parse(opt.body);
      const m = { id: 'msg' + (++seq), seq, from: 'c', name: b.name, kind: b.kind || 'text', text: b.text || '',
                  mediaId: b.mediaId || null, at: 1700000000000, deleted: false };
      serverMsgs.push(m);
      return okJson({ ok: true, message: m }, 201);
    }
    if (u.includes('/chat?k=')) {
      const after = parseInt((/after=(\d+)/.exec(u) || [0, 0])[1], 10) || 0;
      return okJson({ ok: true, blocked: false, name: '', vapid: 'BAbc', ownerSeenSeq: ownerSeen, messages: serverMsgs.filter((m) => m.seq > after) });
    }
    return okJson({}, 404);
  };

  // صاحبِ پمپ از قبل یک پیام گذاشته
  serverMsgs.push({ id: 'msg' + (++seq), seq, from: 'o', name: 'پمپ یعقوبی', kind: 'text', text: 'سلام، بفرمایید',
                    at: 1700000000000, deleted: false });

  const pg = makePage(liveHash, fetchChat);
  await settle();
  ok(pg.html.includes('data-act="chat-open"'), 'دکمهٔ شناورِ «پشتیبانی» روی کیو‌آرِ زنده هست');
  ok(pg.html.includes('<span class="n">1</span>'), 'پیامِ نخواندهٔ پمپ روی دکمه شمرده می‌شود');
  ok(pg.chat !== null && pg.chat.className.includes('hidden'), 'صفحهٔ چت ساخته شده ولی پنهان است');

  pg.click('chat-open');
  await settle();
  ok(!pg.chat.className.includes('hidden'), 'با ضربه باز می‌شود');
  ok(pg.chat.innerHTML.includes('سلام، بفرمایید') && pg.chat.innerHTML.includes('پمپ یعقوبی'),
     'پیامِ پمپ با نامش در حباب دیده می‌شود');
  ok(pg.chat.innerHTML.includes('id="chatNameIn"'), 'بارِ اول نامِ مشتری را می‌پرسد');
  ok(calls.some((c) => c.url.includes('/chat/seen')), 'با باز شدن، «خوانده شد» به سرور می‌رود');

  pg.chat.querySelector('#chatNameIn').value = 'هارون';
  pg.click('chat-name');
  await settle();
  ok(pg.chat.innerHTML.includes('id="chatText"'), 'بعد از نام، کادرِ پیام می‌آید');
  //  در این DOMِ کوچک ‎navigator‎/‎PushManager‎ نیست ⇒ دکمه نباید بیاید (مرورگرِ بی‌پوش)
  ok(!pg.chat.innerHTML.includes('data-act="chat-push"'), 'بی پشتیبانیِ پوش در مرورگر، دکمهٔ «خبرم کن» نمی‌آید');

  pg.chat.querySelector('#chatText').value = 'حسابم درست است؟';
  pg.click('chat-send');
  await settle();
  const posted = calls.find((c) => c.method === 'POST' && c.url.includes('/chat?k='));
  ok(!!posted && JSON.parse(posted.body).name === 'هارون' && JSON.parse(posted.body).text === 'حسابم درست است؟',
     'پیام با نامِ مشتری فرستاده می‌شود');
  ok(pg.chat.innerHTML.includes('حسابم درست است؟') && pg.chat.innerHTML.includes('class="msg me"'),
     'حبابِ خودش سمتِ خودش می‌نشیند');
  ok(pg.chat.innerHTML.includes('data-act="chat-del"'), 'پیامِ خودش دکمهٔ پاک کردن دارد');
  ok(pg.chat.innerHTML.includes('✓ رسید') && !pg.chat.innerHTML.includes('✓✓'), 'پیامِ رفته «✓ رسید» دارد، نه «دیده شد»');
  ok(pg.chat.innerHTML.includes('class="chat-day"'), 'جداکنندهٔ روز بالای پیام‌ها هست');

  // صاحبِ پمپ خواند ⇒ ✓✓ از خودِ ‎ownerSeenSeq‎ِ سرور
  ownerSeen = seq;
  pg.click('chat-close'); await settle();
  pg.click('chat-open'); await settle();
  ok(pg.chat.innerHTML.includes('✓✓ دیده شد'), 'وقتی صاحبِ پمپ خواند، «✓✓ دیده شد» می‌آید');

  // پیامی که نرفت ⇒ متن در کادر می‌ماند و گفته می‌شود
  postFail = true;
  pg.chat.querySelector('#chatText').value = 'این نرود';
  pg.click('chat-send'); await settle();
  ok(pg.chat.innerHTML.includes('value="این نرود"'), 'متنِ پیامی که نرفت در کادر برمی‌گردد');
  ok(pg.chat.innerHTML.includes('class="chat-err"'), 'نرفتن بی‌صدا نیست');
  postFail = false;
  pg.chat.querySelector('#chatText').value = '';

  pg.click('chat-del', 'msg2');
  await settle();
  ok(calls.some((c) => c.method === 'DELETE' && c.url.includes('/chat/msg2?k=')), 'پاک کردن به سرور می‌رود');
  ok(pg.chat.innerHTML.includes('این پیام پاک شد') && !pg.chat.innerHTML.includes('حسابم درست است؟'),
     'جای پیام می‌ماند ولی متنش می‌رود');

  // صاحبِ پمپ عکس می‌فرستد ⇒ با گرفتنِ بعدی، حبابِ عکس
  serverMsgs.push({ id: 'msg' + (++seq), seq, from: 'o', name: 'پمپ', kind: 'image', text: '', mediaId: 'medX',
                    at: 1700000000000, deleted: false });
  pg.click('chat-close'); await settle();
  pg.click('chat-open'); await settle();
  ok(pg.chat.innerHTML.includes('/chat/media/medX?k=abc123') && pg.chat.innerHTML.includes('<img'),
     'عکسِ پمپ از همان درِ رمزدار نشان داده می‌شود');
  ok(/<img[^>]*data-act="chat-img"/.test(pg.chat.innerHTML), 'عکس با ضربه بزرگ می‌شود (چت-img)');
  ok(!calls.some((c) => c.url.includes('LIVE_API') || !c.url.startsWith('https://api.vill3n.top/')),
     'همهٔ درخواست‌ها به نشانیِ قفل‌شدهٔ ابر می‌روند');

  // کیو‌آرِ ایستا: نه دکمه، نه چت
  const st = makePage('#d=' + encode(snapV2), fetchChat);
  await settle();
  ok(!st.html.includes('chat-open') && st.chat === null, 'کیو‌آرِ ایستا (بی رمز) چت ندارد');
}

console.log('\n۱۲) سه باگِ ۱۴۰۵/۰۷/۱۶');
{
  const { readFileSync: rf } = await import('node:fs');
  const html = rf(new URL('../view/index.html', import.meta.url), 'utf8');
  const sw = rf(new URL('../view/sw.js', import.meta.url), 'utf8');
  const fn = html.slice(html.indexOf('function monthOf'), html.indexOf('function yearOf'));
  const monthOf = new Function(fn + '; return monthOf;')();
  ok(monthOf('1405/06/12') === '1405/06' && monthOf('۱۴۰۵/۰۶/۱۲') === '1405/06' && monthOf('1405-6-3') === '1405/06',
     'تاریخِ با رقمِ فارسی یا «-» هم ماه دارد (با صافیِ ماه ناپدید نمی‌شود)');
  ok(!/split\('#'\)/.test(sw) && /list\[i\]\.url === url\) return list\[i\]\.focus\(\)/.test(sw),
     'زدنِ اعلان پنجرهٔ **همان** حساب را جلو می‌آورد، نه کیو‌آرِ دیگری');
  ok(/if \(chatMsgs\[k\]\.id === m\.id\) \{ chatMsgs\[k\] = m; had = true;/.test(html),
     'پیامِ فرستاده‌شده دوتا نمی‌شود اگر پرسشِ دوره‌ای زودتر آورده بود');
}

console.log('\n۱۳) «درجا» و آیفون (۱۴۰۵/۰۷/۲۱)');
{
  //  کیو‌آرِ زنده: تا صفحه جلوی چشم است زود می‌پرسد، صفحهٔ پنهان هیچ
  const ticks = [];
  let liveCalls = 0;
  const pg = makePage(liveHash, async (url) => {
    if (/\/acct\/d7\?k=/.test(String(url))) liveCalls++;
    return okJson({ at: 1, d: snapV2, messages: [] });
  }, (ctx) => {
    ctx.setInterval = (fn, ms) => { ticks.push({ fn, ms }); return ticks.length; };
    ctx.document.visibilityState = 'visible';
  });
  await settle();
  const liveTick = ticks.find((t) => t.ms <= 20000);
  ok(!!liveTick, 'تا صفحه جلوی چشم است، کیو‌آرِ زنده دست‌کم هر ۲۰ ثانیه می‌پرسد (بود هر ۶۰)');
  if (liveTick) {
    const before = liveCalls;
    pg.ctx.document.visibilityState = 'hidden';
    liveTick.fn(); await settle();
    ok(liveCalls === before, 'صفحهٔ پنهان هیچ درخواستی نمی‌زند');
    pg.ctx.document.visibilityState = 'visible';
    liveTick.fn(); await settle();
    ok(liveCalls === before + 1, 'صفحهٔ جلوی چشم همان دور می‌پرسد');
  }

  //  سافاریِ کهنه: ‎requestPermission‎ با callback و بی Promise ⇒ نباید استثنا بدهد
  const html = readFileSync(new URL('../view/index.html', import.meta.url), 'utf8');
  const fn = html.slice(html.indexOf('function askNotify'), html.indexOf('function b64key'));
  let got = null, threw = false;
  try {
    const ask = new Function('Notification', fn + '; return askNotify;')({ requestPermission(cb) { cb('granted'); } });
    got = await ask();
  } catch (e) { threw = true; }
  ok(!threw && got === 'granted', 'اجازهٔ اعلان در سافاریِ کهنه (callback، بی Promise) هم کار می‌کند');
  let got2 = null;
  try {
    const ask2 = new Function('Notification', fn + '; return askNotify;')({ requestPermission() { return Promise.resolve('denied'); } });
    got2 = await ask2();
  } catch (e) { got2 = null; }
  ok(got2 === 'denied', 'و در مرورگرِ امروزی (Promise) همان');
  ok(!/Notification\.requestPermission\(\)\.then/.test(html), 'هیچ ‎requestPermission().then‎ِ بی‌پشتوانه‌ای در صفحه نمانده');
  ok(/\.chat\{position:fixed;top:0;right:0;bottom:0;left:0;inset:0;/.test(html),
     'قابِ چت در سافاریِ پیش از ۱۴٫۵ (بی ‎inset‎) هم تمام‌صفحه است');
}

// ══════════════════════════════════════════════════════════════════════════
console.log('\nلینکِ کوتاه — vill3n.top/a/<پمپ>/<حساب>/<رمز> (۱۴۰۵/۰۷/۲۱)');
{
  const short = (fetchImpl) => makePage('', fetchImpl, (ctx) => { ctx.location.pathname = '/a/pump1/d7/abc123'; });
  const urls = [];
  const sp = short(async (url) => {
    urls.push(url);
    return /\/chat/.test(url) ? okJson({ ok: true, messages: [] }) : okJson({ at: 3000, d: snapV2 });
  });
  await settle();
  await settle();
  ok(sp.html.includes('محمد هارون'), 'حساب از سرور خوانده و نشان داده شد — بی دادهٔ داخلِ لینک');
  ok(urls.some((u) => u.startsWith('https://api.vill3n.top/api/pump/public/pump1/acct/d7?k=abc123')),
     'از همان سه تکهٔ مسیر می‌پرسد: ' + urls[0]);
  ok(sp.html.includes('زنده — آخرین بررسی'), 'و زنده می‌ماند');

  const off2 = short(async () => { throw new Error('network'); });
  await settle();
  ok(off2.html.includes('به اینترنت نرسید'), 'بی‌اینترنت: پیامِ روشن، نه صفحهٔ خالی');

  const none2 = short(async () => okJson({ error: 'not_found' }, 404));
  await settle();
  ok(none2.html.includes('هنوز به سرور نرسیده'), 'حسابِ هنوز منتشرنشده: «هنوز به سرور نرسیده»');

  const mixedUrls = [];
  const mixed = makePage('#s=other&a=d8&k=old&d=' + encode(snapV2), async (url) => {
    mixedUrls.push(url);
    return okJson({ error: 'not_found' }, 404);
  }, (ctx) => { ctx.location.pathname = '/a/pump1/d7/abc123'; });
  await settle();
  ok(mixedUrls[0] === 'https://api.vill3n.top/api/pump/public/pump1/acct/d7?k=abc123',
     'لینک کوتاه همیشه حساب داخل مسیر را می‌خواند');
  ok(mixed.html.includes('هنوز به سرور نرسیده') && !mixed.html.includes('محمد هارون'),
     'دادهٔ حساب قبلی در لینک کوتاه نمایش داده نمی‌شود');

  const bare = makePage('', null, (ctx) => { ctx.location.pathname = '/view/'; });
  await settle();
  ok(bare.html.includes('دادهٔ حسابی ندارد'), 'نشانیِ بی حساب همان پیامِ قبلی را می‌دهد');
}

// Current desktop QR: no separate redirect service and no chat side effects.
{
  let ticks = [], calls = [], response = okJson({}, 404), changed, reloads = 0;
  const page = makePage('#s=pump1&a=d7&k=abcdef0123456789abcd&ro=1', async (url, opts) => {
    calls.push([url, opts]);
    return response;
  }, ctx => {
    ctx.setInterval = (fn, ms) => ticks.push({ fn, ms });
    ctx.window.addEventListener = (name, fn) => { if (name === "hashchange") changed = fn; };
    ctx.location.reload = () => { reloads++; };
  });
  await settle();
  ok(page.html.includes('در دسترس نیست') && ticks.length === 1, 'تا انتشار حساب، صفحه خودکار منتظر می‌ماند');
  response = okJson({ at: 1, d: snapV2 });
  ticks[0].fn(); await settle();
  ok(page.html.includes('محمد هارون') && !page.html.includes('chat-open') && !page.chat, 'پس از انتشار فقط حساب ظاهر می‌شود');
  response = okJson({ at: 2, d: newer });
  page.click('refresh'); await settle();
  ok(page.html.includes('(تازه)'), 'نسخهٔ تازه از سرور حساب می‌رسد');
  page.click('chat-open'); page.click('chat-send'); await settle();
  ok(!page.chat && calls.length === 3 && calls.every(([url, opts]) =>
    url === 'https://api.vill3n.top/api/pump/public/pump1/acct/d7?k=abcdef0123456789abcd' &&
    !opts.method && opts.credentials === 'omit' && opts.cache === 'no-store'), 'نمای مشتری فقط همین حساب را می‌خواند');
  response = okJson({}, 404);
  ticks[0].fn(); await settle();
  ok(!page.html.includes('محمد هارون'), 'با لغو دسترسی، اطلاعات قبلی روی صفحه نمی‌ماند');
  changed();
  ok(reloads === 1 && page.app.textContent === '', 'با اسکن کد بعدی حساب قبلی پاک و صفحه دوباره بارگذاری می‌شود');
}

console.log(bad === 0 ? '\n✅ صفحهٔ view/ سالم است\n' : `\n❌ ${bad} ایراد\n`);
process.exit(bad === 0 ? 0 : 1);
