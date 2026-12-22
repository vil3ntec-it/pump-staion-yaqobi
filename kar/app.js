/* ══ دستیارِ پمپ یعقوبی — اپِ کارمندان و ربات ═════════════════════════════════
 *
 * سه کار می‌کند و بس:
 *   ۱) به شاخهٔ زندهٔ ایستگاه روی سرورِ خانگی گوش می‌دهد،
 *   ۲) با رمزِ خودِ برنامهٔ کامپیوتر باز می‌شود،
 *   ۳) و موتورِ جست‌وجوی همان داده است — «ربات».
 *
 * ⚠️ هیچ‌وقت چیزی نمی‌نویسد. تنها ‎op‎هایی که می‌فرستد ‎sub‎ و ‎get‎ است.
 */
(function () {
  'use strict';

  // ══════════════════════════════════════════════════════════════════════
  //  ابزارِ کوچک
  // ══════════════════════════════════════════════════════════════════════

  var $ = function (id) { return document.getElementById(id); };

  function esc(s) {
    return String(s == null ? '' : s)
      .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  /** رقمِ فارسی/عربی ⇒ لاتین. بی این، «۱۴۰۵» با «1405» یکی شمرده نمی‌شود. */
  function toEn(s) {
    return String(s == null ? '' : s)
      .replace(/[۰-۹]/g, function (c) { return String.fromCharCode(c.charCodeAt(0) - 0x06F0 + 48); })
      .replace(/[٠-٩]/g, function (c) { return String.fromCharCode(c.charCodeAt(0) - 0x0660 + 48); });
  }

  /**
   * یکسان‌سازیِ نوشتهٔ فارسی/دری برای مقایسه.
   * ⚠️ «ی»ِ عربی و فارسی، «ک»ِ عربی و فارسی، و نیم‌فاصله سه دامِ همیشگیِ
   * جست‌وجو در این زبان‌اند: «علی» تایپ‌شده با کیبوردِ عربی با «علی»ِ داخلِ
   * دیتابیس برابر نیست مگر این‌که این‌جا یکی شوند.
   */
  function norm(s) {
    return toEn(s).toLowerCase()
      .replace(/[يى]/g, 'ی')      // ي ى ⇒ ی
      .replace(/ك/g, 'ک')              // ك ⇒ ک
      .replace(/[‌‏‎]/g, ' ')     // نیم‌فاصله و نشانه‌های جهت
      .replace(/[ً-ْٰ]/g, '')     // اعراب
      .replace(/[^\w؀-ۿ]+/g, ' ')
      .replace(/\s+/g, ' ').trim();
  }

  /** «۱٬۲۳۴٫۵» ⇒ 1234.5 — همان راهی که خودِ برنامه عدد را می‌خواند. */
  function num(s) {
    if (typeof s === 'number') return isFinite(s) ? s : 0;
    var t = toEn(s).replace(/[,٬،]/g, '').trim();
    var v = parseFloat(t);
    return isFinite(v) ? v : 0;
  }

  function fmt(v) {
    var n = typeof v === 'number' ? v : num(v);
    if (!isFinite(n)) return '0';
    var r = Math.round(n * 100) / 100;
    return r.toLocaleString('en-US', { maximumFractionDigits: 2 });
  }

  // ══════════════════════════════════════════════════════════════════════
  //  ماه‌ها — «ماهِ سنبله» و «ماه ۶» و «1405/06» هر سه یک چیزند
  // ══════════════════════════════════════════════════════════════════════

  var MONTHS = [
    ['حمل', 'فروردین'], ['ثور', 'اردیبهشت'], ['جوزا', 'خرداد'], ['سرطان', 'تیر'],
    ['اسد', 'مرداد'], ['سنبله', 'شهریور'], ['میزان', 'مهر'], ['عقرب', 'ابان', 'آبان'],
    ['قوس', 'اذر', 'آذر'], ['جدی', 'دی'], ['دلو', 'بهمن'], ['حوت', 'اسفند']
  ];

  function pad2(n) { return (n < 10 ? '0' : '') + n; }

  /**
   * ماهِ خواسته‌شده را از متنِ پرسش بیرون می‌کشد.
   * خروجی: «1405/06» یا «/06» (یعنی هر سالی، همان ماه) یا «1405/» یا null.
   */
  function askedMonth(q, years) {
    var t = norm(q);
    // ⚠️ ‎norm‎ عمداً «/» را برمی‌دارد (برای مقایسهٔ نام‌ها خوب است)، پس
    // الگوی «1405/06» باید روی نوشتهٔ **نیم‌پخته** بخورد، وگرنه هیچ‌وقت
    // نمی‌گیرد — یک‌بار همین‌جا شکست.
    var raw = toEn(q);

    // «1405/06» یا «1405-06»
    var m = raw.match(/\b(1[34]\d{2})\s*[\/\-]\s*(\d{1,2})\b/);
    if (m) return m[1] + '/' + pad2(parseInt(m[2], 10));

    // نامِ ماه («ماهِ سنبله»، «سنبله»)
    var idx = -1;
    for (var i = 0; i < MONTHS.length && idx < 0; i++)
      for (var k = 0; k < MONTHS[i].length; k++)
        if (wholeWord(t, norm(MONTHS[i][k]))) { idx = i; break; }

    // «ماه ۶» / «ماه 6»
    if (idx < 0) {
      var mm = t.match(/ماه\s*(\d{1,2})\b/);
      if (mm) {
        var v = parseInt(mm[1], 10);
        if (v >= 1 && v <= 12) idx = v - 1;
      }
    }

    var yr = t.match(/\b(1[34]\d{2})\b/);
    if (idx >= 0) return (yr ? yr[1] : '') + '/' + pad2(idx + 1);
    if (yr) {
      // «سالِ ۱۴۰۵» — همهٔ ماه‌های آن سال
      if (years && years.indexOf(yr[1]) < 0) return yr[1] + '/';
      return yr[1] + '/';
    }
    return null;
  }

  /** آیا ماهِ ردیف با چیزی که پرسیده شده می‌خواند؟ */
  function monthHit(rowMonth, want) {
    if (!want) return true;
    var rm = toEn(rowMonth || '');
    if (!rm) return false;
    if (want.charAt(0) === '/') return rm.slice(-3) === want;          // هر سال، همان ماه
    if (want.charAt(want.length - 1) === '/') return rm.indexOf(want) === 0; // یک سالِ کامل
    return rm === want;
  }

  function monthLabel(want) {
    if (!want) return 'همهٔ ماه‌ها';
    if (want.charAt(0) === '/') return 'ماهِ ' + (MONTHS[parseInt(want.slice(1), 10) - 1] || [''])[0] + ' (هر سال)';
    if (want.charAt(want.length - 1) === '/') return 'سالِ ' + want.slice(0, -1);
    var p = want.split('/');
    return (MONTHS[parseInt(p[1], 10) - 1] || [''])[0] + ' ' + p[0];
  }

  // ══════════════════════════════════════════════════════════════════════
  //  رمز — PBKDF2-SHA256، دقیقاً همان چیزی که برنامهٔ کامپیوتر می‌پزد
  // ══════════════════════════════════════════════════════════════════════

  function b64bytes(s) {
    var bin = atob(s.replace(/-/g, '+').replace(/_/g, '/'));
    var out = new Uint8Array(bin.length);
    for (var i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    return out;
  }

  /**
   * ‎pbkdf2$sha256$<دور>$<نمک>$<هش>‎ — همان قالبِ ‎PasswordHasher‎ی برنامه.
   * ⚠️ رمز با UTF-8 کد می‌شود، چون دات‌نت هم همان کار را می‌کند.
   */
  async function verifyPassword(password, stored) {
    var p = String(stored || '').split('$');
    if (p.length !== 5 || p[0] !== 'pbkdf2' || p[1] !== 'sha256') return false;
    var iter = parseInt(p[2], 10);
    if (!(iter > 0)) return false;
    var salt = b64bytes(p[3]), expect = b64bytes(p[4]);
    var key = await crypto.subtle.importKey(
      'raw', new TextEncoder().encode(password), 'PBKDF2', false, ['deriveBits']);
    var bits = await crypto.subtle.deriveBits(
      { name: 'PBKDF2', salt: salt, iterations: iter, hash: 'SHA-256' }, key, expect.length * 8);
    var got = new Uint8Array(bits);
    if (got.length !== expect.length) return false;
    var diff = 0;
    for (var i = 0; i < got.length; i++) diff |= got[i] ^ expect[i];
    return diff === 0;
  }

  /*
   *  ══ «حساب‌ها» رمزشده می‌آید (۱۴۰۵/۰۷/۲۳، شورای آمادگیِ عرضه) ══════════
   *
   *  ⛔ برنامهٔ کامپیوتر دیگر دفترِ مالی (‎sections‎ و ‎banner‎) را خام
   *  نمی‌فرستد، و ‎gate‎ فقط «روش + نمک» است، بی هش (‎OwnerSeal.cs‎). پس
   *  رمزِ خواندنِ کارمند یا یک ‎curl‎ دیگر هیچ عددی از «حساب‌ها» نمی‌دهد.
   *  کلید = SHA-256("pump-owner-seal-v1" ‖ PBKDF2(رمز، نمک، دور)) و ‎seal‎ با
   *  AES-GCM باز می‌شود؛ رمزِ غلط ⇒ برچسب نمی‌خورد ⇒ ‎null‎.
   *  ⚠️ عکسِ برنامه‌های کهنه (‎gate‎ِ پنج‌تکه، ‎sections‎ِ خام) همان راهِ قبلی را
   *  می‌رود (‎verifyPassword‎).
   */
  function isSealed(snap) {
    return !!(snap && snap.seal && typeof snap.gate === 'string' && snap.gate.split('$').length === 4);
  }

  async function ownerSealKey(password, gate) {
    var p = String(gate || '').split('$');
    if (p.length !== 4 || p[0] !== 'pbkdf2' || p[1] !== 'sha256') return null;
    var iter = parseInt(p[2], 10);
    if (!(iter > 0)) return null;
    var base = await crypto.subtle.importKey(
      'raw', new TextEncoder().encode(String(password || '')), 'PBKDF2', false, ['deriveBits']);
    var dk = new Uint8Array(await crypto.subtle.deriveBits(
      { name: 'PBKDF2', salt: b64bytes(p[3]), iterations: iter, hash: 'SHA-256' }, base, 256));
    var info = new TextEncoder().encode('pump-owner-seal-v1');
    var buf = new Uint8Array(info.length + dk.length);
    buf.set(info); buf.set(dk, info.length);
    var raw = await crypto.subtle.digest('SHA-256', buf);
    return crypto.subtle.importKey('raw', raw, 'AES-GCM', false, ['decrypt']);
  }

  async function openSeal(key, seal) {
    if (!key || !seal || !seal.iv || !seal.ct) return null;
    try {
      var pt = await crypto.subtle.decrypt({ name: 'AES-GCM', iv: b64bytes(seal.iv) }, key, b64bytes(seal.ct));
      var o = JSON.parse(new TextDecoder().decode(pt));
      return o && typeof o === 'object' ? o : null;
    } catch (e) { return null; }
  }

  // ══════════════════════════════════════════════════════════════════════
  //  ربات — موتورِ جست‌وجوی همان دادهٔ برنامه
  // ══════════════════════════════════════════════════════════════════════
  //
  //  ⚠️ عمداً هیچ حسابِ تازه‌ای نمی‌کند. هر عددی که نشان می‌دهد همان عددی است
  //  که برنامهٔ کامپیوتر ساخته و فرستاده. جایی که جمع می‌زند (مثلاً «مصارفِ
  //  ماهِ فلان») همان ستونِ آمادهٔ همان بخش را جمع می‌کند و صریح می‌گوید
  //  کدام ستون را جمع زده.

  var SEC_WORDS = {
    safe: ['گاوصندوق', 'صندوق', 'گاو صندوق'],
    sarrafi: ['صرافی', 'دالر', 'تبادله'],
    expense: ['مصارف', 'مصرف', 'خرج', 'خرچ'],
    chakana: ['چکنه', 'خرده', 'چکنه فروشی'],
    extraincome: ['عایدات', 'عاید', 'درامد', 'درآمد'],
    company: ['شرکت', 'شرکت ها', 'شرکتها', 'تیل شرکت'],
    amanat: ['امانت'],
    invoice: ['فاکتور', 'فاکتورها', 'بل'],
    storage: ['خرید', 'خریدها', 'خرید تیل'],
    staff: ['کارمند', 'کارمندان', 'معاش', 'پرسونل'],
    parcha: ['پارچه', 'پارچه ها', 'شیفت', 'فایده', 'مفاد'],
    waraq: ['ورق', 'ورق روزانه', 'کمبودی'],
    debtrasid: ['رسید قرضدار', 'رسید قرض دار', 'رسیدها', 'رسید'],
    parcharasid: ['رسید پارچه'],
    attendance: ['حاضری', 'حضور', 'غیاب']
  };

  var TANK_WORDS = ['مخزن', 'موجودی تیل', 'ذخیره', 'تانک', 'استاک'];
  var ALL_WORDS = ['همه بخش', 'همه بخشها', 'همه بخش ها', 'خلاصه', 'کل', 'گزارش کل', 'همه چیز'];
  var DEBT_WORDS = ['قرضدار', 'قرض دار', 'قرضداران', 'بدهکار', 'مقروض', 'قرض'];

  /**
   * ══ کدام خبر تازه است ═══════════════════════════════════════════════════
   *
   * ⚠️ این تابع عمداً **پاک** است (نه ‎localStorage‎ می‌خواند نه اعلان می‌سازد)
   * تا بشود مو‌به‌مو آزمونش کرد. قلبِ خبر دادن همین است: اگر اشتباه کند، یا
   * هر بیست ثانیه زنگ می‌زند یا هیچ‌وقت زنگ نمی‌زند.
   *
   * ‎told‎ کلیدهایی است که قبلاً گفته‌ایم ⇒ ‎{fresh, told}‎ی تازه.
   *
   * ⚠️ ‎told‎ی برگشتی فقط کلیدهای **همین** فهرست را دارد، نه جمعِ همه: حسابی
   * که تسویه شد و بعد دوباره خراب شد باید دوباره خبر بدهد.
   */
  function freshAlerts(list, told) {
    var fresh = [], now = {};
    var arr = Object.prototype.toString.call(list) === '[object Array]' ? list : [];
    told = told || {};
    for (var i = 0; i < arr.length; i++) {
      var a = arr[i];
      if (!a || !a.k) continue;
      now[a.k] = 1;
      if (!told[a.k]) fresh.push(a);
    }
    return { fresh: fresh, told: now };
  }

  /**
   * ⛔ واژه باید **واژه** باشد، نه تکه‌ای از واژهٔ دیگر (۱۴۰۵/۰۷/۱۶): با سنجشِ
   * زیررشته‌ای «دی» داخلِ «دیزل» ماهِ جدی بود، «مهر» داخلِ «مهرداد» ماهِ میزان،
   * و «کل» داخلِ «کلیم» کلِ خلاصهٔ ایستگاه را به جای حسابِ کلیم می‌داد.
   *   ‎wholeWord‎ — دقیقاً همان واژه (نامِ ماه، و واژه‌های دوحرفی).
   *   ‎anyWord‎ — واژهٔ سه‌حرفی به بالا از **سرِ** یک واژه («پارچه‌ها»، «کارمندان»).
   */
  function wholeWord(t, w) {
    return !!w && (' ' + t + ' ').indexOf(' ' + w + ' ') >= 0;
  }

  function anyWord(t, words) {
    for (var i = 0; i < words.length; i++) {
      var w = norm(words[i]);
      if (!w) continue;
      if (w.length <= 2 ? wholeWord(t, w) : (' ' + t).indexOf(' ' + w) >= 0) return true;
    }
    return false;
  }

  /** ستونی که جمع زدنش معنی دارد — آخرین ستونِ عددیِ «مبلغ/مقدار». */
  function sumColumn(sec) {
    var head = sec.head || [];
    var prefer = ['مبلغ', 'مقدار', 'جمله افغانی', 'بردگی', 'الباقی'];
    for (var p = 0; p < prefer.length; p++)
      for (var i = 0; i < head.length; i++)
        if (norm(head[i]) === norm(prefer[p])) return i;
    // وگرنه: آخرین ستونی که در بیشترِ ردیف‌ها عدد است
    for (var c = head.length - 1; c >= 0; c--) {
      var hits = 0, seen = 0;
      for (var r = 0; r < (sec.rows || []).length && seen < 20; r++, seen++)
        if (/\d/.test(toEn((sec.rows[r] || [])[c] || ''))) hits++;
      if (seen > 0 && hits > seen / 2) return c;
    }
    return -1;
  }

  function sectionBlock(id, sec, want) {
    var rows = [], m = sec.m || [];
    for (var i = 0; i < (sec.rows || []).length; i++)
      if (monthHit(m[i], want)) rows.push(sec.rows[i]);

    var kv = [];
    if (!want) {
      // بی ماه، همان جمع‌های آمادهٔ خودِ برنامه — دست‌نخورده
      for (var s = 0; s < (sec.sum || []).length; s++)
        kv.push([sec.sum[s][0], sec.sum[s][1]]);
    } else {
      var c = sumColumn(sec), total = 0;
      for (var r = 0; r < rows.length; r++) total += num(rows[r][c]);
      kv.push(['شمارِ ردیف', fmt(rows.length)]);
      if (c >= 0) kv.push(['جمعِ ستونِ «' + (sec.head[c] || '') + '»', fmt(total)]);
    }
    return {
      title: sec.t + (want ? ' — ' + monthLabel(want) : ''),
      kv: kv,
      reportRows: rows,
      table: { head: sec.head || [], rows: rows.slice(-60) },
      note: rows.length > 60 ? 'فقط ۶۰ ردیفِ آخر نشان داده شد (از ' + fmt(rows.length) + ' ردیف).' : ''
    };
  }

  var FUELS = [['petrol', 'پطرول'], ['diesel', 'دیزل']];

  // Missing readings must never be presented as a measured zero.
  function reading(value) {
    var s = toEn(value).replace(/[٬،,]/g, '').replace('٫', '.').trim();
    return /^-?\d+(?:\.\d+)?$/.test(s) && isFinite(Number(s)) ? Number(s) : null;
  }

  function volume(value) {
    var n = reading(value);
    return n == null ? '—' : fmt(n);
  }

  function tankLine(v) {
    return v.show == null ? v.label : fmt(v.show) + ' لیتر · ' + v.label;
  }

  function tankBlock(d, fuel) {
    var t = (d && d.tank) || {}, kv = [], title = 'مخزن';
    FUELS.forEach(function (p) {
      if (fuel && p[0] !== fuel) return;
      if (fuel) title += ' ' + p[1];
      var x = t[p[0]] || {}, v = tankView(x);
      var prefix = fuel ? '' : p[1] + ' — ';
      kv.push([prefix + 'موجودی', tankLine(v)]);
      if (v.pct >= 0) kv.push([prefix + (v.capSet ? 'ظرفیت' : 'ظرفیت پیش‌فرض'), fmt(v.cap) + ' لیتر · ' + fmt(v.pct) + '٪ پر']);
      v.tanks.forEach(function (k) {
        kv.push([prefix + 'مخزنِ ' + k.n, k.cur == null ? k.state : fmt(k.cur) + ' لیتر' + (k.cap > 0 ? ' از ' + fmt(k.cap) + ' (٪' + fmt(k.pct) + ')' : '') + ' · ' + k.state]);
      });
      if (x['in'] != null || x.out != null) kv.push([prefix + 'ورودی / فروش', volume(x['in']) + ' / ' + volume(x.out) + ' لیتر']);
    });
    return { title: title, kv: kv, table: null, note: '' };
  }

  function personBlock(p) {
    var kv = [
      ['حال', p.status === 'out' ? 'تمام شده — تیلِ اضافه ندهید'
        : p.status === 'low' ? 'کم مانده' : p.status === 'ok' ? 'موجودی دارد' : 'ردیفی ندارد']
    ];
    var acc = p.accounts || [];
    //  ⛔ هر حساب جدا، با واحدِ خودش — هیچ جمعی میانِ حساب‌ها نیست
    if (acc.length) acc.forEach(function (a) {
      var s = acctState(a);
      kv.push(['📒 ' + (a.title || 'حسابِ اصلی') + ' (' + s.bookWord + ')',
        s.icon + ' ' + s.word + (s.lines.length ? ' — ' + s.lines.map(lineText).join(' · ') : '')]);
    });
    else kv.push(['الباقیِ پول', fmt(p.bal && p.bal.money) + ' افغانی'],
      ['الباقیِ پطرول', fmt(p.bal && p.bal.petrol) + ' لیتر'],
      ['الباقیِ دیزل', fmt(p.bal && p.bal.diesel) + ' لیتر']);
    if (p.phone) kv.push(['تلفن', p.phone]);
    return {
      title: p.name + (p.noinv ? ' (بی‌فاکتور)' : ''), kv: kv,
      table: null, note: '', person: p, who: p
    };
  }

  /** نامِ کدام قرض‌داران در این جمله آمده؟ بلندترین برابری برنده است. */
  function findPeople(q, people) {
    var t = norm(q), hit = [];
    for (var i = 0; i < people.length; i++) {
      var n = norm(people[i].name);
      if (n.length >= 2 && t.indexOf(n) >= 0) hit.push(people[i]);
    }
    hit.sort(function (a, b) { return norm(b.name).length - norm(a.name).length; });
    return hit.slice(0, 5);
  }

  /** جست‌وجوی آزاد در همهٔ ردیف‌های همهٔ بخش‌ها — راهِ آخر. */
  function freeSearch(q, d) {
    var words = norm(q).split(' ').filter(function (w) { return w.length >= 2; });
    if (!words.length) return [];
    var out = [];
    var secs = d.sections || {};
    Object.keys(secs).forEach(function (id) {
      var sec = secs[id], rows = [];
      for (var i = 0; i < (sec.rows || []).length && rows.length < 25; i++) {
        var line = norm((sec.rows[i] || []).join(' '));
        var ok = true;
        for (var w = 0; w < words.length; w++) if (line.indexOf(words[w]) < 0) { ok = false; break; }
        if (ok) rows.push(sec.rows[i]);
      }
      if (rows.length) out.push({
        title: sec.t + ' — ' + fmt(rows.length) + ' ردیفِ هم‌خوان',
        kv: [], table: { head: sec.head || [], rows: rows }, note: ''
      });
    });
    return out;
  }

  /**
   * ══ خودِ ربات ══════════════════════════════════════════════════════════
   * پرسش ⟶ چند «بلوک» برای نشان دادن. هیچ‌وقت خالی برنمی‌گردد: اگر چیزی
   * پیدا نشد، خودش می‌گوید چه چیزهایی را بلد است.
   */
  function answer(q, d) {
    var t = norm(q);
    if (!d) return [{ title: 'هنوز داده‌ای نرسیده', kv: [], table: null, note: 'برنامهٔ کامپیوتر باید روشن باشد.' }];
    if (!t) return [{ title: 'چه بپرسم؟', kv: [], table: null, note: 'یک نام، یک بخش، یا یک ماه بنویسید.' }];

    var people = d.debtors || [], secs = d.sections || {};
    var want = askedMonth(q);
    var out = [];

    // ۱) «همه بخش‌ها» / «خلاصه»
    if (anyWord(t, ALL_WORDS)) {
      var kv = [];
      var low = people.filter(function (p) { return p.status === 'out' || p.status === 'low'; });
      kv.push(['شمارِ قرض‌دار', fmt(people.length)]);
      kv.push(['قرض‌دارِ تمام‌شده/کم‌مانده', fmt(low.length)]);
      var tk = d.tank || {};
      FUELS.forEach(function (p) { kv.push([p[1] + ' مخزن', tankLine(tankView(tk[p[0]]))]); });
      out.push({ title: 'خلاصهٔ ایستگاه' + (want ? ' — ' + monthLabel(want) : ''), kv: kv, table: null, note: '' });
      Object.keys(secs).forEach(function (id) {
        var b = sectionBlock(id, secs[id], want);
        b.table = null;                     // خلاصه یعنی خلاصه، نه صد جدول
        out.push(b);
      });
      return out;
    }

    // ۲) نامِ یک قرض‌دار
    var named = findPeople(q, people);
    for (var i = 0; i < named.length; i++) out.push(personBlock(named[i]));

    // ۳) مخزن
    if (anyWord(t, TANK_WORDS) || /^(موجودی )?(دیزل|پطرول|پترول)$/.test(t)) {
      var petrol = /پطرول|پترول/.test(t), diesel = /دیزل/.test(t);
      if (!diesel || petrol) out.push(tankBlock(d, 'petrol'));
      if (!petrol || diesel) out.push(tankBlock(d, 'diesel'));
    }

    // ۴) بخش‌ها
    Object.keys(SEC_WORDS).forEach(function (id) {
      if (secs[id] && anyWord(t, SEC_WORDS[id])) out.push(sectionBlock(id, secs[id], want));
    });

    // ۵) «کی بدهکار است» / فهرستِ قرض‌داران
    if (!out.length && anyWord(t, DEBT_WORDS)) {
      var bad = people.filter(function (p) { return p.status === 'out' || p.status === 'low'; });
      out.push({
        title: 'قرض‌دارانی که موجودی ندارند یا کم دارند — ' + fmt(bad.length) + ' نفر',
        kv: [], note: '',
        table: {
          head: ['نام', 'حال', 'الباقی پول', 'الباقی پطرول', 'الباقی دیزل'],
          rows: bad.map(function (p) {
            return [p.name, p.status === 'out' ? 'تمام شده' : 'کم مانده',
              fmt(p.bal && p.bal.money), fmt(p.bal && p.bal.petrol), fmt(p.bal && p.bal.diesel)];
          })
        }
      });
    }

    // ۶) فقط یک ماه گفته شده و هیچ بخشی — همهٔ بخش‌ها در همان ماه
    if (!out.length && want) {
      out.push({ title: 'همهٔ بخش‌ها در ' + monthLabel(want), kv: [], table: null, note: '' });
      Object.keys(secs).forEach(function (id) {
        var b = sectionBlock(id, secs[id], want);
        if (b.table && b.table.rows.length) out.push(b);
      });
      if (out.length === 1) out[0].note = 'در این ماه ردیفی ثبت نشده.';
      return out;
    }

    // ۷) راهِ آخر: جست‌وجوی آزاد
    if (!out.length) out = freeSearch(q, d);

    if (!out.length) out.push({
      title: 'چیزی پیدا نشد',
      kv: [],
      table: null,
      note: 'می‌توانید بپرسید: نامِ یک قرض‌دار · «مخزن» · «مصارف ماه ۱۴۰۵/۰۶» · '
        + '«گاوصندوق» · «شرکت‌ها» · «فاکتورها» · «همه بخش‌ها».'
    });
    return out;
  }

  // بیرون گذاشتن برای آزمون در Node — در مرورگر بی‌اثر است
  // ══════════════════════════════════════════════════════════════════════
  //  دو در به سرور — و چرا هر دو
  // ══════════════════════════════════════════════════════════════════════
  //
  //  ۱) «پوشه»  ‎/station?station=<کد>&token=<رمز>‎ و مسیرِ ‎live‎
  //     سرورِ به‌روز برای هر پمپ بنزین پوشه و رمزِ جدا دارد. رمزی که در
  //     کیو‌آرِ کارمند می‌نشیند فقط‌خواندنی است، پس حتی اگر کاغذِ کیو‌آر گم
  //     شود کسی نمی‌تواند چیزی را عوض کند.
  //
  //  ۲) «قدیمی» ‎/?token=<رمز>‎ و مسیرِ ‎stations/<کد>-live‎
  //     ⚠️ این را برنداریم: سرورِ خانگی‌ای که هنوز به‌روز نشده فقط همین را
  //     بلد است. روزی که کاربر اپ را تازه کند ولی سرور را نه، بی این،
  //     همان روز صفحهٔ خالی می‌دید.
  //
  //  اول درِ تازه، و اگر نشد درِ قدیمی — تصمیمش در ‎connect()‎ است.

  /** نشانیِ پایه، هر شکلی که نوشته شده باشد ⇒ ‎ws‎/‎wss‎ی درست. */
  function wsBaseOf(server) {
    var b = String(server || '').trim().replace(/\/+$/, '');
    if (/^https:\/\//i.test(b)) b = 'wss://' + b.slice(8);
    else if (/^http:\/\//i.test(b)) b = 'ws://' + b.slice(7);
    else if (!/^wss?:\/\//i.test(b)) b = 'wss://' + b;
    return b;
  }

  /** هر دو در، به ترتیبِ امتحان. ‎{name, url, path}‎ — رشته، نه تابع. */
  function doorsFor(c) {
    var base = wsBaseOf(c && c.srv);
    //  ⛔ هیچ کدِ پیش‌فرضِ مشترکی نیست (۱۴۰۵/۰۷/۱۳، «pump1 را حذف کن») — کد همیشه
    //  همان است که سرورِ حساب برای همان پمپ داده، یا کاربر در صفحهٔ دستی نوشته.
    var code = String((c && c.stn) || '').trim();
    var tok = String((c && c.tok) || '');
    return [
      {
        name: 'station',
        url: base + '/station?station=' + encodeURIComponent(code) + '&token=' + encodeURIComponent(tok),
        path: 'live'
      },
      {
        name: 'legacy',
        url: base + (tok ? '/?token=' + encodeURIComponent(tok) : ''),
        path: 'stations/' + code + '-live'
      }
    ];
  }

  /*
   *  ══ پوشِ خبرها — تنها راهِ خبر گرفتنِ آیفونِ بسته (۱۴۰۵/۰۷/۱۳) ══════
   *
   *  روی آیفون هیچ کارِ پس‌زمینه‌ای جز پوش نیست، و تا امروز این اپ هیچ جا
   *  برای پوش ثبت نمی‌شد و سرویس‌ورکرش رویدادِ ‎push‎ نداشت — یعنی اپِ بسته
   *  هیچ‌وقت هیچ خبری نمی‌گرفت. حالا گوشی با **رمزِ خواندنِ همان پمپ** در
   *  سرورِ خانگی ثبت می‌شود و خودِ سرور، با هر خبرِ تازه در عکسِ زنده،
   *  پوش می‌فرستد (‎stations/alert-push.js‎ در ریپوی ‎server‎).
   *
   *  ⚠️ دو نشانی به ترتیب: نشانیِ خانگیِ همین پمپ، و بعد همان سرورِ خانگی از
   *  راهِ تونل — نشانیِ قفل‌شدهٔ ‎cloud.js‎. گوشی‌ای که بیرون از شبکهٔ پمپ است
   *  هم ثبت می‌شود؛ و بعدِ ثبت، رسیدنِ پوش دیگر به شبکهٔ گوشی بند نیست.
   *  ⛔ نشانی از تنظیمات یا نوارِ نشانی خوانده نمی‌شود.
   */
  var TUNNEL = 'https://api.vill3n.top';

  function httpBaseOf(server) {
    var b = String(server || '').trim().replace(/\/+$/, '');
    if (!b) return '';
    if (/^wss:\/\//i.test(b)) return 'https://' + b.slice(6);
    if (/^ws:\/\//i.test(b)) return 'http://' + b.slice(5);
    if (!/^https?:\/\//i.test(b)) return 'https://' + b;
    return b;
  }

  /** نشانی‌هایی که ثبتِ پوش امتحان می‌کند — تکراری نه. */
  function pushBases(c) {
    var out = [];
    var home = httpBaseOf(c && c.srv);
    if (home) out.push(home);
    if (out.indexOf(TUNNEL) < 0) out.push(TUNNEL);
    return out;
  }

  /** ‎base64url‎ ⇒ بایت — همان شکلی که ‎applicationServerKey‎ می‌خواهد. */
  function b64uBytes(s) {
    var b = String(s || '').replace(/-/g, '+').replace(/_/g, '/');
    while (b.length % 4) b += '=';
    var raw = (typeof atob === 'function') ? atob(b) : Buffer.from(b, 'base64').toString('binary');
    var out = new Uint8Array(raw.length);
    for (var i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
    return out;
  }

  /*
   *  ══ شورا، چ۴ — «پمپ‌هایم»: یک گوشی، چند پمپ، هیچ قاطی ════════════════════
   *
   *  فهرستِ پمپ‌های این گوشی فقط **کد و نام** است (‎pumpKar.v1.pumps‎) — همان
   *  کدِ هشت‌رقمی که از قبل در ‎cfg.code‎ می‌ماند. ⛔ هیچ عکس، هیچ رمز و هیچ
   *  عددی از پمپی که باز نیست روی گوشی نمی‌نشیند: نمای «همهٔ پمپ‌ها» عکسِ هر
   *  پمپ را جدا با **کدِ خودِ همان پمپ** از سرورِ حساب می‌خواند و فقط در
   *  حافظهٔ همان صفحه نگه می‌دارد. ⛔ عددهای «حساب‌ها» (چهار عددِ برنامهٔ
   *  کامپیوتر) فقط برای پمپی که رمزش در **همین اجرا** درست زده شده — رمزِ
   *  یک پمپ هیچ پمپِ دیگری را باز نمی‌کند (هشِ همان پمپ، ‎pumpSummary‎).
   */
  function pumpListAdd(list, p) {
    var out = (Array.isArray(list) ? list : []).filter(function (x) { return x && x.code; });
    if (!p || !p.code) return out;
    var key = String(p.stn || p.code);
    var i = -1;
    out.forEach(function (x, j) { if (String(x.stn || x.code) === key || x.code === p.code) i = j; });
    var row = { code: String(p.code), stn: String(p.stn || ''), name: String(p.name || '') };
    if (i >= 0) { if (!row.name) row.name = out[i].name || ''; out[i] = row; } else out.push(row);
    return out;
  }

  function pumpListDrop(list, key) {
    key = String(key || '');
    return (Array.isArray(list) ? list : []).filter(function (x) {
      return x && x.code && String(x.stn || x.code) !== key && x.code !== key;
    });
  }

  // ══════════════════════════════════════════════════════════════════════
  //  «کی تیل دارد، کی قرضدار، کی صاف» — هر حساب جدا (۱۴۰۵/۰۷/۲۰)
  // ══════════════════════════════════════════════════════════════════════
  //
  //  صاحب ریپو: «دقیق آدم متوجه نمی‌شود کی تیل دارد و کی نه… در حسابِ یک شخص
  //  چندین حسابِ فرعی است و آن‌ها را هم در یک حساب نشان می‌دهد در حالی که حسابِ
  //  جداگانه است… نمی‌شود دید که حسابش واحدِ تیل است یا پول… که یک آدمِ بی‌سواد
  //  هم بفهمد.»
  //
  //  ⛔ هیچ عددی این‌جا ساخته نمی‌شود. «الباقی»ی هر تیل همان خانهٔ پنجمِ ‎fuels‎
  //  است (‎AcctSnapshots.Leg‎: برد + فیصدی − رسید) و فقط علامتش خوانده می‌شود:
  //      بیشتر از صفر ⇒ 🔴 قرضدار   ·   کمتر از صفر ⇒ 🛢️ تیل دارد / 💵 پول دارد   ·   صفر ⇒ ⚪ صاف
  //  همان «تمام‌شده/موجودی دارد»ِ برنامهٔ کامپیوتر (‎DebtCalculationService.Status‎:
  //  مانده = اعتبار − مصرف = −الباقی).
  //  ⛔ هر حساب (اصلی و هر فرعی) کارتِ خودش، حالِ خودش و واحدِ خودش را دارد —
  //  هیچ جمعی میانِ حساب‌ها زده نمی‌شود.

  /** «حساب به لیتر» یا «حساب به پول» — واحدِ دفترِ فعالِ همان حساب در برنامه. */
  var BOOK_WORD = { fuel: 'حساب به لیتر', money: 'حساب به پول' };
  var UNIT_WORD = { fuel: 'لیتر', money: 'افغانی' };

  /** دو دفترِ یک حساب؛ برنامهٔ کهنه‌تر فقط دفترِ فعال را می‌فرستد. */
  function booksOf(a) {
    a = a || {};
    if (a.books && a.books.length) return a.books.map(function (b) {
      return { money: !!b.money, on: !!b.on, sum: b.s || [], fuels: b.f || [], head: b.h || [], rows: b.r || [] };
    });
    return [{ money: a.unit === 'money', on: true, sum: a.sum || [], fuels: a.fuels || [],
              head: a.head || [], rows: a.rows || [], legacy: true }];
  }

  /** علامتِ الباقی ⇒ حال. نیم‌سنت (گردِ دو رقمِ اعشار) صفر است. */
  function standOf(v) {
    v = num(v);
    return v > 0.004 ? 'owe' : v < -0.004 ? 'has' : 'zero';
  }

  /** نشان و واژهٔ هر حال — یک جا، برای کارت، صفحهٔ شخص و ربات. */
  function standLabel(stand, unit) {
    if (stand === 'owe') return { i: '🔴', w: 'قرضدار' };
    if (stand === 'has') return unit === 'money' ? { i: '💵', w: 'پول دارد' } : { i: '🛢️', w: 'تیل دارد' };
    return { i: '⚪', w: 'صاف' };
  }

  /** خط‌های یک دفتر: هر تیلی که عددی دارد، با الباقی و واحدش. */
  function bookLines(b) {
    var unit = b && b.money ? 'money' : 'fuel', out = [];
    ((b && b.fuels) || []).forEach(function (f) {
      if (![1, 2, 4].some(function (k) { return num(f[k]) !== 0; })) return;
      var alb = num(f[4]);
      out.push({ fuel: /دیزل/.test(f[0]) ? 'diesel' : 'petrol', unit: unit, alb: alb,
                 amt: Math.abs(alb), stand: standOf(alb) });
    });
    return out;
  }

  /** حالِ چند خط: یکی قرضدار ⇒ قرضدار؛ وگرنه یکی دارد ⇒ دارد؛ وگرنه صاف. */
  function linesStand(lines) {
    var owe = lines.filter(function (l) { return l.stand === 'owe'; })[0];
    if (owe) return { stand: 'owe', unit: owe.unit };
    var has = lines.filter(function (l) { return l.stand === 'has'; })[0];
    return has ? { stand: 'has', unit: has.unit } : { stand: 'zero', unit: '' };
  }

  /** دفتری که چیزی دارد: ردیفی، یا تیلی با عدد، یا جمعی جز صفر. */
  function bookHasData(b) {
    if (!b) return false;
    if ((b.rows || []).length) return true;
    if ((b.fuels || []).some(function (f) { return [1, 2, 3, 4].some(function (k) { return num(f[k]) !== 0; }); })) return true;
    return (b.sum || []).some(function (x) { return num(x && x[1]) !== 0; });
  }

  /**
   *  ⛔ یک حساب = یک واحد روی گوشی (صاحب ریپو، ۱۴۰۵/۰۷/۲۰: «چرا پیش‌فرض همان واحدی
   *  که تیل یا پول دارد را نشان نمی‌دهد»). واحد از روی **داده** انتخاب می‌شود، نه از
   *  پرچمِ «فعال»ِ برنامه: دفتری که چیزی دارد. فقط اگر هر دو دفتر چیز دارند، فعال اول
   *  و دیگری دوم (هر دو با نامِ خودشان)؛ اگر هیچ‌کدام، همان دفترِ فعال.
   *  ⛔ هیچ عددی ساخته نمی‌شود — فقط یکی از دو دفترِ عکس برگزیده می‌شود.
   */
  function shownBooks(a) {
    var bs = booksOf(a);
    var on = bs.filter(function (b) { return b.on; })[0] || bs[0];
    var full = bs.filter(bookHasData);
    if (!full.length) return [on];
    full.sort(function (x, y) { return (y === on) - (x === on); });
    return full.slice(0, 2);
  }

  /**
   *  حالِ یک حساب — همان یک حال در فهرست، صفحهٔ شخص و ربات.
   *  ‎blocks‎ = دفترهای روی صفحه (معمولاً یکی)؛ ‎unit‎ = واحدِ نخستین.
   */
  function acctState(a) {
    a = a || {};
    var shown = shownBooks(a), all = [];
    var blocks = shown.map(function (b) {
      var u = b.money ? 'money' : 'fuel', ls = bookLines(b);
      all = all.concat(ls);
      return { book: b, unit: u, bookWord: BOOK_WORD[u], lines: ls, full: bookHasData(b) };
    });
    var unit = blocks[0].unit, st = linesStand(all);
    var lab = standLabel(st.stand, st.unit || unit);
    var warn = st.stand === 'owe' && a.st === 'out' ? '⛔ اعتبارش تمام شده — اضافه ندهید'
      : st.stand === 'has' && a.st === 'low' ? '⚠️ کم مانده — با احتیاط بدهید' : '';
    return { unit: unit, unitWord: UNIT_WORD[unit], bookWord: BOOK_WORD[unit], stand: st.stand,
             icon: lab.i, word: lab.w, lines: all, blocks: blocks, empty: !blocks[0].full, other: [], warn: warn };
  }

  /** حسابِ فرعی؟ برنامه نامِ حسابِ اصلی را خالی می‌فرستد. */
  function isSub(a) {
    var t = String((a && a.title) || '').trim();
    return !!t && t !== 'حسابِ اصلی';
  }

  /** نامِ کارت: حسابِ فرعی نامِ خودش را دارد؛ حسابِ اصلی نامِ شخص را. */
  function acctName(p, a) {
    return a && isSub(a) ? String(a.title).trim() : String((p && p.name) || '');
  }

  /**
   *  برنامهٔ خیلی کهنه که حساب‌ها را نمی‌فرستد: همان سه الباقیِ شخص (‎bal‎) و حالش.
   *  ‎bal‎ همان علامت را دارد (‎DebtCalculationService.Balances‎: بیشتر از صفر = قرضدار).
   */
  function personState(p) {
    p = p || {};
    var b = p.bal || {}, lines = [];
    [['petrol', 'fuel', b.petrol], ['diesel', 'fuel', b.diesel], ['money', 'money', b.money]].forEach(function (x) {
      var v = num(x[2]);
      if (v !== 0) lines.push({ fuel: x[0], unit: x[1], alb: v, amt: Math.abs(v), stand: standOf(v) });
    });
    var st = lines.length ? linesStand(lines)
      : { stand: p.status === 'out' ? 'owe' : p.status === 'ok' || p.status === 'low' ? 'has' : 'zero', unit: 'fuel' };
    var lab = standLabel(st.stand, st.unit);
    var warn = st.stand === 'owe' && p.status === 'out' ? '⛔ اعتبارش تمام شده — اضافه ندهید'
      : st.stand === 'has' && p.status === 'low' ? '⚠️ کم مانده — با احتیاط بدهید' : '';
    return { unit: '', unitWord: '', bookWord: '', stand: st.stand, icon: lab.i, word: lab.w,
             lines: lines, other: [], warn: warn };
  }

  /** «⛽ پطرول: 320 لیتر قرضدار» — یک خط، با واحد. */
  function lineText(l) {
    var name = l.fuel === 'diesel' ? '🟤 دیزل' : l.fuel === 'money' ? '💵 پول' : '⛽ پطرول';
    var w = standLabel(l.stand, l.unit).w;
    return name + ': ' + (l.stand === 'zero' ? 'صاف' : fmt(l.amt) + ' ' + UNIT_WORD[l.unit] + ' ' + w);
  }

  /**
   *  هر حساب یک کارتِ جدا: شخصی با سه حساب ⇒ سه کارت. شخصی که برنامه‌اش حساب
   *  نفرستاده ⇒ یک کارت از روی خودِ شخص. ‎i‎ = شمارهٔ حساب در ‎p.accounts‎.
   */
  function acctEntries(p) {
    var acc = (p && p.accounts) || [];
    if (!acc.length) return [{ p: p, a: null, i: -1, st: p.status || 'none', s: personState(p) }];
    return acc.map(function (a, i) { return { p: p, a: a, i: i, st: a.st || 'none', s: acctState(a) }; });
  }

  /** ترتیبِ فهرست: قرضدارِ تمام‌شده، قرضدار، کم‌مانده، دارد، صاف. */
  function entryRank(e) {
    var s = e.s.stand;
    return s === 'owe' ? (e.st === 'out' ? 0 : 1) : s === 'has' ? (e.st === 'low' ? 2 : 3) : 4;
  }

  /**
   *  مخزنِ یک تیل برای نمایش — همان عددهای برنامه. ‎pct = -1‎ یعنی برنامهٔ کهنه
   *  ظرفیت نفرستاده (درصد از هیچ جای دیگری ساخته نمی‌شود).
   */
  function tankView(x) {
    x = x || {};
    function fill(amount, capacity, supplied) {
      if (amount == null || !(capacity > 0)) return -1;
      if (amount <= 0) return 0;
      var pct = reading(supplied);
      return Math.max(0, Math.min(100, pct == null ? Math.round(amount / capacity * 1000) / 10 : pct));
    }
    var cap = reading(x.cap) || 0, show = reading(x.show), thr = reading(x.threshold) || 0;
    if (show != null) show = Math.max(0, show);
    var level = show == null ? 'unknown' : show === 0 ? 'out'
      : x.low === true || (thr > 0 && show <= thr) ? 'low' : x.near === true ? 'near' : 'ok';
    return {
      show: show, cap: cap, capSet: x.capSet !== false, pct: fill(show, cap, x.pct), threshold: thr,
      thrPct: cap > 0 && thr > 0 ? Math.max(0, Math.min(100, thr / cap * 100)) : -1,
      level: level, label: { unknown: 'نامشخص', out: 'خالی', low: 'کم', near: 'نزدیک حد', ok: 'موجود' }[level],
      tanks: (Array.isArray(x.tanks) ? x.tanks : []).map(function (t) {
        var cur = reading(t.cur), tc = reading(t.cap) || 0;
        if (cur != null) cur = Math.max(0, cur);
        var low = cur > 0 && t.low === true;
        return { n: t.n, cap: tc, cur: cur, pct: fill(cur, tc, t.pct), act: !!t.act, low: low,
          empty: cur === 0, state: cur == null ? 'نامشخص' : cur === 0 ? 'خالی' :
            (t.act ? 'در حال مصرف' : 'ذخیره') + (low ? ' · کم مانده' : '') };
      })
    };
  }

  /**
   *  خلاصهٔ یک پمپ برای کارتِ «همهٔ پمپ‌ها». ‎ownedGate‎ = هشی که رمزش در همین
   *  اجرا برای **همین** پمپ درست زده شده؛ فقط اگر با ‎gate‎ِ همین عکس یکی باشد،
   *  چهار عددِ «حساب‌ها» برمی‌گردد. نام‌های قرض‌داران هیچ‌وقت — فقط شمار.
   */
  function pumpSummary(snap, ownedGate) {
    if (!snap || typeof snap !== 'object') return null;
    var t = snap.tank || {}, people = snap.debtors || [];
    var c = { out: 0, low: 0, ok: 0 };
    people.forEach(function (p) { if (p && c[p.status] !== undefined) c[p.status]++; });
    function tk(x) {
      var v = tankView(x);
      return { show: v.show, low: v.level === 'low' || v.level === 'out', near: v.level === 'near', label: v.label };
    }
    var og = ownedGate && typeof ownedGate === 'object' ? ownedGate.gate : ownedGate;
    var owned = !!snap.gate && !!og && og === snap.gate;
    var ban = ownedGate && typeof ownedGate === 'object' && ownedGate.banner ? ownedGate.banner : snap.banner;
    return {
      name: (snap.station && snap.station.name) || '',
      at: snap.at || '',
      tank: { petrol: tk(t.petrol), diesel: tk(t.diesel) },
      counts: c, people: people.length,
      hasGate: !!snap.gate,
      banner: owned ? (ban || []).map(function (b) { return [String(b[0] || ''), String(b[1] || ''), String(b[2] || '')]; }) : null
    };
  }

  if (typeof module !== 'undefined' && module.exports)
    module.exports = {
      answer: answer, askedMonth: askedMonth, monthHit: monthHit, anyWord: anyWord,
      norm: norm, num: num, verifyPassword: verifyPassword,
      isSealed: isSealed, ownerSealKey: ownerSealKey, openSeal: openSeal,
      wsBaseOf: wsBaseOf, doorsFor: doorsFor, freshAlerts: freshAlerts,
      httpBaseOf: httpBaseOf, pushBases: pushBases, b64uBytes: b64uBytes, TUNNEL: TUNNEL,
      pumpListAdd: pumpListAdd, pumpListDrop: pumpListDrop, pumpSummary: pumpSummary,
      standOf: standOf, acctState: acctState, shownBooks: shownBooks, acctName: acctName, personState: personState, acctEntries: acctEntries,
      entryRank: entryRank, lineText: lineText, tankView: tankView, booksOf: booksOf
    };

  if (typeof document === 'undefined') return;   // آزمونِ Node این‌جا می‌ایستد

  // ══════════════════════════════════════════════════════════════════════
  //  تنظیمات، وصل شدن، قفل
  // ══════════════════════════════════════════════════════════════════════

  var KEY = 'pumpKar.v1';
  //  ‎code‎ کدِ هشت‌حرفیِ پمپ است (درِ اپ)؛ ‎name‎ نامش برای نمایش پیش از
  //  اولین عکس. بقیه همان سه چیزِ همیشگیِ سرورِ خانگی.
  var cfg = { srv: '', tok: '', stn: '', code: '', name: '' };
  var data = null, ws = null, retry = 0, unlocked = false, timer = 0;

  /*
   *  ⚠️ جداسازیِ پمپ‌ها — «با پمپ‌های دیگه قاطی نشه، اینو خیلی جدی بگیر»
   *
   *  هر چیزی که از یک پمپ در گوشی می‌ماند (آخرین عکس، خبرهایی که گفته
   *  شده) زیرِ کلیدِ **همان پمپ** می‌نشیند: ‎pumpKar.v1.snap.<کد>‎. پس
   *  کارمندی که با کدِ پمپِ دیگری وارد شود، حتی یک لحظه هم عکسِ پمپِ
   *  قبلی را نمی‌بیند، و عکسِ پمپِ قبلی پاک می‌شود.
   */
  function stnKey(suffix) { return KEY + '.' + suffix + '.' + (cfg.stn || ''); }

  function load() {
    try {
      var raw = localStorage.getItem(KEY);
      if (raw) {
        var o = JSON.parse(raw);
        cfg.srv = o.srv || ''; cfg.tok = o.tok || ''; cfg.stn = o.stn || '';
        cfg.code = o.code && window.PumpCloud ? PumpCloud.normalizeCode(o.code) : (o.code || ''); cfg.name = o.name || '';
      }
    } catch (e) { }
    // A partial write can leave only the pump list and the current cache.
    // Never guess between pumps or restore an owner session.
    if (!cfg.stn && !cfg.srv && !cfg.code && window.PumpCloud) {
      var list = loadPumps(), only = list.length === 1 && list[0];
      if (only && only.stn && PumpCloud.normalizeCode(only.code).length === 8) {
        try {
          if (!localStorage.getItem(KEY) && localStorage.getItem(KEY + '.snap.' + only.stn)) {
            cfg.code = PumpCloud.normalizeCode(only.code);
            cfg.stn = only.stn;
            cfg.name = only.name || '';
            save();
          }
        } catch (e) { }
      }
    }
    try {
      var cached = localStorage.getItem(stnKey('snap'));
      if (cached) data = JSON.parse(cached);      // تا بی‌اینترنت هم چیزی باشد
    } catch (e) { }
    try { toldKeys = JSON.parse(localStorage.getItem(stnKey('told')) || '{}') || {}; } catch (e) { toldKeys = {}; }
  }

  var requestedStorage = false;
  function protectStorage() {
    if (requestedStorage) return;
    requestedStorage = true;
    try {
      if (navigator.storage && navigator.storage.persist) navigator.storage.persist().catch(function () { });
    } catch (e) { }
  }

  function save() {
    // Prioritize the small pairing over the replaceable snapshot on a full device.
    var stored = false;
    try {
      if (!cfg.code && !cfg.srv && !cfg.stn) localStorage.removeItem(KEY);
      else localStorage.setItem(KEY, JSON.stringify(cfg));
      stored = true;
    } catch (e) {
      if (e.name === 'QuotaExceededError' && cfg.stn) {
        try {
          localStorage.removeItem(stnKey('snap'));
          localStorage.setItem(KEY, JSON.stringify(cfg));
          stored = true;
        } catch (ignored) { }
      }
    }
    var warning = $('storageWarning');
    if (warning) warning.classList.toggle('hidden', stored);
    if (!stored) return;
    if (cfg.code || cfg.srv) protectStorage();
    //  شورا چ۴: پمپی که باز است در «پمپ‌هایم» هم هست — فقط کد و نام
    if (cfg.code && cfg.stn) savePumps(pumpListAdd(loadPumps(), { code: cfg.code, stn: cfg.stn, name: cfg.name }));
  }

  function loadPumps() {
    try { return pumpListAdd(JSON.parse(localStorage.getItem(KEY + '.pumps') || '[]'), null); } catch (e) { return []; }
  }
  function savePumps(list) {
    //  ⛔ فهرستِ خالی یعنی هیچ کلیدی — «خروج از تنها پمپ» هیچ ردی در گوشی نمی‌گذارد
    try {
      if (list.length) localStorage.setItem(KEY + '.pumps', JSON.stringify(list));
      else localStorage.removeItem(KEY + '.pumps');
    } catch (e) { }
    pumpsButtons();
  }

  /** رفتن به پمپِ دیگر: هر چه از پمپِ قبلی در گوشی مانده پاک می‌شود. */
  var stationGeneration = 0;
  function switchStation(stn) {
    var next = String(stn || '');
    if (cfg.stn === next && data) return;
    stationGeneration++;
    //  ⛔ خبرِ پمپِ قبلی نباید به این گوشی برسد: اشتراکِ پوش **باطل** می‌شود
    //  (نشانی‌اش برای همیشه می‌میرد، پس سرورِ پمپِ قبلی دیگر راهی ندارد) و
    //  برای پمپِ تازه از نو ساخته می‌شود.
    if (cfg.stn && cfg.stn !== next) dropPush(cfg);
    try {
      if (cfg.stn) {
        localStorage.removeItem(stnKey('snap'));
        localStorage.removeItem(stnKey('told'));
        localStorage.removeItem(stnKey('mode'));
        localStorage.removeItem(stnKey('push'));
        localStorage.removeItem(stnKey('ok'));
      }
      localStorage.removeItem(KEY + '.snap');      // کلیدِ قدیمیِ بی‌پمپ
      localStorage.removeItem(KEY + '.told');
    } catch (e) { }
    cfg.stn = next;
    clearOwnerPanes();
    $('inPass').value = '';
    $('homeFuel').innerHTML = '';
    $('homeFuel').classList.add('hidden');
    dropOwner();
    data = null;
    toldKeys = {};
    unlocked = false;
    pendingOwner = false;
    fromCloud = false;
    mode = '';
  }

  /** فقط عکسِ همین پمپ پذیرفته می‌شود — چه از سرورِ خانگی چه از ابر. */
  function acceptSnapshot(v, viaCloud) {
    if (!v || typeof v !== 'object') return false;
    // ⛔ شماره‌ای که از آینده آمده (ساعتِ کامپیوترِ پمپ آن لحظه جلو بود) قفل
    // نیست — وگرنه هر عکسِ درستِ بعدی تا رسیدنِ همان آینده رد می‌شد و گوشی دیگر
    // به‌روز نمی‌شد (۱۴۰۵/۰۷/۱۵). ساعتِ گوشی خودش از شبکه می‌آید.
    var future = !!(data && data.seq && data.seq > Date.now() + 600000);
    // ⚠️ عکسِ کهنه هرگز جای تازه را نگیرد
    if (!future && data && data.seq && (v.seq || 0) < data.seq) return false;
    // ⚠️ عکسِ سرورِ حساب با همان شماره جای عکسِ زندهٔ سوکت را نمی‌گیرد
    if (!future && viaCloud && data && !fromCloud && (v.seq || 0) <= (data.seq || 0)) return false;
    data = v;
    fromCloud = !!viaCloud;
    try { localStorage.setItem(stnKey('snap'), JSON.stringify(data)); } catch (e) { }
    attachOwner(data);
    render();
    refreshSeal();
    return true;
  }

  var fromCloud = false;

  /*
   *  ══ دو در: «حساب‌های پمپ» و «کارمندان» ═══════════════════════════════
   *
   *  خواستهٔ صریحِ صاحب ریپو: «وقتی اپ باز می‌شود دو بخش باشد: یکی برای
   *  دیدنِ حساب‌های پمپ، یکی برای کارمندان تا افرادی که تیل دارند و ندارند
   *  را با مخزن ببینند.»
   *
   *  ‎mode‎ زیرِ کلیدِ همان پمپ می‌ماند (‎stnKey('mode')‎) تا با کدِ پمپِ
   *  دیگر، درِ قبلی به یاد نماند. هر دو در فقط می‌خوانند.
   */
  var mode = '';
  // All icon paths are static. No server-provided text goes into SVG.
  var paths = {
    paneDash: 'M3 10 12 3l9 7v10H15v-7H9v7H3Z',
    paneSec: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
    paneDebt: 'M15 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2M12 7a3.5 3.5 0 1 1-7 0 3.5 3.5 0 1 1 7 0M16 4a3.5 3.5 0 0 1 0 7m1 3a6 6 0 0 1 5 6',
    paneTank: 'M12 2C10 6 4.5 10 4.5 14a7.5 7.5 0 0 0 15 0C19.5 10 14 6 12 2ZM8 14a4 4 0 0 0 3 4',
    paneBot: 'M7 6h10a4 4 0 0 1 4 4v5a4 4 0 0 1-4 4h-4l-5 3v-3H7a4 4 0 0 1-4-4v-5a4 4 0 0 1 4-4zm5 0V2m-1 0h2M8 11v2m8-2v2m-6 2q2 1 4 0',
    search: 'M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0zm-2 5 6 6',
    calendar: 'M3 5h18v16H3zM7 3v4m10-4v4M3 10h18M7 14h2m3 0h2m-7 3h2',
    paneStaff: 'M3 21h13M5 21V4a1 1 0 0 1 1-1h7a1 1 0 0 1 1 1v17M5 10h9m0 3h1a2 2 0 0 1 2 2v2a2 2 0 0 0 4 0V9l-4-4m1 1v4h3',
    book: 'M5 18V5a2 2 0 0 1 2-2h12v18H7a2.5 2.5 0 1 1 0-5h12M9 7h6M9 11h3',
    lock: 'M5 10h14v11H5zM8 10V7a4 4 0 1 1 8 0v3m-4 5v2',
    add: 'M5 12h14M12 5v14', back: 'M4 12h16m-6-6 6 6-6 6', next: 'M20 12H4m6-6-6 6 6 6',
    exit: 'M10 4H4v16h6m0-8h11m-5-5 5 5-5 5',
    stack: 'M2 8l10-5 10 5-10 5zM2 12l10 5 10-5M2 16l10 5 10-5',
    qr: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h2v3h5v4h-2m-5-1v1m7-7h-.5',
    mail: 'M3 5h18v14H3zM3 6l9 7 9-7',
    bell: 'M4 17h16l-2-4V9a6 6 0 0 0-12 0v4zM10 20a2.5 2.5 0 0 0 4 0',
    moon: 'M20.7 14A9 9 0 0 1 10 3.3 9 9 0 1 0 20.7 14Z',
    sun: 'M17 12a5 5 0 1 1-10 0 5 5 0 1 1 10 0M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1',
    mic: 'M9 6a3 3 0 0 1 6 0v5a3 3 0 0 1-6 0zM5 11a7 7 0 0 0 14 0m-7 7v4',
    stop: 'M6 6h12v12H6z',
    swap: 'M3 7h17l-4-4M21 17H4l4 4', up: 'M3 18l6-7 4 4 8-10m-7 0h7v7',
    invoice: 'M5 3h14v18l-4-2-3 2-3-2-4 2zM9 8h6m-6 4h4',
    wallet: 'M19 9V6H5a2 2 0 0 1 0-4h11v4M3 4v14a2 2 0 0 0 2 2h14v-5m2-5h-7v5h7z',
    clock: 'M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0M12 7v5l3 2',
    office: 'M3 21h18M5 21V3h10v18m0-13h4v13M9 7h2m-2 4h2m-2 4h2',
    warning: 'M12 3 2 21h20ZM12 10v4m0 3v.2',
    photo: 'M3 4h18v16H3zM3 16l5-5 5 5 3-3 5 5M17 8a1 1 0 1 1-2 0 1 1 0 1 1 2 0',
    print: 'M6 8V3h12v5M6 17H3V8h18v9h-3M6 14h12v7H6zm10-3h1',
    check: 'M4 12l5 5L20 6'
  };
  function icon(key) {
    return '<svg class="glyph" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d="' +
      paths[key] + '"/></svg>';
  }
  var NAVS = {
    owner: [
      ['paneDash', 'خانه'], ['paneSec', 'بخش‌ها'], ['paneDebt', 'قرض‌داران'],
      ['paneTank', 'مخزن'], ['paneBot', 'ربات']
    ],
    staff: [['paneStaff', 'تیل دارد؟'], ['paneTank', 'مخزن'], ['paneBot', 'ربات']]
  };
  var ALERT_PANES = ['paneDash', 'paneStaff', 'paneTank'];
  var curPane = '';
  var ALL_PANES = ['paneHome', 'paneDash', 'paneStaff', 'paneBot', 'paneDebt', 'paneTank', 'paneSec'];

  function loadMode() {
    try { mode = localStorage.getItem(stnKey('mode')) || ''; } catch (e) { mode = ''; }
    if (mode !== 'owner' && mode !== 'staff') mode = '';
  }

  function setMode(m) {
    //  ⛔ «📒 حساب‌ها» فقط با رمزِ برنامه (یا پمپِ بی‌رمز) — کارمندان آزاد
    if (m === 'owner' && !ownerOk()) { askOwner(); return; }
    if (mode !== m) clearReports();
    mode = m === 'staff' ? 'staff' : (m === 'owner' ? 'owner' : '');
    try {
      if (mode) localStorage.setItem(stnKey('mode'), mode);
      else localStorage.removeItem(stnKey('mode'));
    } catch (e) { }
    buildNav();
    var seg = $('modeSeg');
    if (seg) {
      seg.classList.toggle('hidden', !mode);
      Array.prototype.forEach.call(seg.querySelectorAll('button'), function (b) {
        b.setAttribute('aria-selected', String(b.getAttribute('data-mode') === mode));
      });
    }
    lockButton();
    if (!mode) { goPane('paneHome', true); render(); return; }
    goPane(NAVS[mode][0][0], true);
    render();
  }

  function buildNav() {
    var nav = $('nav');
    if (!nav) return;
    nav.innerHTML = (NAVS[mode] || []).map(function (n) {
      return '<button data-pane="' + n[0] + '">' + icon(n[0]) + '<span>' + n[1] + '</span></button>';
    }).join('');
    nav.classList.toggle('hidden', !mode || !unlocked);
  }

  /** نشانیِ داخلِ لینک/کیو‌آر برداشته و از نوارِ نشانی پاک می‌شود. */
  var pendingCode = '';

  function readUrl() {
    var p = new URLSearchParams(location.search);
    var got = false;
    //  لینک/کیو‌آرِ «با کدِ پمپ» (‎?code=‎): همان کد را خودش می‌زند
    if (p.get('code')) {
      pendingCode = p.get('code');
      try { history.replaceState(null, '', location.pathname); } catch (e) { }
    }
    if (p.get('server')) { cfg.srv = p.get('server'); got = true; }
    if (p.get('token')) { cfg.tok = p.get('token'); got = true; }
    if (p.get('station')) { switchStation(p.get('station')); got = true; }
    if (got) {
      cfg.code = '';          // کیو‌آر راهِ خودش را دارد؛ کدِ قبلی مالِ این پمپ نیست
      save();
      // ⚠️ رمز نباید در نوارِ نشانی بماند و در تاریخچهٔ مرورگر ثبت شود
      try { history.replaceState(null, '', location.pathname); } catch (e) { }
    }
  }

  /*
   *  ══ وصل شدنِ واقعی — سه در، مهلتِ هر در، و عکسِ سرورِ حساب همان لحظه ══
   *
   *  گزارشِ صاحب ریپو (۱۴۰۵/۰۷/۱۴): «اندروید و آیفون هیچ‌کدام کار نمی‌کنن…
   *  یا می‌گه وصل است و جواب نمی‌ده، یا وصل است و اطلاعاتِ همون حساب رو نشون
   *  نمی‌ده.» با سرورهای واقعی بازسازی شد (‎tools/check-kar-real.mjs‎):
   *
   *   ۱) صفحهٔ ‎https‎ (آیفون، سافاری) حق ندارد به ‎ws://192.168…‎ وصل شود
   *      (Mixed Content) — و کرومیوم/وب‌کیت نه خطا می‌دهند نه ‎close‎: سوکت
   *      تا ابد «در حالِ وصل شدن» می‌ماند.
   *   ۲) گوشی روی دیتای خودش (بیرون از وای‌فایِ پمپ) به نشانیِ شبکهٔ پمپ
   *      نمی‌رسد و همان سوکت بی‌پایان آویزان می‌ماند.
   *   ۳) عکسِ سرورِ حساب فقط «پس از دو بار نشدن» پرسیده می‌شد — و چون سوکت
   *      هیچ‌وقت نشد نمی‌گفت، هیچ‌وقت.
   *
   *  پس: ⛔ هر در مهلت دارد (‎OpenWait‎)؛ ⛔ درِ ‎ws://‎ روی صفحهٔ ‎https‎ اصلاً
   *  امتحان نمی‌شود؛ ⛔ درِ سوم همان سرورِ خانگی است از راهِ تونلِ قفل‌شده
   *  (‎TUNNEL‎ — ‎wss://…/station‎، همان مسیر، همان رمزِ خواندن)؛ و ⛔ عکسِ
   *  سرورِ حساب همان لحظهٔ باز شدن پرسیده می‌شود، هم‌زمان با سوکت.
   */
  var door = 0, gen = 0, openTimer = 0, wsLive = false;
  var OpenWait = 5000;

  /** نشانیِ ‎ws://‎ از صفحهٔ ‎https‎ = Mixed Content (مگر خودِ همین دستگاه). */
  function blockedDoor(url) {
    try {
      if (location.protocol !== 'https:') return false;
      if (!/^ws:\/\//i.test(url)) return false;
      var h = url.replace(/^ws:\/\//i, '').split(/[/:?#]/)[0];
      return h !== 'localhost' && h !== '127.0.0.1';
    } catch (e) { return false; }
  }

  /** همهٔ درهای امروز، به ترتیب: شبکهٔ پمپ (دو در) و بعد تونل. */
  function doors() {
    var out = [];
    if (cfg.srv) doorsFor(cfg).forEach(function (d) { if (!blockedDoor(d.url)) out.push(d); });
    //  درِ تونل فقط با کدِ پمپ و رمزِ خواندن معنا دارد، و فقط درِ تازه
    //  (‎/station‎) — پورتِ عمومیِ سرورِ خانگی درِ قدیمی را باز نمی‌کند.
    if (cfg.stn && cfg.tok) {
      var t = doorsFor({ srv: TUNNEL, stn: cfg.stn, tok: cfg.tok })[0];
      if (!out.some(function (d) { return d.url === t.url; })) out.push({ name: 'tunnel', url: t.url, path: t.path });
    }
    return out;
  }

  /** نشانیِ همان دری که الان امتحان می‌شود. */
  function wsUrl() { var d = doors(); return d.length ? d[door % d.length].url : ''; }
  function livePath() { var d = doors(); return d.length ? d[door % d.length].path : 'live'; }

  function live(on, text) {
    var dot = $('liveDot'), t = $('liveText');
    if (dot) dot.className = 'dot ' + (on ? 'on' : 'off');
    if (t) t.textContent = text;
    var st = $('lockState');
    if (st && !data) st.textContent = text;
  }

  /** حالی که روی صفحه نوشته می‌شود وقتی سوکت هنوز چیزی نداده — راست، نه امید. */
  function waitingText() {
    if (data && fromCloud) return cloudText();
    if (data) return 'آخرین عکسِ ذخیره‌شده — در حالِ وصل شدن…';
    if (cloudNone) return 'برنامهٔ کامپیوترِ پمپ هنوز هیچ عکسی نفرستاده — روشن و وصل است؟';
    return 'در حالِ وصل شدن…';
  }

  function connect() {
    var list = doors();
    clearTimeout(openTimer);
    try { if (ws) ws.close(); } catch (e) { }
    ws = null;
    if (!list.length) { live(false, waitingText()); cloudPoll(true); return; }
    var my = ++gen, opened = false, d = list[door % list.length];
    if (!wsLive) { live(false, waitingText()); cloudPoll(true); }
    var sock;
    try { sock = new WebSocket(d.url); } catch (e) { nextDoor(my); return; }
    ws = sock;
    //  ⛔ سوکتی که در مهلت جواب نداد رها می‌شود — مرورگر خودش هیچ‌وقت نمی‌گوید.
    openTimer = setTimeout(function () { if (my === gen && !opened) nextDoor(my); }, OpenWait);

    sock.onopen = function () {
      if (my !== gen) return;
      sock.send(JSON.stringify({ op: 'sub', subId: 'live', event: 'value', path: d.path }));
    };
    sock.onmessage = function (ev) {
      if (my !== gen) return;
      var m;
      try { m = JSON.parse(ev.data); } catch (e) { return; }
      if (m.op === 'connected') {
        // این در جواب داد — تا وقتی کار می‌کند همین بماند
        opened = true;
        clearTimeout(openTimer);
        retry = 0;
        return;
      }
      if (m.op === 'error') {
        // ⚠️ شاید فقط این در نبود، نه این‌که رمز غلط باشد: سرورِ قدیمی
        // ‎/station‎ ندارد و سرورِ تازه پمپِ ناشناس را نمی‌شناسد. درِ بعدی
        // را امتحان کن و تنها وقتی «رمز غلط» بگو که همه رد کرده باشند.
        rejected++;
        nextDoor(my);
        return;
      }
      if (m.op === 'event' && m.subId === 'live') {
        opened = true;
        clearTimeout(openTimer);
        rejected = 0;
        if (m.value && typeof m.value === 'object') {
          acceptSnapshot(m.value, false);
          wsLive = true;
          cloudPoll(false);
          live(true, (d.name === 'tunnel' ? 'زنده از راهِ اینترنت' : 'زنده') + ' — تازه‌سازی ' + ((data && data.at) || ''));
        } else {
          //  در باز است ولی برنامهٔ کامپیوتر این‌جا چیزی ننوشته ⇒ همان
          //  عکسِ سرورِ حساب، و راستش را بگو.
          wsLive = false;
          cloudPoll(true);
          live(!!data, data ? waitingText() : 'وصل است، ولی برنامهٔ کامپیوتر هنوز چیزی نفرستاده');
        }
        gateReady();
      }
    };
    sock.onclose = function () {
      if (my !== gen) return;
      clearTimeout(openTimer);
      if (!opened) { nextDoor(my); return; }
      wsLive = false;
      cloudPoll(true);
      live(false, data ? waitingText() : 'قطع شد — دوباره وصل می‌شوم');
      schedule();
    };
    sock.onerror = function () { try { sock.close(); } catch (e) { } };
  }

  var rejected = 0;

  /** این در نشد ⇒ درِ بعدی همین حالا؛ همه را که گشتیم ⇒ با مکث از نو. */
  function nextDoor(my) {
    if (my !== gen) return;
    gen++;
    clearTimeout(openTimer);
    try { if (ws) ws.close(); } catch (e) { }
    ws = null;
    var n = Math.max(1, doors().length);
    door++;
    if (door % n !== 0) { clearTimeout(timer); timer = setTimeout(connect, 150); return; }
    //  یک دورِ کامل و هیچ دری باز نشد
    wsLive = false;
    cloudPoll(true);
    if (rejected >= n) {
      live(false, 'رمزِ سرور پذیرفته نشد — کدِ اپِ گوشی را دوباره بزنید');
    } else {
      live(!!data, waitingText());
    }
    //  ⛔ شمارِ ردها مالِ **همین** دور است (۱۴۰۵/۰۷/۱۶): پیش از این یک ردِ دورِ
    //  اول و یکی در دورِ دوم «همهٔ درها رد کردند»ِ دروغ می‌ساخت.
    rejected = 0;
    schedule();
  }

  function schedule() {
    clearTimeout(timer);
    retry = Math.min(retry + 1, 6);
    timer = setTimeout(connect, 2000 * retry);
  }

  var cloudBusy = false, cloudLastAt = 0, cloudNone = false, cloudAt = 0, cloudTimer = 0, cloudGen = 0;

  function cloudText() {
    var when = cloudAt ? new Date(cloudAt).toLocaleString('fa-IR') : '';
    return 'از سرورِ حساب' + (when ? ' · ' + when : '') + ' — شبکهٔ پمپ از این‌جا در دسترس نیست';
  }

  /**
   *  نبضِ آگاهانه: تا وقتی سوکتِ زنده چیزی نمی‌دهد، هر ۶ ثانیه عکسِ سرورِ
   *  حساب پرسیده می‌شود — چون خودِ سرورِ حساب هیچ خبری به این صفحه نمی‌فرستد.
   *  همین که سوکت زنده شد، خاموش (‎cloudPoll(false)‎).
   */
  function cloudPoll(on) {
    clearTimeout(cloudTimer);
    if (!on) return;
    cloudFallback();
    //  ⛔ ۳.۱.۲۶۶: ۶۰ ثانیه بود ⇒ بیرون از شبکهٔ پمپ تا ۷۵ ثانیه دیر؛ کامپیوتر
    //  هر ۵ ثانیه (فقط با تغییر) می‌فرستد، پس ۶ ثانیه هم‌پای همان است.
    cloudTimer = setTimeout(function () { if (!wsLive) cloudPoll(true); }, 6000);
  }

  /**
   * عکسِ سرورِ حساب — فقط با کدِ پمپ، فقط همان پمپ.
   * از هر ۵ ثانیه بیشتر نمی‌پرسد؛ برنامهٔ کامپیوتر خودش هر ۵ ثانیه (فقط با تغییر)
   * به آن‌جا می‌فرستد، پس تندتر پرسیدن چیزی نمی‌آورد.
   */
  function cloudFallback() {
    if (!cfg.code || !window.PumpCloud || cloudBusy) return;
    if (Date.now() - cloudLastAt < 5000) return;
    cloudBusy = true;
    //  ⛔ جوابِ دیررسِ پمپِ قبلی روی پمپِ تازه نمی‌نشیند (۱۴۰۵/۰۷/۱۶): «پمپِ
    //  دیگر» وسطِ این درخواست، عکسِ پمپِ الف را زیرِ کلیدِ پمپِ ب ذخیره می‌کرد.
    var my = ++cloudGen, asked = cfg.code;
    PumpCloud.cloudLive(asked).then(function (r) {
      if (my !== cloudGen || asked !== cfg.code) return;
      cloudLastAt = Date.now();
      if (!r || !r.live) { cloudNone = true; if (!data) live(false, waitingText()); return; }
      cloudNone = false;
      cloudAt = r.updatedAt || 0;
      if (acceptSnapshot(r.live, true) || fromCloud) {
        if (!wsLive) live(true, cloudText());
        gateReady();
      }
    }).catch(function (err) {
      if (my !== cloudGen || asked !== cfg.code) return;
      cloudLastAt = Date.now();
      //  ۴۰۴ یعنی سرورِ حساب هنوز عکسی از این پمپ ندارد — راستش را بگو
      if (err && err.status === 404 && /live/.test(err.code || 'live')) {
        cloudNone = true;
        if (!data && !wsLive) live(false, waitingText());
      }
    }).then(function () { if (my === cloudGen) cloudBusy = false; });
  }

  // ══════════════════════════════════════════════════════════════════════
  //  ورود با گوگل — و «دیگر از کسی آدرس نپرس»
  // ══════════════════════════════════════════════════════════════════════
  //
  //  خواستهٔ صریحِ صاحب ریپو: «چرا ادرس اینترنتی میخان؟ این رو نخان.»
  //
  //  بعد از ورود، ‎/api/pump/me‎ نشانی و رمزِ فقط‌خواندنیِ سرورِ خانگی را
  //  می‌دهد و همان در ‎cfg‎ می‌نشیند — از این‌جا به بعد هیچ‌چیز عوض نشده و
  //  ‎connect()‎ همان دو در را می‌زند.
  //
  //  ⚠️ راهِ کیو‌آر برداشته نشد: پمپی که برنامه‌اش هنوز به‌روز نشده، و
  //  جایی که شبکهٔ پمپ هست ولی اینترنت نیست، فقط همان را دارند.

  function signinMsg(text, bad) {
    var e = $('signinErr'), st = $('signinState');
    if (bad) {
      if (e) { e.textContent = text; e.classList.remove('hidden'); }
      if (st) st.textContent = '';
    } else {
      if (e) e.classList.add('hidden');
      if (st) st.textContent = text || '';
    }
  }

  /** نشانی و رمز را از ابر بردار و وصل شو. */
  function adoptStation(st) {
    if (!st) {
      signinMsg('این حساب هنوز به هیچ پمپی وصل نیست. از صاحبِ پمپ بخواهید '
        + 'شما را اضافه کند، بعد دوباره همین‌جا وارد شوید.', true);
      return false;
    }
    var home = st.home || {};
    if (!home.url) {
      signinMsg('پمپِ «' + (st.name || st.code) + '» پیدا شد، ولی برنامهٔ '
        + 'کامپیوترش هنوز به سرور وصل نشده است. وقتی روشن شد، خودش وصل می‌شود.', true);
      return false;
    }
    var nextStn = String(home.station || st.code || '');
    var moved = nextStn !== cfg.stn;
    switchStation(nextStn);
    cfg.srv = home.url;
    //  رمزِ فقط‌خواندنی، نه رمزِ برنامه — این همان چیزی است که روی کاغذِ
    //  کیو‌آر می‌رفت، فقط این‌بار از راهِ رمزگذاری‌شده
    cfg.tok = home.readKey || '';
    if (moved || st.accessCode !== undefined) cfg.code = st.accessCode || '';
    cfg.name = st.name || cfg.name || '';
    save();
    resetLink();
    chips();
    //  ⛔ پمپ (پوشه) عوض شد در حالی که اپ باز است (۱۴۰۵/۰۷/۱۶): ‎switchStation‎
    //  داده و «باز» را پاک کرده؛ ماندن روی همان صفحه یعنی اپی یخ‌زده روی عکسِ
    //  پمپِ قبلی. برگرد به درِ ورود تا عکسِ پمپِ تازه برسد.
    if (moved && $('appPane') && !$('appPane').classList.contains('hidden')) openApp();
    return true;
  }

  /** پمپِ تازه ⇒ حالِ اتصالِ پمپِ قبلی هیچ اثری نگذارد. */
  function resetLink() {
    door = 0; retry = 0; rejected = 0; wsLive = false;
    cloudNone = false; cloudLastAt = 0; cloudAt = 0;
    cloudGen++; cloudBusy = false;      // درخواستِ ابرِ پمپِ قبلی بی‌اثر، و راه برای پمپِ تازه باز
    gen++;
    clearTimeout(openTimer); clearTimeout(cloudTimer); clearTimeout(timer);
  }

  /** نشانِ «کدام پمپ» روی صفحهٔ قفل و سربرگ — تا کارمند یک لحظه هم شک نکند. */
  function chips() {
    var label = cfg.stn ? cfg.stn : '';
    if (cfg.code && window.PumpCloud) label = PumpCloud.formatCode(cfg.code) + (label ? ' · ' + label : '');
    ['lockChip', 'stChip'].forEach(function (id) {
      var el = $(id);
      if (!el) return;
      el.textContent = label;
      el.classList.toggle('hidden', !label);
    });
    var name = cfg.name || (data && data.station && data.station.name) || '';
    if (name) { $('lockTitle').textContent = name; $('stName').textContent = name; }
  }

  // ══════════════════════════════════════════════════════════════════════
  //  کدِ پمپ — درِ اصلی
  // ══════════════════════════════════════════════════════════════════════
  //
  //  خواستهٔ صریحِ صاحب ریپو: «هر کسی که برنامه را نصب می‌کند باید آن کد را
  //  بزند تا بتواند بیاید توی حساب‌ها… با پمپ‌های دیگر قاطی نشود.»
  //
  //  کد ⇒ ‎POST /api/pump/public/join‎ ⇒ نشانی و رمزِ خواندنِ همان پمپ ⇒
  //  همان دو درِ سرورِ خانگی. اگر سرورِ خانگی از این‌جا در دسترس نبود،
  //  عکسِ ابریِ همان پمپ (‎cloudFallback‎).

  function codeMsg(text, bad) {
    var e = $('codeErr'), st = $('codeState');
    if (bad) {
      if (e) { e.textContent = text; e.classList.remove('hidden'); }
      if (st) st.textContent = '';
    } else {
      if (e) e.classList.add('hidden');
      if (st) st.innerHTML = text ? '<span class="spin"></span>' + esc(text) : '';
    }
  }

  var joining = false;

  function joinWithCode(raw) {
    if (joining || !window.PumpCloud) return;
    var code = PumpCloud.normalizeCode(raw);
    if (code.length !== 8) { codeMsg('کدِ اپِ گوشی هشت رقم است — مثلِ 4829-1736.', true); return; }
    joining = true;
    $('btnJoin').disabled = true;
    codeMsg('در حالِ پیدا کردنِ پمپ…');
    PumpCloud.joinWithCode(code)
      .then(function (st) {
        if (!st) { codeMsg('این کد به هیچ پمپی نمی‌رسد.', true); return; }
        //  پمپ پیدا شد ولی برنامهٔ کامپیوترش هنوز نشانی نداده ⇒ اگر عکسِ
        //  ابری دارد، باز هم می‌شود دید؛ وگرنه صریح بگو.
        if (!st.home || !st.home.url) {
          if (!st.cloudLiveAt) {
            codeMsg('پمپِ «' + (st.name || st.code) + '» پیدا شد، ولی برنامهٔ کامپیوترش هنوز به سرور وصل نشده. '
              + 'وقتی روشن شد، دوباره همین کد را بزنید.', true);
            return;
          }
          st.home = { url: '', readKey: '', station: st.code };
          switchStation(st.code);
          cfg.srv = ''; cfg.tok = ''; cfg.code = st.accessCode || code; cfg.name = st.name || '';
          save();
          $('inCode').value = '';
          codeMsg('');
          chips();
          syncBackground();
          openApp();
          resetLink();
          connect();
          return;
        }
        adoptStation(st);
        codeMsg('');
        $('inCode').value = '';
        syncBackground();
        openApp();
        connect();
      })
      .catch(function (err) {
        var why = err && err.status === 404 ? 'این کد به هیچ پمپی نمی‌رسد. کد را از صاحبِ پمپ بگیرید.'
          : err && err.status === 429 ? 'چند بار پشتِ سرِ هم اشتباه شد؛ چند دقیقه بعد دوباره.'
          : err && err.status ? (err.message || 'خطای سرور')
          : 'به سرور نرسیدیم — اینترنت را بررسی کنید.';
        codeMsg(why, true);
      })
      .then(function () { joining = false; $('btnJoin').disabled = false; });
  }

  /** نشانیِ تازه‌تر با همان کد — آی‌پیِ خانگی با هر بار روشن شدنِ مودم عوض می‌شود. */
  function resumeCode() {
    if (!cfg.code || !window.PumpCloud) return Promise.resolve(false);
    var generation = stationGeneration, code = cfg.code;
    function current() { return generation === stationGeneration && code === cfg.code; }
    return PumpCloud.joinWithCode(code).then(function (st) {
      if (!current()) return false;
      if (!st || !st.home || !st.home.url) return false;
      var moved = st.home.url !== cfg.srv || (st.home.readKey || '') !== cfg.tok
        || (st.home.station || st.code) !== cfg.stn;
      if (!moved) { cfg.name = st.name || cfg.name; save(); chips(); return false; }
      adoptStation(st);
      syncBackground();
      return true;
    }).catch(function (err) {
      //  ۴۰۴ یعنی کد عوض شده (صاحبِ پمپ «عوض کردن» را زده): این گوشی دیگر
      //  راه ندارد — برگرد به صفحهٔ کد و هر چه از این پمپ مانده پاک کن.
      if (current() && err && err.status === 404) { forgetAll('کدِ این پمپ عوض شده است. کدِ تازه را از صاحبِ پمپ بگیرید.'); }
      return false;
    });
  }

  /** خروج از پمپ: همه‌چیزِ همین پمپ از گوشی پاک می‌شود. */
  function forgetAll(note) {
    //  شورا چ۴: «خروج از این پمپ» یعنی از «پمپ‌هایم» هم بیرون
    if (cfg.stn || cfg.code) savePumps(pumpListDrop(pumpListDrop(loadPumps(), cfg.stn), cfg.code));
    try { if (ws) ws.close(); } catch (e) { }
    resetLink();
    if (window.PumpCloud) PumpCloud.signOut();
    switchStation('');
    cfg.srv = ''; cfg.tok = ''; cfg.code = ''; cfg.name = ''; cfg.stn = '';
    save();
    //  پاک‌سازیِ کلیدهای جامانده از نسخه‌هایی که هنوز کدِ پیش‌فرض داشتند
    try { localStorage.removeItem(KEY + '.snap.pump1'); localStorage.removeItem(KEY + '.told.pump1'); } catch (e) { }
    syncBackground();
    $('inCode').value = '';
    show('codePane');
    if (note) codeMsg(note, true);
  }

  /** نشستی که از قبل هست — بی آنکه دوباره از گوگل چیزی خواسته شود. */
  function resumeCloud() {
    if (!window.PumpCloud || !PumpCloud.signedIn()) return Promise.resolve(false);
    //  نشستِ جامانده از نسخه‌های پیشین: یک بار نشانیِ تازه، بعد پاک
    return PumpCloud.myStation().then(function (st) {
      PumpCloud.dropSession();
      return adoptStation(st);
    }).catch(function (err) {
      //  ۴۰۱ یعنی نشست واقعاً رفته؛ هر چیز دیگری (نبودِ اینترنت) نباید
      //  کارمند را از کارِ آفلاین بیندازد — عکسِ ذخیره‌شده هنوز هست.
      if (err && err.status === 401) PumpCloud.signOut();
      return false;
    });
  }

  /** جوابِ گوگل ⇒ حساب ⇒ پمپ ⇒ وصل. */
  function onGoogle(resp) {
    if (!resp || !resp.credential) return;
    signinMsg('در حالِ ورود…');
    PumpCloud.signInWithGoogle(resp.credential)
      .then(function () { return PumpCloud.myStation(); })
      .then(function (st) {
        PumpCloud.dropSession();      // ⛔ گوشی نشستِ حساب نگه نمی‌دارد

        if (!adoptStation(st)) return;
        syncBackground();
        openApp();
        connect();
      })
      .catch(function (err) {
        PumpCloud.dropSession();      // شکستِ پس از ورود هم نشستی جا نگذارد
        signinMsg(err && err.message ? err.message : 'ورود نشد', true);
      });
  }

  /**
   * ورود با ایمیل و رمز — همان حسابی که در برنامهٔ کامپیوتر ساخته شده.
   *
   * ⛔ راهِ گوگل برداشته نشد؛ این کنارش نشست. دو دلیل، هر دو سنجیده:
   * ‎googleClientId‎ روی سرور می‌تواند خالی باشد (پیش‌فرضش همین است) و آن
   * وقت صاحبِ پمپ هیچ دری نداشت؛ و حسابی که با ایمیل و رمز ساخته شده
   * اصلاً گوگلی نیست، پس همان آدم روی گوشی‌اش وارد نمی‌شد.
   */
  function signInWithPassword() {
    var email = ($('inEmail') && $('inEmail').value || '').trim();
    var pass = ($('inPw') && $('inPw').value) || '';
    if (!email || email.indexOf('@') < 0) { signinMsg('ایمیل را درست بنویسید.', true); return; }
    if (!pass) { signinMsg('رمز را بنویسید.', true); return; }

    signinMsg('در حالِ ورود…');
    PumpCloud.signInWithPassword(email, pass)
      .then(function () { return PumpCloud.myStation(); })
      .then(function (st) {
        PumpCloud.dropSession();      // ⛔ گوشی نشستِ حساب نگه نمی‌دارد
        //  ⚠️ رمز در حافظهٔ صفحه هم نمی‌ماند
        if ($('inPw')) $('inPw').value = '';
        if (!adoptStation(st)) return;
        syncBackground();
        openApp();
        connect();
      })
      .catch(function (err) {
        PumpCloud.dropSession();      // شکستِ پس از ورود هم نشستی جا نگذارد
        signinMsg(err && err.message ? err.message : 'ورود نشد', true);
      });
  }

  /** «رمزم را فراموش کرده‌ام» ⇒ کد به ایمیل، و کادرِ رمزِ تازه باز می‌شود. */
  function forgotPassword() {
    var email = ($('inEmail') && $('inEmail').value || '').trim();
    if (!email || email.indexOf('@') < 0) { signinMsg('اول ایمیلتان را بنویسید.', true); return; }
    signinMsg('در حالِ فرستادنِ کد…');
    PumpCloud.forgotPassword(email).then(function () {
      //  ⚠️ پیام نمی‌گوید این ایمیل حساب دارد یا نه — خودِ سرور هم برای
      //  موجود و ناموجود یک جواب می‌دهد.
      signinMsg('اگر این ایمیل حسابی داشته باشد، کد برایش رفت.');
      if ($('resetBox')) $('resetBox').classList.remove('hidden');
    }).catch(function (err) {
      signinMsg(err && err.message ? err.message : 'نشد', true);
    });
  }

  /** کدِ ایمیل + رمزِ تازه ⇒ نشست. */
  function resetPassword() {
    var email = ($('inEmail') && $('inEmail').value || '').trim();
    var code = ($('inResetCode') && $('inResetCode').value || '').replace(/[^0-9]/g, '');
    var pass = ($('inNewPass') && $('inNewPass').value) || '';
    if (code.length !== 6) { signinMsg('کد شش رقم است.', true); return; }
    if (pass.length < 8) { signinMsg('رمزِ تازه دستِ‌کم هشت نویسه باشد.', true); return; }

    signinMsg('در حالِ ثبتِ رمزِ تازه…');
    PumpCloud.resetPassword(email, code, pass).then(function (s) {
      if ($('inNewPass')) $('inNewPass').value = '';
      if ($('resetBox')) $('resetBox').classList.add('hidden');
      //  سرور ممکن است نشست ندهد و فقط رمز را عوض کند — آن وقت کاربر
      //  همان‌جا با رمزِ تازه وارد می‌شود.
      if (!s) { signinMsg('رمز عوض شد. حالا با رمزِ تازه وارد شوید.'); return; }
      return PumpCloud.myStation().then(function (st) {
        PumpCloud.dropSession();      // ⛔ گوشی نشستِ حساب نگه نمی‌دارد
        if (!adoptStation(st)) return;
        syncBackground();
        openApp();
        connect();
      });
    }).catch(function (err) {
      signinMsg(err && err.message ? err.message : 'نشد', true);
    });
  }

  /** دکمهٔ گوگل را می‌سازد. شناسهٔ برنامه از خودِ سرور می‌آید، نه از کد. */
  function setupGoogle() {
    var box = $('gBtn');
    if (!box || !window.PumpCloud) return;
    PumpCloud.call('GET', '/api/config').then(function (cfgOut) {
      var id = cfgOut && cfgOut.googleClientId;
      if (!id) {
        signinMsg('ورود با گوگل روی این سرور تنظیم نشده است. '
          + 'فعلاً از راهِ کیو‌آر وصل شوید.', true);
        return;
      }
      //  اسکریپتِ گوگل ‎async‎ است و ممکن است هنوز نیامده باشد
      var tries = 0;
      (function waitForGsi() {
        if (window.google && google.accounts && google.accounts.id) {
          google.accounts.id.initialize({ client_id: id, callback: onGoogle });
          google.accounts.id.renderButton(box, {
            theme: 'filled_blue', size: 'large', shape: 'pill',
            text: 'signin_with', locale: 'fa'
          });
          signinMsg('');
          return;
        }
        if (++tries > 40) {
          signinMsg('دکمهٔ گوگل بالا نیامد — شاید اینترنت نیست. '
            + 'از راهِ کیو‌آر وصل شوید.', true);
          return;
        }
        setTimeout(waitForGsi, 250);
      })();
    }).catch(function () {
      signinMsg('به سرور نرسیدیم. اگر اینترنت ندارید، از راهِ کیو‌آر وصل شوید.', true);
    });
  }

  // ── قفل ────────────────────────────────────────────────────────────────

  /*
   *  ══ «کارمندان آزاد، حساب‌ها با رمزِ برنامه» (۱۴۰۵/۰۷/۱۶) ═══════════════
   *
   *  خواستهٔ صریحِ صاحب ریپو: «بخشِ کارمندان آزاد، و بخشِ حساب‌هاش رمزِ
   *  برنامه رو بخواد — همونی که میرزا گذاشته.»
   *
   *  ⛔ کدِ هشت‌رقمی یک بار زده می‌شود و گوشی مستقیم باز می‌شود — هیچ رمزی
   *  پیش از «⛽ کارمندان» پرسیده نمی‌شود.
   *  ⛔ «📒 حساب‌ها» رمزِ برنامهٔ کامپیوتر را می‌خواهد (هشِ ‎data.gate‎)، و
   *  رمزِ درست **یک بار در هر گوشی** به یاد می‌ماند (‎stnKey('ok')‎ = همان
   *  هشِ منتشرشده، نه خودِ رمز). صاحبِ پمپ که رمز را عوض کند، هش عوض می‌شود
   *  و همهٔ گوشی‌ها یک بار دیگر می‌پرسند. 🔒 همان یاد را پاک می‌کند.
   *  ⛔ تا «حساب‌ها» باز نشده، هیچ عددی از آن بخش حتی در صفحهٔ پنهان هم
   *  نوشته نمی‌شود (‎render‎)، و ربات در درِ کارمندان فقط قرض‌داران و مخزن
   *  را می‌بیند (‎staffView‎).
   *
   *  ⛔ پس گرفته شد (۱۴۰۵/۰۷/۱۶، صاحب ریپو: «بخشِ حساب هم قفلِ برنامهٔ
   *  کامپیوتر رو بخواد که نمی‌خواد»): رمز دیگر در گوشی به یاد نمی‌ماند —
   *  **هر بار که اپ باز می‌شود** یک بار پرسیده می‌شود (‎ownerPassed‎ فقط در
   *  حافظه). و ⛔ بی رمز «حساب‌ها» **باز نمی‌شود**: برنامهٔ کامپیوتری که رمز
   *  نگذاشته هیچ کلیدی ندارد، پس گوشی می‌گوید رمز را کجا بگذارند.
   *  ⚠️ «⛽ کارمندان» همچنان بی هیچ رمزی باز است.
   */
  var pendingOwner = false;
  var ownerPassed = '';   // هشِ رمزی که در همین اجرا درست زده شد — نه روی دیسک
  //  عکسِ رمزشده: کلیدِ همین اجرا (فقط در حافظه) و آن‌چه با آن باز شد
  var ownerKey = null, ownerOpen = null;

  function dropOwner() { clearReports(); ownerPassed = ''; ownerKey = null; ownerOpen = null; }

  /** بخشِ مالیِ بازشده را روی عکسِ تازه بنشان — فقط در حافظه، نه روی دیسک. */
  function attachOwner(d) {
    if (!d || !isSealed(d) || !ownerOpen || ownerPassed !== d.gate) return;
    d.sections = ownerOpen.sections || {};
    d.banner = ownerOpen.banner || [];
  }

  /** عکسِ تازهٔ رمزشده با همان کلید دوباره باز می‌شود؛ نشد ⇒ «حساب‌ها» قفل. */
  async function refreshSeal() {
    var d = data;
    if (!isSealed(d) || !ownerKey || ownerPassed !== d.gate) return;
    var o = await openSeal(ownerKey, d.seal);
    if (d !== data) return;
    if (!o) { dropOwner(); render(); return; }
    ownerOpen = o;
    attachOwner(d);
    render();
  }

  /** درِ «حساب‌ها» باز است؟ فقط با رمزِ درستِ همین اجرا. */
  function ownerOk() {
    if (isSealed(data)) return !!ownerKey && !!ownerOpen && ownerPassed === data.gate;
    return !!data && !!data.gate && ownerPassed === data.gate;
  }

  function gateReady() {
    var b = $('btnUnlock');
    if (b) b.disabled = !(data && data.gate);
    if (data && data.station && data.station.name) {
      cfg.name = data.station.name;
      $('stName').textContent = data.station.name;
    }
    chips();
    lockButton();
    var st = $('lockState');
    // Typing does not need a connection. Only verification requires a gate.
    if (st) st.textContent = !data ? 'در انتظار اطلاعات پمپ… می‌توانید رمز را بنویسید.'
      : data.gate ? '' : 'رمز مدیر به گوشی نرسیده است. در تنظیمات برنامهٔ کامپیوتر، «رمزها و کد» را بررسی کنید.';
    if (!pendingOwner || !$('lockPane') || $('lockPane').classList.contains('hidden')) return;
    if (ownerOk()) enterOwner();
  }

  /** 🔒 فقط وقتی معنا دارد که رمز هست و همین حالا در «حساب‌ها» هستیم. */
  function lockButton() {
    var lb = $('btnLock');
    if (lb) lb.classList.toggle('hidden', mode !== 'owner');
  }

  /** اپ باز می‌شود — بی هیچ پرسشی؛ فقط درِ «حساب‌ها» پرسش دارد. */
  function openApp() {
    unlocked = true;
    pendingOwner = false;
    $('inPass').value = '';
    show('appPane');
    loadMode();
    setMode(mode);          // بی در ⇒ خانه؛ با در ⇒ همان در (حساب‌ها ⇒ شاید رمز)
    try { if (window.PumpAndroid && PumpAndroid.boot) PumpAndroid.boot('render'); } catch (e) { }
  }

  /** زدنِ «📒 حساب‌ها» بی رمزِ به‌یادمانده ⇒ صفحهٔ رمز. */
  function askOwner() {
    pendingOwner = true;
    $('lockErr').classList.add('hidden');
    show('lockPane');
    gateReady();
    try { $('inPass').focus(); } catch (e) { }
  }

  function enterOwner() {
    pendingOwner = false;
    $('inPass').value = '';
    show('appPane');
    setMode('owner');
  }

  /** پنجرهٔ تایید — ‎window.confirm‎ در وب‌ویوی اندروید همیشه دیده نمی‌شود. */
  function askSure(title, text, okLabel) {
    return new Promise(function (resolve) {
      var d = $('dlg');
      if (!d) { resolve(window.confirm(title + '\n' + text)); return; }
      $('dlgTitle').textContent = title;
      $('dlgText').textContent = text;
      $('dlgOk').textContent = okLabel || 'بله';
      d.classList.remove('hidden');
      function done(v) {
        d.classList.add('hidden');
        $('dlgOk').onclick = $('dlgNo').onclick = d.onclick = null;
        resolve(v);
      }
      $('dlgOk').onclick = function () { done(true); };
      $('dlgNo').onclick = function () { done(false); };
      d.onclick = function (e) { if (e.target === d) done(false); };
    });
  }

  function askLeave() {
    var nm = (data && data.station && data.station.name) || cfg.name || 'این پمپ';
    askSure('خروج از «' + nm + '»؟',
      'کدِ اپِ گوشی و هر چه از این پمپ در این گوشی مانده پاک می‌شود. برای برگشتن باید کدِ اپِ گوشی را دوباره بزنید. '
      + 'هیچ چیزی از دفترِ پمپ پاک نمی‌شود.', 'بله، خارج شو')
      .then(function (yes) { if (yes) forgetAll(''); });
  }

  function show(which) {
    $('stationMenu').open = false;
    ['codePane', 'signinPane', 'setupPane', 'lockPane', 'appPane', 'pumpsPane'].forEach(function (id) {
      $(id).classList.toggle('hidden', id !== which);
    });
    $('nav').classList.toggle('hidden', which !== 'appPane' || !mode);
    if (which === 'codePane') pumpsButtons();
    if (which !== 'appPane' && preview) closeImage();
  }

  // ══════════════════════════════════════════════════════════════════════
  //  شورا، چ۴ — «پمپ‌هایم»
  // ══════════════════════════════════════════════════════════════════════
  //
  //  ⛔ عکسِ هر پمپ فقط در حافظهٔ همین صفحه (‎pumpsSnap‎) و با کدِ **خودِ
  //  همان پمپ** خوانده می‌شود؛ هیچ‌چیزش روی دیسک نمی‌نشیند و با رفتن از صفحه
  //  دور ریخته می‌شود. ⛔ رمزِ هر پمپ جدا و فقط در همین اجرا (‎pumpsOwned‎).
  var pumpsSnap = {}, pumpsOwned = {}, pumpsGen = 0;

  function pumpsButtons() {
    var n = loadPumps().length;
    var b = $('btnPumps');
    if (b) { b.classList.toggle('hidden', n < 2); b.querySelector('b').textContent = 'همهٔ پمپ‌هایم (' + fmt(n) + ')'; }
    var back = $('btnCodePumps');
    if (back) back.classList.toggle('hidden', n < 1);
  }

  /** ➕ پمپِ دیگر — پمپِ امروز در فهرست می‌ماند. */
  function addPump() {
    show('codePane');
    codeMsg('«کدِ اپِ گوشی»ِ پمپِ دیگر را بزنید — «' + (cfg.name || cfg.stn || '') + '» در «پمپ‌هایم» می‌ماند.');
  }

  function pumpCard(p, sum, err) {
    var key = String(p.stn || p.code);
    var h = '<div class="card pump-card" data-key="' + esc(key) + '">'
      + '<div class="row" style="justify-content:space-between"><h2>' + esc((sum && sum.name) || p.name || p.stn || '') + '</h2>'
      + '<span class="chip">' + esc(window.PumpCloud ? PumpCloud.formatCode(p.code) : p.code) + '</span></div>';
    if (err) h += '<div class="sub err">' + esc(err) + '</div>';
    else if (!sum) h += '<div class="sub"><span class="spin"></span>در حالِ خواندن…</div>';
    else {
      h += '<div class="sub">آخرین عکس: ' + esc(sum.at || '—') + '</div><div class="figs">';
      [['petrol', 'پطرول'], ['diesel', 'دیزل']].forEach(function (f) {
        var x = sum.tank[f[0]];
        h += '<div class="fig' + (x.low ? ' bad' : x.near ? ' warn' : '') + '"><div class="l">' + icon('paneTank') + ' ' + f[1] + ' (لیتر)</div><div class="v">' + volume(x.show) + '</div><div class="sub">' + x.label + '</div></div>';
      });
      h += '</div><div class="sub pump-counts" style="margin-top:6px">قرض‌داران: ⛔ ' + fmt(sum.counts.out) + ' تمام‌شده · ⚠️ '
        + fmt(sum.counts.low) + ' کم مانده · ✅ ' + fmt(sum.counts.ok) + ' دارد</div>';
      if (sum.banner) {
        h += '<div style="height:8px"></div><div class="banner pump-banner">' + sum.banner.map(function (b) {
          return '<div class="bn ' + esc(b[2]) + '"><div class="l">' + esc(b[0]) + '</div><div class="v">' + esc(b[1]) + '</div></div>';
        }).join('') + '</div>';
      } else if (sum.hasGate) {
        h += '<div style="height:8px"></div><div class="row pump-pass"><input type="password" placeholder="رمزِ برنامهٔ کامپیوترِ همین پمپ" autocomplete="off">'
          + '<button data-act="pass">🔓 عددهای حساب‌ها</button></div><div class="sub err hidden pump-err"></div>';
      }
    }
    h += '<div style="height:8px"></div><button class="p" data-act="open">باز کردنِ همین پمپ</button></div>';
    return h;
  }

  function renderPumps() {
    var list = loadPumps();
    $('pumpsList').innerHTML = list.length
      ? list.map(function (p) {
          var k = String(p.stn || p.code), got = pumpsSnap[k];
          return pumpCard(p, got && got.live ? pumpSummary(got.live, pumpsOwned[k]) : null, got && got.err);
        }).join('')
      : '<div class="card"><div class="sub">هنوز پمپی در این گوشی نیست.</div></div>';
  }

  function openPumps() {
    pumpsSnap = {};
    var my = ++pumpsGen;
    show('pumpsPane');
    renderPumps();
    loadPumps().forEach(function (p) {
      var k = String(p.stn || p.code);
      if (!window.PumpCloud) { pumpsSnap[k] = { err: 'به سرور نرسیدیم.' }; return; }
      PumpCloud.cloudLive(p.code).then(function (r) {
        if (my !== pumpsGen) return;              // ⛔ جوابِ دیررسِ دورِ قبل
        pumpsSnap[k] = r && r.live ? { live: r.live } : { err: 'این پمپ هنوز عکسی به سرور نفرستاده.' };
        renderPumps();
      }).catch(function (err) {
        if (my !== pumpsGen) return;
        pumpsSnap[k] = { err: err && err.status === 404 ? 'این پمپ هنوز عکسی به سرور نفرستاده (یا کدش عوض شده).'
                                                      : 'به سرور نرسیدیم — اینترنت را بررسی کنید.' };
        renderPumps();
      });
    });
  }

  function closePumps() {
    pumpsGen++; pumpsSnap = {};                  // ⛔ هیچ عددی پس از بستن نمی‌ماند
    if (cfg.stn) openApp(); else show('codePane');
  }

  async function pumpPass(card) {
    var k = card.getAttribute('data-key'), got = pumpsSnap[k];
    var inp = card.querySelector('input'), er = card.querySelector('.pump-err');
    if (!got || !got.live || !got.live.gate || !inp) return;
    var ok = false;
    var opened = null;
    try {
      if (isSealed(got.live)) {
        opened = await openSeal(await ownerSealKey(inp.value, got.live.gate), got.live.seal);
        ok = !!opened;
      } else ok = await verifyPassword(inp.value, got.live.gate);
    } catch (e) { ok = false; }
    if (!ok) { if (er) { er.textContent = 'رمز درست نیست.'; er.classList.remove('hidden'); } return; }
    //  فقط همین پمپ، فقط همین اجرا — و از عکسِ رمزشده فقط چهار عددِ نوار
    pumpsOwned[k] = opened ? { gate: got.live.gate, banner: opened.banner || [] } : got.live.gate;
    renderPumps();
  }

  async function unlock() {
    var pass = $('inPass').value;
    var err = $('lockErr');
    err.classList.add('hidden');
    if (!data || !data.gate || $('btnUnlock').disabled) return;
    $('btnUnlock').disabled = true;
    try {
      var d = data, ok = false, key = null, opened = null;
      if (isSealed(d)) {
        key = await ownerSealKey(pass, d.gate);
        opened = await openSeal(key, d.seal);
        ok = !!opened;
      } else ok = await verifyPassword(pass, d.gate);
      if (!ok) {
        err.textContent = 'رمز درست نیست.';
        err.classList.remove('hidden');
        return;
      }
      ownerPassed = d.gate;
      ownerKey = key; ownerOpen = opened;
      attachOwner(d);
      enterOwner();
    } catch (e) {
      err.textContent = 'رمز سنجیده نشد: ' + e;
      err.classList.remove('hidden');
    } finally { $('btnUnlock').disabled = false; }
  }

  // ══════════════════════════════════════════════════════════════════════
  //  نمایش
  // ══════════════════════════════════════════════════════════════════════

  function tableHtml(head, rows) {
    if (!rows || !rows.length) return '<div class="sub">ردیفی نیست.</div>';
    //  ‎data-l‎ = نامِ ستون: روی گوشی هر ردیف یک کارت می‌شود و هر خانه نامِ
    //  ستونش را کنارش دارد، پس هیچ ستونی از صفحه بیرون نمی‌زند (فقط ظاهر).
    var h = '<div class="scroll cards"><table><thead><tr><th>#</th>';
    for (var c = 0; c < head.length; c++) h += '<th>' + esc(head[c]) + '</th>';
    h += '</tr></thead><tbody>';
    for (var r = 0; r < rows.length; r++) {
      h += '<tr><td class="rn" data-l="ردیف">' + (r + 1) + '</td>';
      for (var k = 0; k < head.length; k++) {
        var cell = (rows[r] || [])[k];
        var empty = cell === undefined || cell === null || String(cell).trim() === '';
        h += '<td data-l="' + esc(head[k]) + '"' + (k === 0 ? ' class="t0"' : empty ? ' class="e"' : '') + '>' + esc(cell) + '</td>';
      }
      h += '</tr>';
    }
    return h + '</tbody></table></div>';
  }

  /** سه عددِ الباقی (پول · پطرول · دیزل) — همان عددهای عکس، بی هیچ حسابی. */
  function balMini(b) {
    b = b || {};
    return [['پول', b.money, 'افغانی'], ['پطرول', b.petrol, 'لیتر'], ['دیزل', b.diesel, 'لیتر']].map(function (x) {
      return '<div class="mini"><div class="l">' + x[0] + ' (' + x[2] + ')</div><div class="v">' + fmt(x[1]) + '</div></div>';
    }).join('');
  }

  /**
   * سربرگِ یک شخص: حرفِ اول، نام، تلفن.
   * ⛔ شخصی که حساب دارد حالِ «جمع» نمی‌گیرد — هر حسابِ زیرش حالِ خودش را دارد
   * (صاحب ریپو: «حسابِ فرعی حسابِ جداگانه است»). فقط برنامهٔ کهنه که حساب
   * نمی‌فرستد، حالِ خودِ شخص را می‌بیند.
   */
  function whoHtml(p, title, withAccounts, a) {
    var s = withAccounts ? null : personState(p);
    var sub = a && isSub(a);
    var h = '<div class="pwho ' + (s ? 's-' + s.stand : 's-zero') + '"><div class="av">' + esc(String(title || '؟').charAt(0)) + '</div>' +
      '<div class="grow"><div class="nm">' + esc(title) + '</div>' +
      (sub ? '<div class="sub psub">فرعیِ ' + esc(p.name) + '</div>' : '') +
      (p.phone ? '<div class="sub">📞 <span class="num">' + esc(p.phone) + '</span></div>' : '') + '</div></div>';
    if (withAccounts) return h;
    return h + standHtml(s, '') +
      '<div class="three" style="display:grid;grid-template-columns:repeat(3,1fr);gap:6px">' + balMini(p.bal) + '</div>';
  }

  /** نوارِ درشتِ حال: «🔴 قرضدار» / «🛢️ تیل دارد» / «⚪ صاف» + هر خط با واحدش. */
  function standHtml(s, unitChip) {
    //  ⛔ همان نوشتهٔ کارتِ فهرست (‎entryCard‎) — حالِ فهرست و صفحه یکی است
    var h = '<div class="stand s-' + s.stand + '"><span class="si">' + s.icon + '</span><b>' + s.word + '</b>' +
      (s.stand === 'zero' && (s.empty || !s.lines.length) ? '<small> — هنوز چیزی ثبت نشده</small>' : '') + unitChip + '</div>';
    if (s.lines.length) h += '<div class="slines">' + s.lines.map(function (l) {
      return '<div class="sl s-' + l.stand + '">' + esc(lineText(l)) + '</div>';
    }).join('') + '</div>';
    if (s.warn) h += '<div class="swarn">' + s.warn + '</div>';
    return h;
  }

  function unitChip(unit) {
    return unit ? '<span class="unit ' + unit + '">' + icon(unit === 'money' ? 'wallet' : 'paneTank') + ' ' + BOOK_WORD[unit] + '</span>' : '';
  }

  function blockHtml(b, actions) {
    if (b.who) {
      var acc = (b.person && b.person.accounts) || [];
      var fa = b.focus != null && b.focus >= 0 && b.focus < acc.length ? acc[b.focus] : null;
      //  ⛔ کارتی که زده شد = همان یک حساب؛ سربرگ نامِ همان حساب است
      var w = '<div class="card ans">' + (fa ? '' : whoHtml(b.who, b.title, !!acc.length, null));
      if (b.person) w += personAccountsHtml(b.person, b.staff, b.focus);
      if (b.note) w += '<div class="sub">' + esc(b.note) + '</div>';
      return w + '</div>';
    }
    var h = '<div class="card ans"><h2>' + esc(b.title) + '</h2>';
    for (var i = 0; i < (b.kv || []).length; i++)
      h += '<div class="kv"><span class="sub">' + esc(b.kv[i][0]) + '</span><b>' + esc(b.kv[i][1]) + '</b></div>';
    if (b.person) h += personAccountsHtml(b.person);
    if (b.table) h += tableHtml(b.table.head, b.table.rows);
    if (b.note) h += '<div class="sub">' + esc(b.note) + '</div>';
    return h + (typeof actions === 'string' ? actions : '') + '</div>';
  }

  /**
   * حساب‌های یک شخص.
   *
   * ⚠️ اگر دفترِ پمپ آن‌قدر بزرگ باشد که ردیف‌ها به گوشی نیامده باشند
   * (‎detail === false‎)، به‌جای یک جدولِ خالی صریح گفته می‌شود چرا — وگرنه
   * کارمند خیال می‌کند حساب خالی است.
   */
  function personAccountsHtml(p, staff, focus) {
    var h = '', detail = !data || data.detail !== false, acc = p.accounts || [];
    acc.forEach(function (a, i) { a.__pid = p.id; a.__i = i; a.__pn = p.name; a.__ph = p.phone || ''; });
    //  ⛔ کارتی که زده شد فقط همان یک حساب را باز می‌کند — حسابِ فرعی حسابِ جداست
    //  (صاحب ریپو ۱۴۰۵/۰۷/۲۰: «چرا دو حسابِ متفاوت توی یک حساب هستند؟»).
    var f = focus != null && focus >= 0 && focus < acc.length ? focus : -1;
    if (f >= 0) return acctCard(acc[f], staff, detail, true);
    acc.forEach(function (a) { h += acctCard(a, staff, detail, false); });
    return h;
  }

  /** «٪۵» از نامِ «پطرول (٪5)» — فیصدی داخلِ برچسب، همان سربرگِ برنامه. */
  function pctOf(name) {
    var m = /\(٪?([^)]*)\)/.exec(String(name || ''));
    return m ? m[1] : '';
  }

  /**
   * ══ کارتِ هر حساب — همان سربرگِ صفحهٔ حسابِ برنامهٔ کامپیوتر ══════════════
   *
   * خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۶): «هر قرض باید دقیق حسابش معلوم شه، نه این‌که
   * همهٔ صفحه را آن قرض‌دار گرفته باشد؛ مثلِ بخشِ قرض که هر حساب هدرِ مربعی
   * دارد… رنگِ کادر و کادرِ واحدها هم همان مدل.»
   *
   * هر تیل یک ردیف: کادرِ مربعیِ رنگی (⛽ پطرول سبز · 🟤 دیزل نارنجی) و چهار
   * کادر — فیصدی ما (آبی) · رسید (سبز) · برد (نارنجی) · الباقی (رنگِ حال).
   * ⛔ هیچ عددی این‌جا ساخته نمی‌شود: ‎a.fuels‎ همان ‎AcctSnapshots‎ی برنامه است.
   * ⛔ درِ کارمندان (‎staff‎) فیصدیِ پمپ و جدولِ ردیف‌ها را نمی‌بیند.
   * جدولِ ردیف‌ها پشتِ یک دکمه است تا یک حساب کلِ صفحه را نگیرد.
   */
  /**
   * ══ دو دفترِ هر حساب — «واحد تیل» و «واحد پول» ══════════════════════════
   *
   * صاحب ریپو (۱۴۰۵/۰۷/۱۶، با عکس): «نمی‌شود واحدِ تیل یا پول را عوض کرد و
   * سربرگ‌های هر دو داخلِ هم‌اند.» هر حساب در برنامهٔ کامپیوتر دو دفترِ کاملاً
   * جدا دارد و گوشی فقط دفترِ فعال را می‌گرفت. حالا ‎a.books‎ هر دو را دارد و
   * گوشی (از ۱۴۰۵/۰۷/۲۰) یکی را نشان می‌دهد — همانی که داده دارد (‎shownBooks‎)،
   * بی دکمهٔ عوض کردن. سربرگ، جدول و PDF همه از همان یک دفتر.
   * ⛔ هیچ عددی این‌جا ساخته نمی‌شود.
   */
  //  ⛔ از ۱۴۰۵/۰۷/۲۰ دکمه‌های «واحد تیل / واحد پول» نیست: یک حساب = یک واحد،
  //  برگزیده از روی داده (‎shownBooks‎). اگر هر دو دفتر چیز دارند، دومی بلوکِ جدا با نامِ خودش.
  function acctCard(a, staff, detail, solo) {
    var st = esc(a.st || 'none');
    var key = a.__pid + '|' + a.__i;
    var sv = acctState(a);
    //  ⛔ صفحهٔ حساب = همان سرِ کارتِ فهرست + همان چهار کادرِ صفحهٔ حسابِ برنامهٔ کامپیوتر؛ هیچ چیزِ دیگر
    var h = '<div class="acard ' + st + ' s-' + sv.stand + (solo ? ' solo1' : '') + '" data-acct="' + esc(key) + '" data-staff="' + (staff ? 1 : 0) + '">' +
      '<div class="ahd">' + acctHead(acctName({ name: a.__pn }, a), isSub(a) ? a.__pn : '', sv, a.st, 'div') +
      (solo && a.__ph ? '<div class="psub">📞 <span class="num">' + esc(a.__ph) + '</span></div>' : '') + '</div>' +
      numsHtml(sv, 'div');
    sv.blocks.forEach(function (bl, k) {
      h += bookBlock(a, bl, k, staff, detail, sv.blocks.length > 1);
    });
    return h + '</div>';
  }

  /** یک دفترِ یک حساب: «حساب به لیتر/پول»، هر تیل با چهار کادر، چاپ و ردیف‌ها. */
  function bookBlock(a, bl, k, staff, detail, two) {
    var bk = bl.book, money = bk.money;
    //  نامِ دفتر فقط وقتی هر دو دفتر چیز دارند (نادر) — همان «واحد تیل / واحد پول»ِ برنامه
    var h = '<div class="bblk' + (k ? ' second' : '') + '">' + (two ? '<div class="bhd">' + (money ? 'واحد پول' : 'واحد تیل') + '</div>' : '');
    if (!bl.full) return h + '</div>';
    var fuels = (bk.fuels || []).filter(function (f) {
      return [1, 2, 3, 4].some(function (i) { return num(f[i]) !== 0; });
    });
    //  برنامهٔ کامپیوترِ کهنه‌تر ‎fuels‎ نمی‌فرستد ⇒ همان چهار عددِ جمعِ دفتر
    if (!fuels.length && (bk.sum || []).length) {
      h += '<div class="figs" style="padding:9px 11px">';
      (bk.sum || []).forEach(function (x) {
        if (staff && /فیصدی/.test(x[0])) return;
        h += '<div class="fig"><div class="l">' + esc(x[0]) + '</div><div class="v">' + esc(x[1]) + '</div></div>';
      });
      h += '</div>';
    }
    var unitWord = money ? 'افغانی' : 'لیتر';
    fuels.forEach(function (f) {
      var diesel = /دیزل/.test(f[0]);
      var alb = num(f[4]);
      h += '<div class="frow">' +
        '<div class="fsq ' + (diesel ? 'diesel' : 'petrol') + '">' + icon('paneTank') +
          '<b>' + (diesel ? 'حساب دیزل' : 'حساب پطرول') + '</b></div>' +
        //  ⛔ همان چهار کادر، همان ترتیب و نامِ صفحهٔ حسابِ برنامهٔ کامپیوتر (‎PersonView‎):
        //  فیصدی (٪) · رسید قبلی · برد · الباقی — الباقی همان رشتهٔ برنامه با علامتش
        '<div class="fbx">' +
          (staff ? '' : '<div class="fb pct"><span class="l">فیصدی' +
            '</span><span class="v">' + esc(pctOf(f[0]) ? pctOf(f[0]) + '٪' : '—') + '</span></div>') +
          '<div class="fb rasid"><span class="l">رسید قبلی</span><span class="v">' + esc(f[2]) + '</span></div>' +
          '<div class="fb bord"><span class="l">برد</span><span class="v">' + esc(f[1]) + '</span></div>' +
          '<div class="fb alb ' + (alb > 0 ? 'owe' : alb < 0 ? 'cred' : '') + '" title="' + unitWord + '"><span class="l">' +
            'الباقی</span><span class="v">' + esc(f[4]) + '</span></div>' +
        '</div></div>';
    });
    if (!staff) {
      var rows = bk.rows || [];
      if (detail && a.__pid != null && (rows.length || (bk.fuels || []).length))
        h += reportButtons('acct', a.__pid + '|' + a.__i + '|' + k);
      if (detail && rows.length)
        h += '<details class="arows"><summary>📋 جدولِ ردیف‌ها (' + fmt(rows.length) + ')</summary>' +
          tableHtml(bk.head || [], rows.slice(-40)) + '</details>';
      else if (!detail)
        h += '<div class="sub">جمع‌ها درست‌اند، ولی ردیف‌های این حساب در این عکس '
          + 'نیامده‌اند — دفترِ پمپ بزرگ‌تر از آن است که همه‌اش به گوشی بیاید. '
          + 'ردیف‌ها را در خودِ برنامهٔ کامپیوتر ببینید.</div>';
    }
    return h + '</div>';
  }

  // ══════════════════════════════════════════════════════════════════════
  //  🖨 PDF و چاپ — همان ورقِ برنامهٔ کامپیوتر
  // ══════════════════════════════════════════════════════════════════════
  //
  //  خواستهٔ صاحب ریپو (۱۴۰۵/۰۷/۱۶): «PDF یا پرینت همان مدلِ برنامهٔ
  //  کامپیوتر بیاید… این‌جا متفاوت نشان می‌دهد مشکلی نیست، ولی مدلِ PDF و
  //  پرینت همان باشد.» پس این ورق رونوشتِ ‎DocStyle‎ و ‎DebtorStatementReport‎ِ
  //  ‎PumpYaqobi.Reporting‎ است: همان رنگ‌ها (‎#b45309‎ عنوان، ‎#2d3748‎ سرستون و
  //  «جمله»، ردیفِ زوجِ ‎#fafbfc‎)، همان اندازه‌ها به پوینت، همان دو کادرِ «حساب
  //  پطرول» و «حساب دیزل» با چهار خانه، و همان پاورقیِ «ورق N از M» و تاریخ‌ها.
  //  ⛔ هیچ عددی این‌جا ساخته نمی‌شود — هر خانه همان رشتهٔ عکسِ برنامه است.
  //  ⛔ یک در برای هر دو دستگاه: اندروید با ‎PumpAndroid.printHtml‎ (PrintManagerِ
  //  خودِ اندروید)، بقیه با ‎window.print()‎ی خودِ مرورگر («ذخیره به PDF»).
  var PDOC = {
    title: '#b45309', sub: '#5b6472', headBg: '#2d3748', headFg: '#e2e8f0', headLine: '#4a5568',
    cellLine: '#e3e6eb', cellFg: '#1f2430', rowAlt: '#fafbfc', foot: '#7b8494', footLine: '#d6dae1',
    index: '#718096', hawala: '#c07700', fuel: '#2b6cb0', money: '#276749', danger: '#e53e3e',
    blue: '#2b6cb0', petrol: '#b45309', diesel: '#8a5a2b'
  };

  /** نامِ ستون‌های عکسِ گوشی ⇒ همان سرستونِ ورقِ برنامه (‎DebtorStatementReport‎). */
  var PDOC_HEAD = { 'تیل': 'نوع تیل', 'فی': 'فی لیتر', 'بردگی': 'مقدار بردگی' };

  /** رنگِ هر ستون از نامِ خودش — همان ‎Td(…, DocStyle.X)‎ی گزارش‌ها. */
  function pdocColColor(h) {
    h = String(h || '');
    if (h === '#') return PDOC.index;
    if (/حواله|بردگی|^برد$/.test(h)) return PDOC.hawala;
    if (/رسید تیل|مقدار تیل|لیتر/.test(h)) return PDOC.fuel;
    if (/رسید|پول|افغانی|دالر/.test(h)) return PDOC.money;
    if (/الباقی|خالص/.test(h)) return PDOC.blue;
    if (/فیصدی/.test(h)) return PDOC.danger;
    return '';
  }

  /**
   * ‎doc‎: ‎{ title, sub, dates, boxes:[{ diesel, pct, unit, comm, rasid, bord, alb }],
   *          head:[…], rows:[[…]], total:[…]|null }‎ ⇒ یک سندِ HTMLِ کامل.
   */
  function printDocHtml(doc) {
    var P = PDOC, e = esc;
    var css =
      '@page{size:A4;margin:14mm 12mm 16mm;' +
        '@bottom-center{content:"ورق " counter(page, persian) " از " counter(pages, persian);font:8.9pt Vazirmatn,Tahoma,sans-serif;color:' + P.foot + '}' +
        '@bottom-right{content:"' + String(doc.dates || '').replace(/["\\]/g, '') + '";font:8.9pt Vazirmatn,Tahoma,sans-serif;color:' + P.foot + '}}' +
      '*{box-sizing:border-box;-webkit-print-color-adjust:exact;print-color-adjust:exact}' +
      'body{margin:0;background:#fff;color:' + P.cellFg + ';font:600 10.1pt Vazirmatn,Tahoma,"Segoe UI",sans-serif;direction:rtl}' +
      '.pd-h{border-bottom:2pt solid ' + P.title + ';padding-bottom:6pt;margin-bottom:8pt}' +
      '.pd-t{font-size:14.2pt;font-weight:800;color:' + P.title + '}' +
      '.pd-s{font-size:9.7pt;color:' + P.sub + ';margin-top:2pt;font-weight:500}' +
      '.pd-box{display:flex;gap:6pt;border:1.2pt solid;padding:6pt;margin-bottom:6pt;break-inside:avoid}' +
      '.pd-box .nm{width:112pt;flex:none;white-space:nowrap;display:flex;align-items:center;justify-content:center;border:1pt solid;font-size:10.5pt;font-weight:800;padding:5pt}' +
      '.pd-box .sb{flex:1;border:1pt solid ' + P.cellLine + ';padding:5pt;text-align:center}' +
      '.pd-box .sb .l{font-size:7.8pt;color:' + P.sub + ';font-weight:500}' +
      '.pd-box .sb .v{font-size:10.5pt;font-weight:800;white-space:nowrap}' +
      'table{width:100%;border-collapse:collapse;margin-top:4pt}' +
      'thead{display:table-header-group}tr{break-inside:avoid}' +
      'th,.tf{background:' + P.headBg + ';color:' + P.headFg + ';border:1pt solid ' + P.headLine + ';font-size:9.5pt;font-weight:800;padding:5pt 4pt;text-align:center}' +
      'td{border:1pt solid ' + P.cellLine + ';padding:5pt 4pt;text-align:center;font-size:10.1pt;white-space:nowrap}' +
      'td.w{white-space:normal}tbody tr:nth-child(even) td{background:' + P.rowAlt + '}';
    var h = '<div class="pd-h"><div class="pd-t">' + e(doc.title || '') + '</div>' +
      (doc.sub ? '<div class="pd-s">' + e(doc.sub) + '</div>' : '') + '</div>';
    (doc.boxes || []).forEach(function (b) {
      var line = b.diesel ? P.diesel : P.petrol, u = b.unit ? ' ' + e(b.unit) : '';
      function sb(label, val, color) {
        return '<div class="sb"><div class="l">' + e(label) + '</div><div class="v" style="color:' + color + '">' + e(val || '0') + u + '</div></div>';
      }
      h += '<div class="pd-box" style="border-color:' + line + '"><div class="nm" style="border-color:' + line + ';color:' + line + '">' +
        (b.diesel ? '🟤 حساب دیزل' : '⛽ حساب پطرول') + '</div>' +
        sb('فیصدی ما' + (b.pct ? ' (' + b.pct + '٪)' : ''), b.comm, P.danger) +
        sb('رسید قبلی', b.rasid, P.money) + sb('برد', b.bord, P.hawala) + sb('الباقی', b.alb, P.blue) + '</div>';
    });
    var head = ['#'].concat((doc.head || []).map(function (x) { return PDOC_HEAD[x] || x; }));
    var fuelCol = head.indexOf('نوع تیل');
    if ((doc.rows || []).length) {
      h += '<table><thead><tr>' + head.map(function (x) { return '<th>' + e(x) + '</th>'; }).join('') + '</tr></thead><tbody>';
      (doc.rows || []).forEach(function (r, i) {
        var cells = [fmt(i + 1)].concat(r);
        if (fuelCol > 0) cells[fuelCol] = cells[fuelCol] === 'دیزل' ? '🟤 دیزل' : cells[fuelCol] === 'پطرول' ? '⛽ پطرول' : cells[fuelCol];
        h += '<tr>' + cells.map(function (c, j) {
          var col = pdocColColor(head[j]), wide = /نام|شرح|توضیح|یادداشت/.test(head[j] || '');
          return '<td' + (wide ? ' class="w"' : '') + (col ? ' style="color:' + col + '"' : '') + '>' +
            (c === '' || c == null ? '—' : e(c)) + '</td>';
        }).join('') + '</tr>';
      });
      h += '</tbody>';
      if (doc.total && doc.total.length) {
        //  «جمله» مثلِ برنامه ستون‌های پیش از نخستین عدد را می‌گیرد
        //  ‎tot[k]‎ زیرِ ستونِ ‎head[k + 1]‎ است؛ «جمله» ستونِ «#» و خانه‌های خالیِ اول را می‌گیرد
        var tot = doc.total.slice(0, head.length - 1), first = 0;
        while (first < tot.length && (tot[first] == null || tot[first] === '')) first++;
        if (fuelCol > 0) first = Math.min(first, fuelCol);
        h += '<tfoot><tr><td class="tf" colspan="' + (first + 1) + '">جمله</td>' + tot.slice(first).map(function (c) {
          return '<td class="tf">' + e(c == null || c === '' ? '—' : c) + '</td>';
        }).join('') + '</tr></tfoot>';
      }
      h += '</table>';
    }
    return '<!doctype html><html lang="fa" dir="rtl"><head><meta charset="utf-8"><title>' + e(doc.title || '') +
      '</title><style>' + css + '</style></head><body>' + h + '</body></html>';
  }

  /** پاورقیِ تاریخ — همان ‎DocDates‎ی برنامه: شمسی · قمری · میلادیِ امروز. */
  function pdocDates() {
    function part(cal) {
      try {
        var f = new Intl.DateTimeFormat('en-US-u-ca-' + cal, { year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date());
        var g = {}; f.forEach(function (x) { g[x.type] = x.value; });
        return String(g.year || '').replace(/\D/g, '') + '/' + g.month + '/' + g.day;
      } catch (e) { return ''; }
    }
    var d = new Date(), pad = function (n) { return (n < 10 ? '0' : '') + n; };
    return [part('persian'), part('islamic-umalqura'), d.getFullYear() + '/' + pad(d.getMonth() + 1) + '/' + pad(d.getDate())]
      .filter(Boolean).join(' · ');
  }

  /** سندِ یک حسابِ قرض‌دار — همان ‎DebtorStatementReport‎. */
  function acctDoc(p, a, k) {
    //  ⛔ همان دفتری که روی صفحه است (همان ‎shownBooks‎ی کارت)، نه همیشه دفترِ فعال
    var bs = shownBooks(a), bk = bs[k || 0] || bs[0];
    var money = bk.money, unit = money ? 'افغانی' : 'لیتر';
    var pump = (data && data.station && data.station.name) || cfg.name || 'پمپ بنزین';
    var boxes = (bk.fuels || []).filter(function (f) {
      return [1, 2, 3, 4].some(function (i) { return num(f[i]) !== 0; });
    }).map(function (f) {
      return { diesel: /دیزل/.test(f[0]), pct: pctOf(f[0]), unit: unit, bord: f[1], rasid: f[2], comm: f[3], alb: f[4] };
    });
    var head = bk.head || [], rows = bk.rows || [], total = null;
    var sum = {};
    (bk.sum || []).forEach(function (x) { sum[x[0]] = x[1]; });
    if (rows.length) {
      total = head.map(function (hh) {
        if (hh === 'بردگی') return sum['جمله بردگی'] || '';
        if (/^رسید/.test(hh)) return sum['جمله رسید'] || '';
        return '';
      });
    }
    return {
      title: '⛽ ' + pump + ' — ' + p.name + (a.title ? ' — ' + a.title : ''),
      sub: 'حساب قرض‌دار — واحد ' + (money ? 'پول' : 'تیل'),
      dates: pdocDates(), boxes: boxes, head: head, rows: rows, total: total
    };
  }

  /** سندِ یک بخش (گاوصندوق، مصارف، …) با همان صافیِ ماه که روی صفحه است. */
  function sectionDoc(sec, month) {
    var pump = (data && data.station && data.station.name) || cfg.name || 'پمپ بنزین';
    var rows = [];
    (sec.rows || []).forEach(function (r, i) { if (!month || (sec.m || [])[i] === month) rows.push(r); });
    return {
      title: '⛽ ' + pump + ' — ' + (sec.t || ''),
      sub: (month ? 'ماهِ ' + month : 'همهٔ ماه‌ها') +
        ((sec.sum || []).length ? (month ? ' · جمع همهٔ ماه‌ها — ' : ' · ') + sec.sum.map(function (x) { return x[0] + ': ' + x[1]; }).join(' · ') : ''),
      dates: pdocDates(), boxes: [], head: sec.head || [], rows: rows, total: null
    };
  }

  function runPrint(doc) {
    var html = printDocHtml(doc);
    try {
      if (window.PumpAndroid && typeof PumpAndroid.printHtml === 'function') { PumpAndroid.printHtml(html, doc.title || ''); return; }
    } catch (e) { }
    //  مرورگر و آیفون: ورق داخلِ همین صفحه، فقط برای چاپ دیده می‌شود
    var root = $('printRoot');
    if (!root) { root = document.createElement('div'); root.id = 'printRoot'; document.body.appendChild(root); }
    var st = /<style>([\s\S]*)<\/style>/.exec(html)[1];
    var body = /<body>([\s\S]*)<\/body>/.exec(html)[1];
    root.innerHTML = '<style>@media print{' + st.replace(/body\{/, '#printRoot{') + '}</style>' + body;
    document.body.classList.add('printing');
    var done = function () { document.body.classList.remove('printing'); root.innerHTML = ''; window.removeEventListener('afterprint', done); };
    window.addEventListener('afterprint', done);
    try { window.print(); } catch (e) { done(); }
  }

  /**
   * ══ کارتِ هر حساب در فهرست (۱۴۰۵/۰۷/۲۰) ══════════════════════════════════
   * صاحب ریپو: «دقیق آدم متوجه نمی‌شود کی تیل دارد و کی نه… حسابِ فرعی را در یک
   * حساب نشان می‌دهد… که یک آدمِ بی‌سواد هم بفهمد.» پس هر حساب (اصلی و هر فرعی)
   * یک کارتِ جدا: بالا نوارِ درشتِ رنگی (🔴 قرضدار · 🛢️ تیل دارد · 💵 پول دارد ·
   * ⚪ صاف)، بعد نامِ شخص، نامِ حساب، «حساب به لیتر/پول»، و هر تیل با عدد و واحدش.
   * ⛔ هیچ جمعی میانِ حساب‌ها نیست. ‎data-pid‎ همان شخص، ‎data-acc‎ همان حساب.
   */
  function entryCard(e, extra) {
    var p = e.p, a = e.a, s = e.s;
    //  ⛔ یک کارتِ ساده (صاحب ریپو ۱۴۰۵/۰۷/۲۰: «خیلی گیج‌کننده است»): نام · یک واژهٔ حال ·
    //  عددِ هر تیلی که صفر نیست با واحدش. هیچ جملهٔ توضیحی، هیچ نشانِ تکراری.
    return '<button class="dcard ' + (extra ? extra + ' ' : '') + esc(e.st) + ' s-' + s.stand + '" data-pid="' + esc(p.id) + '"' +
      (e.i >= 0 ? ' data-acc="' + e.i + '"' : '') + '>' + acctHead(acctName(p, a), a && isSub(a) ? p.name : '', s, e.st, 'span') +
      numsHtml(s, 'span') + '</button>';
  }

  /** سرِ کارت: نام (درشت) و یک واژهٔ حال — همان در فهرست و در صفحهٔ حساب. */
  function acctHead(name, parent, s, st, tag) {
    //  همان نشانِ کارتِ قرض‌دارِ برنامه (‎DebtorCardViewModel.BadgeOf‎): «⛔ اتمام تیل» / «⚠️ کمِ تیل»
    var what = s.unit === 'money' ? 'پول' : 'تیل';
    var badge = s.stand === 'owe' && st === 'out' ? icon('warning') + ' اتمام ' + what : s.stand === 'has' && st === 'low' ? icon('warning') + ' کمِ ' + what : '';
    return '<' + tag + ' class="hrow"><' + tag + ' class="n">' + esc(name) + '</' + tag + '>' +
      '<' + tag + ' class="stand s-' + s.stand + '">' + s.word + (badge ? ' <small>' + badge + '</small>' : '') + '</' + tag + '></' + tag + '>' +
      (parent ? '<' + tag + ' class="psub">فرعیِ ' + esc(parent) + '</' + tag + '>' : '');
  }

  /** «⛽ پطرول  38 لیتر» برای هر تیلی که صفر نیست؛ هیچ ⇒ «هنوز چیزی ثبت نشده». */
  function numsHtml(s, tag) {
    var ls = s.lines.filter(function (l) { return l.stand !== 'zero'; });
    if (!ls.length) return s.empty || !s.lines.length ? '<' + tag + ' class="nums none">هنوز چیزی ثبت نشده</' + tag + '>' : '';
    return '<' + tag + ' class="nums">' + ls.map(function (l) {
      var name = l.fuel === 'diesel' ? 'دیزل' : l.fuel === 'money' ? 'پول' : 'پطرول';
      return '<' + tag + ' class="ln s-' + l.stand + '"><' + tag + ' class="f">' + name + '</' + tag + '><b class="num">' + fmt(l.amt) +
        '</b><small>' + UNIT_WORD[l.unit] + '</small></' + tag + '>';
    }).join('') + '</' + tag + '>';
  }

  /** همهٔ کارت‌های فهرست — صافی با حال و نام (نامِ شخص یا نامِ حساب). */
  // One sorted index per snapshot and role, reused for filtering and printing.
  var indexedPeople, indexedRows, listObserver;

  function resetEntries() {
    indexedPeople = indexedRows = null;
    if (listObserver) listObserver.disconnect();
  }

  function entryList(people, want, q) {
    if (people !== indexedPeople || !indexedRows) {
      var rows = [];
      (people || []).forEach(function (p) {
        var name = norm(p.name);
        acctEntries(p).forEach(function (e) {
          e.searchName = name;
          e.searchAccount = e.a ? norm(e.a.title || '') : '';
          rows.push(e);
        });
      });
      indexedRows = rows.sort(function (x, y) {
        return entryRank(x) - entryRank(y) || String(x.p.name).localeCompare(String(y.p.name), 'fa') || x.i - y.i;
      });
      indexedPeople = people;
    }
    if (!want && !q) return indexedRows;
    return indexedRows.filter(function (e) {
      return (!want || e.s.stand === want) && (!q || e.searchName.indexOf(q) >= 0 || e.searchAccount.indexOf(q) >= 0);
    });
  }

  // Keep the entire filtered list for print, but only mount cards near the viewport.
  function showEntries(list, rows, cls) {
    if (listObserver) listObserver.disconnect();
    list.textContent = '';
    if (!rows.length) { list.innerHTML = '<div class="sub">کسی پیدا نشد.</div>'; return; }
    var more = document.createElement('button'), i = 0;
    more.className = 'moreAccounts';
    more.textContent = 'نمایش بیشتر';
    function append() {
      if (listObserver) listObserver.disconnect();
      var end = Math.min(rows.length, i + 36), html = '';
      for (; i < end; i++) html += entryCard(rows[i], cls);
      more.insertAdjacentHTML('beforebegin', html);
      if (i === rows.length) more.remove();
      else if (listObserver) listObserver.observe(more);
    }
    if (!listObserver && window.IntersectionObserver) {
      listObserver = new IntersectionObserver(function (entries) {
        entries.forEach(function (e) {
          if (e.isIntersecting && e.target.isConnected) e.target.click();
        });
      }, { rootMargin: '360px' });
    }
    more.addEventListener('click', append);
    list.appendChild(more);
    append();
  }

  /** چهار عددِ نوارِ بالای برنامهٔ کامپیوتر + مخزن + کاشیِ بخش‌ها — درِ «حساب‌ها». */
  function renderDash() {
    var box = $('bannerBox');
    if (!box) return;
    var bn = (data && data.banner) || [];
    $('dashReports').innerHTML = bn.length ? reportButtons('view', 'banner') : '';
    box.innerHTML = bn.length
      ? bn.map(function (b) {
          return '<div class="bn ' + esc(b[2] || '') + '"><div class="l">' + esc(b[0]) + '</div>' +
            '<div class="v">' + esc(b[1]) + '</div><div class="u">افغانی</div></div>';
        }).join('')
      : '<div class="sub">برنامهٔ کامپیوتر باید به نسخهٔ تازه برسد تا این چهار عدد بیاید.</div>';
    $('dashTank').innerHTML = tankFigs(true);
    var secs = (data && data.sections) || {};
    $('dashTiles').innerHTML = Object.keys(secs).map(function (id) {
      var sec = secs[id], first = (sec.sum || [])[0];
      return '<button class="tile" data-sec="' + esc(id) + '"><span class="ti">' + secIcon(id) + '</span><b>' + esc(sec.t) + '</b>' +
        '<span class="sub">' + fmt((sec.rows || []).length) + ' ردیف' + (first ? ' · ' + esc(first[0]) : '') + '</span>' +
        (first ? '<span class="v">' + esc(first[1]) + '</span>' : '') + '</button>';
    }).join('') || '<div class="sub">هنوز بخشی نرسیده.</div>';
  }

  /** نشانهٔ هر بخش — همان نشانه‌های نوارِ برنامهٔ کامپیوتر (فقط ظاهر). */
  var SEC_ICONS = {
    safe: 'lock', sarrafi: 'swap', expense: 'wallet', chakana: 'invoice', extraincome: 'up', invoice: 'invoice',
    storage: 'paneTank', staff: 'paneDebt', parcha: 'stack', waraq: 'book', debtrasid: 'wallet',
    parcharasid: 'invoice', attendance: 'clock', company: 'office', amanat: 'lock', debt: 'paneDebt'
  };
  function secIcon(id) { return icon(SEC_ICONS[id] || 'book'); }

  var staffFilter = '';

  /** حالِ هر حساب — درِ «کارمندان». 🔴 قرضدار · 🛢️ دارد · ⚪ صاف؛ هر حساب کارتِ خودش. */
  function renderStaff() {
    var list = $('staffList');
    if (!list) return;
    var people = (data && data.debtors) || [];
    var q = norm(($('inStaffFind') || {}).value || '');
    var all = entryList(people, '', '');
    var c = { '': all.length, owe: 0, has: 0, zero: 0 };
    all.forEach(function (e) { c[e.s.stand]++; });
    $('staffCounts').innerHTML = [['', 'همه'], ['owe', 'قرضدار'], ['has', 'دارد'], ['zero', 'صاف']]
      .map(function (f) {
        return '<button data-f="' + f[0] + '" class="f-' + (f[0] || 'all') + '" aria-selected="' + (staffFilter === f[0]) + '">' +
          '<b>' + fmt(c[f[0]] || 0) + '</b>' + f[1] + '</button>';
      }).join('');
    //  ⚠️ قرضدارِ تمام‌شده اول، بعد قرضدار، کم‌مانده، دارد، صاف (‎entryRank‎)
    showEntries(list, entryList(people, staffFilter, q), 'st-row');
  }

  /**
   * ══ کارتِ هر تیل — همان عددهای بخشِ مخزنِ برنامه (۱۴۰۵/۰۷/۲۰) ══════════════
   * صاحب ریپو: «دقیق مخزن‌ها را نشان نمی‌دهد.» موجودی درشت با «لیتر»، درصد و نوار
   * از **ظرفیت** (‎tank.cap/pct‎ — همان ‎FillPercent‎ِ بخشِ مخزن؛ پیش از این از «کلِ
   * واردشده» ساخته می‌شد که هیچ‌جای برنامه نیست)، خطِ حدِ هشدار، و هر مخزنِ
   * شماره‌دار جدا با موجودی/ظرفیت/درصد و «از این می‌کشد». ⛔ هیچ عددی این‌جا ساخته نمی‌شود.
   */
  function tankBadge(v) {
    var style = v.level === 'near' ? 'low' : v.level;
    return '<span class="badge ' + style + '">' + v.label + '</span>';
  }

  function tankCard(fuel, name, x, compact) {
    var v = tankView(x), badge = tankBadge(v);
    function bar(pct, thr) {
      return '<div class="gauge" role="img" aria-label="٪' + fmt(pct) + ' پر"><i style="width:' + pct + '%"></i>' +
        (thr >= 0 ? '<s style="inset-inline-start:' + thr + '%" title="حدِ هشدار"></s>' : '') + '</div>';
    }
    var h = '<div data-fuel="' + fuel + '" class="tank ' + fuel + ' t-' + v.level + '"><div class="hd"><b>' + icon('paneTank') + ' ' + name + '</b>' + badge + '</div>' +
      '<div class="tnow"><span class="big num">' + volume(v.show) + '</span><span class="u">' + (v.show == null ? 'موجودی نرسیده' : 'لیتر باقی‌مانده') + '</span></div>';
    if (v.pct >= 0) {
      h += bar(v.pct, v.thrPct) +
        '<div class="tcap"><b class="num">٪' + fmt(v.pct) + '</b> پر · ظرفیت <span class="num">' + fmt(v.cap) + '</span> لیتر' +
        (v.capSet ? '' : ' <small>(پیش‌فرض)</small>') + '</div>';
    }
    if (!compact && v.threshold > 0) h += '<div class="sub">حد هشدار ' + fmt(v.threshold) + ' لیتر</div>';
    if (v.tanks.length && !compact) {
      h += '<div class="tlist">' + v.tanks.map(function (t) {
        return '<div class="tn' + (t.act ? ' act' : '') + (t.low ? ' low' : '') + (t.empty ? ' empty' : '') + '">' +
          '<div class="th"><b>مخزنِ ' + esc(t.n) + '</b><span>' + t.state + '</span></div>' +
          '<div class="tv"><span class="num">' + volume(t.cur) + '</span> لیتر' +
            (t.pct >= 0 ? ' از <span class="num">' + fmt(t.cap) + '</span> · <b class="num">٪' + fmt(t.pct) + '</b>' : '') + '</div>' +
          (t.pct >= 0 ? bar(t.pct, -1) : '') + '</div>';
      }).join('') + '</div>';
    }
    if (!compact && (x['in'] != null || x.out != null)) {
      h += '<div class="io"><div class="mini"><div class="l">ورودی</div><div class="v">' + volume(x['in']) + ' <small>لیتر</small></div></div>' +
        '<div class="mini"><div class="l">فروش</div><div class="v">' + volume(x.out) + ' <small>لیتر</small></div></div></div>';
    }
    if (!compact && canReport()) {
      if (v.show != null || v.tanks.length) h += reportButtons('view', fuel);
      var buys = (data.sections || {}).storage;
      var col = buys && (buys.head || []).indexOf('تیل');
      if (buys && col >= 0) {
        var rows = (buys.rows || []).filter(function (row) { return row[col] === name; }).slice(-30);
        if (rows.length) h += '<details class="purchases"><summary>خریدهای ' + name + '</summary>' +
          tableHtml(buys.head, rows) + '</details>';
      }
    }
    return h + '</div>';
  }

  function tankFigs(compact) {
    var t = (data && data.tank) || {};
    return FUELS.map(function (p) { return tankCard(p[0], p[1], t[p[0]] || {}, compact); }).join('');
  }

  function renderTank() {
    $('tankBox').innerHTML = tankFigs(false);
    $('bothFuels').classList.toggle('hidden', !canReport() || !data.tank);
    $('tankReports').innerHTML = canReport() && data.tank ? reportButtons('view', 'tank') : '';
  }

  function renderDebtors() {
    var q = norm($('inFind').value), want = $('selSt').value;
    var rows = entryList((data && data.debtors) || [], want, q);
    $('debtReports').innerHTML = rows.length ? reportButtons('view', 'debt') : '';
    showEntries($('debtList'), rows, '');
  }

  var secTab = '';

  function renderSections() {
    var secs = (data && data.sections) || {};
    var ids = Object.keys(secs);
    if (!ids.length) { $('secTabs').innerHTML = ''; $('selMonth').innerHTML = ''; $('secBox').innerHTML = '<div class="card sub">داده‌ای نیست.</div>'; return; }
    if (ids.indexOf(secTab) < 0) secTab = ids[0];

    $('secTabs').innerHTML = ids.map(function (id) {
      return '<option value="' + esc(id) + '">' + esc(secs[id].t) + '</option>';
    }).join('');
    $('secTabs').value = secTab;

    var sec = secs[secTab];
    var months = {}, list = [];
    (sec.m || []).forEach(function (m) { if (m && !months[m]) { months[m] = 1; list.push(m); } });
    list.sort().reverse();
    var sel = $('selMonth'), keep = sel.value;
    sel.innerHTML = '<option value="">همهٔ ماه‌ها</option>' +
      list.map(function (m) { return '<option value="' + esc(m) + '">' + esc(m) + '</option>'; }).join('');
    if (list.indexOf(keep) >= 0) sel.value = keep;

    //  ⚠️ عکسی که از راهِ سرورِ حساب آمده زیرِ سقفِ آن سرور بریده شده (‎from‎ =
    //  نخستین ماهی که آمده)؛ جمع‌ها کامل‌اند و فقط ردیف‌های ماه‌های پیش‌تر نیامده‌اند.
    var cut = data && data.from
      ? '<div class="card sub">ردیف‌های پیش از ' + esc(data.from) +
        ' از راهِ اینترنت نمی‌آیند — در شبکهٔ پمپ همه دیده می‌شوند. جمع‌ها کامل‌اند.</div>'
      : '';
    $('secBox').innerHTML = cut +
      ((sec.rows || []).length ? reportButtons('sec', secTab) : '') +
      blockHtml(sectionBlock(secTab, sec, sel.value || null));
  }

  // ══════════════════════════════════════════════════════════════════════
  //  هشدارها — «برنامه یک پیام بدهد»
  // ══════════════════════════════════════════════════════════════════════
  //
  //  خواستهٔ صریحِ صاحب ریپو: «وقتی که یک قرض‌دار اضافه برد یا کم مانده بود از
  //  حسابش، برنامه یک پیام بدهد — حتی اگر گوشی خاموش یا حتی اگر توی برنامه
  //  نبود هم پیام برود تا بفهمد.»
  //
  //  سه لایه، از نزدیک به دور:
  //    ۱) کادرِ بالای صفحه — وقتی اپ باز است.
  //    ۲) اعلانِ خودِ مرورگر — وقتی اپ باز است ولی جای دیگری نگاه می‌کند
  //       (و روی آیفون، تنها راهِ ممکن).
  //    ۳) کارِ پس‌زمینهٔ اندروید (‎PumpAlerts‎) — وقتی اپ اصلاً بسته است.
  //
  //  ⚠️ فهرست این‌جا ساخته نمی‌شود: ‎StationSnapshot.Alerts‎ی خودِ برنامهٔ
  //  کامپیوتر می‌سازدش و در ‎data.alerts‎ می‌آید. اگر این‌جا قاعده‌ای جدا
  //  نوشته می‌شد، روزی کارتِ قرض‌دار سرخ می‌بود و گوشی ساکت.

  var toldKeys = {};
  //  ⚠️ کلیدِ هر پمپ جداست (‎stnKey‎): خبرِ «گفته‌شده»ی پمپِ قبلی نباید
  //  خبرِ پمپِ تازه را ساکت کند.
  function TOLD() { return stnKey('told'); }
  //  ⛔ خوانده شدنش در ‎load()‎ است، نه این‌جا (۱۴۰۵/۰۷/۱۶): این خط پیش از
  //  ‎load()‎ می‌دوید، ‎cfg.stn‎ هنوز خالی بود و کلیدِ غلط خوانده می‌شد — پس با
  //  هر باز شدنِ اپ همهٔ خبرهای باز دوباره اعلان می‌شدند.

  function alertsOf(d) {
    var a = (d && d.alerts) || [];
    return Object.prototype.toString.call(a) === '[object Array]' ? a : [];
  }

  /** اعلانِ خودِ مرورگر برای خبرهایی که تا حالا نگفته‌ایم. */
  function pushNew(list) {
    var r = freshAlerts(list, toldKeys);
    var fresh = r.fresh;
    toldKeys = r.told;
    try { localStorage.setItem(TOLD(), JSON.stringify(toldKeys)); } catch (e) { }

    if (!fresh.length) return;
    if (typeof Notification === 'undefined' || Notification.permission !== 'granted') return;
    for (var j = 0; j < fresh.length && j < 5; j++) {
      try {
        new Notification(fresh[j].s === 'out' ? '⛔ اضافه نده' : '⚠️ کم مانده',
                         { body: fresh[j].t || '', tag: fresh[j].k });
      } catch (e) { }
    }
  }

  var alertOpen = false;   // ⛔ پیش‌فرض بسته — فقط در حافظه

  function renderAlerts() {
    var card = $('alertCard'), box = $('alertBox'), hint = $('alertHint');
    if (!card) return;
    var list = alertsOf(data);

    card.classList.toggle('hidden', list.length === 0 || ALERT_PANES.indexOf(curPane) < 0);
    //  ⛔ یک خطِ جمع‌شده — «اگر صد پیامِ هشدار بیاید قرض‌داران معلوم نمی‌شوند» (۱۴۰۵/۰۷/۲۰)
    var crit = list.some(function (a) { return a.s === 'out'; });
    var tg = $('alertToggle');
    if (tg) {
      tg.classList.toggle('crit', crit);
      tg.setAttribute('aria-expanded', alertOpen ? 'true' : 'false');
      $('alertCount').textContent = fmt(list.length) + ' هشدار';
      $('alertGo').textContent = alertOpen ? 'بستن ▴' : 'دیدن ▾';
      $('alertBody').classList.toggle('hidden', !alertOpen);
    }
    if (list.length) {
      box.innerHTML = list.map(function (a) {
        var out = a.s === 'out';
        return '<div class="al ' + (out ? 'out' : 'low') + '"><span class="ic">' + icon('warning') + '</span>' +
          '<div><div class="t">' + esc(a.t || '') + '</div>' +
          (a.a ? '<div class="a">👉 ' + esc(a.a) + '</div>' : '') + '</div></div>';
      }).join('');
    }

    var btn = $('btnNotify');
    var can = typeof Notification !== 'undefined';
    if (btn) btn.classList.toggle('hidden', !can || Notification.permission === 'granted');

    if (hint) {
      hint.textContent = !can
        ? 'این مرورگر اعلان ندارد؛ خبرها همین‌جا دیده می‌شوند.'
        : Notification.permission !== 'granted'
          ? 'برای این‌که وقتی جای دیگری نگاه می‌کنید هم خبر بگیرید، «اعلان روشن شود» را بزنید.'
          : hasBackground()
            ? 'خبرها حتی وقتی برنامه بسته باشد هم می‌آیند.'
            : pushHint();
    }

    pushNew(list);
  }

  /** نوشتهٔ «برنامهٔ بسته هم خبر می‌گیرد؟» — راستش را می‌گوید، نه امیدش را. */
  function pushHint() {
    if (!('serviceWorker' in navigator) || !('PushManager' in window))
      return 'این مرورگر پوش ندارد؛ روی آیفون اپ را با «افزودن به صفحهٔ اصلی» نصب کنید و از همان‌جا باز کنید.';
    if (pushState === 'ok') return '✅ خبرها حتی وقتی اپ بسته باشد هم روی همین گوشی می‌آیند.';
    if (pushState === 'fail') return '⚠️ اعلان روشن است ولی ثبتِ خبرِ پس‌زمینه نشد — به سرورِ پمپ نرسیدیم؛ خودش دوباره امتحان می‌کند.';
    return 'اعلان روشن است؛ ثبتِ خبرِ پس‌زمینه در جریان است…';
  }

  function renderAlertHint() {
    var hint = $('alertHint');
    if (hint && typeof Notification !== 'undefined' && Notification.permission === 'granted' && !hasBackground())
      hint.textContent = pushHint();
  }

  /** روی اپِ اندروید، کارِ پس‌زمینه هست؛ در مرورگر و آیفون نیست. */
  function hasBackground() {
    try { return !!(window.PumpAlerts && window.PumpAlerts.available()); } catch (e) { return false; }
  }

  /**
   * تنظیماتِ سرور را به لایهٔ اندروید می‌دهد تا وقتی اپ بسته است هم بپرسد.
   *
   * ⚠️ هر بار که تنظیمات عوض می‌شود دوباره صدا زده می‌شود — نه فقط یک‌بار سرِ
   * بالا آمدن: کاربری که کیو‌آرِ پمپِ دیگری را اسکن کند، وگرنه تا نصبِ دوباره
   * خبرِ پمپِ قبلی را می‌گرفت.
   */
  function syncBackground() {
    try {
      if (window.PumpAlerts && window.PumpAlerts.setup)
        window.PumpAlerts.setup(cfg.srv || '', cfg.tok || '', cfg.stn || '');
    } catch (e) { }
    registerPush(false);
  }

  /** روی این دستگاه پوش شدنی است؟ (اندروید کارِ پس‌زمینهٔ خودش را دارد) */
  function pushCan() {
    return typeof navigator !== 'undefined' && 'serviceWorker' in navigator
      && typeof window !== 'undefined' && 'PushManager' in window
      && typeof Notification !== 'undefined' && Notification.permission === 'granted'
      && !hasBackground() && !!cfg.tok && !!cfg.stn;
  }

  var pushBusy = false;
  var pushState = '';          // برای نوشتهٔ زیرِ کادرِ خبرها

  /**
   * ثبتِ همین گوشی برای پوشِ خبرهای همین پمپ.
   *
   * ⚠️ روزی یک بار بس است (‎stnKey('push')‎)؛ هر بار که تنظیمات عوض شود صدا
   * زده می‌شود، و بی این ترمز هر عوض شدنِ صفحه یک درخواست می‌زد.
   */
  function registerPush(force) {
    if (!pushCan() || pushBusy) return Promise.resolve(false);
    var mark = '';
    try { mark = localStorage.getItem(stnKey('push')) || ''; } catch (e) { }
    var parts = mark.split('|');
    if (!force && parts[1] === cfg.tok && Date.now() - Number(parts[0] || 0) < 24 * 3600 * 1000) {
      pushState = 'ok';
      return Promise.resolve(true);
    }
    pushBusy = true;
    var stn = cfg.stn, tok = cfg.tok;
    var bases = pushBases(cfg);
    return navigator.serviceWorker.ready.then(function (reg) {
      var i = 0;
      function next() {
        if (i >= bases.length) return false;
        var base = bases[i++];
        var url = base + '/api/stations/' + encodeURIComponent(stn) + '/push?token=' + encodeURIComponent(tok);
        return fetch(url, { cache: 'no-store' }).then(function (r) {
          if (!r.ok) throw new Error('http ' + r.status);
          return r.json();
        }).then(function (j) {
          if (!j || !j.vapidPublicKey) throw new Error('no key');
          return reg.pushManager.getSubscription().then(function (old) {
            return old || reg.pushManager.subscribe({
              userVisibleOnly: true, applicationServerKey: b64uBytes(j.vapidPublicKey)
            });
          });
        }).then(function (sub) {
          return fetch(url, {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ subscription: sub.toJSON ? sub.toJSON() : sub, label: 'اپِ کارمندان' })
          }).then(function (r) {
            if (!r.ok) throw new Error('http ' + r.status);
            try { localStorage.setItem(stnKey('push'), Date.now() + '|' + tok); } catch (e) { }
            pushState = 'ok';
            return true;
          });
        }).catch(function () { return next(); });
      }
      return next();
    }).then(function (ok) {
      if (!ok) pushState = 'fail';
      return ok;
    }).catch(function () { pushState = 'fail'; return false; })
      .then(function (ok) { pushBusy = false; try { renderAlertHint(); } catch (e) { } return ok; });
  }

  /** اشتراکِ پوشِ پمپِ قبلی را باطل می‌کند — بهترین تلاش، بی‌صدا. */
  function dropPush(old) {
    try {
      if (typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return;
      var stn = old.stn, tok = old.tok, bases = pushBases(old);
      navigator.serviceWorker.ready.then(function (reg) {
        return reg.pushManager.getSubscription();
      }).then(function (sub) {
        if (!sub) return;
        var ep = sub.endpoint;
        bases.forEach(function (base) {
          try {
            fetch(base + '/api/stations/' + encodeURIComponent(stn) + '/push?token=' + encodeURIComponent(tok)
              + '&endpoint=' + encodeURIComponent(ep), { method: 'DELETE' }).catch(function () { });
          } catch (e) { }
        });
        return sub.unsubscribe();
      }).catch(function () { });
    } catch (e) { }
  }

  function renderActive() {
    if (curPane === 'paneStaff') renderStaff();
    else if (curPane === 'paneTank') renderTank();
    else if (curPane === 'paneHome') homeFuel();
    else if (curPane === 'paneBot') {
      if (!$('paneBot').classList.contains('solo')) quickQuestions();
    } else if (mode === 'owner' && ownerOk()) {
      if (curPane === 'paneDebt') renderDebtors();
      if (curPane === 'paneSec') renderSections();
      if (curPane === 'paneDash') renderDash();
    }
  }

  function render() {
    if (!unlocked) return;
    resetEntries();
    if (data && data.station && data.station.name) $('stName').textContent = data.station.name;
    chips();
    lockButton();
    renderAlerts();
    if (mode !== 'owner' || !ownerOk()) clearOwnerPanes();
    renderActive();
  }

  /** همهٔ نوشته‌های درِ «حساب‌ها» پاک — پس از 🔒 یا در درِ کارمندان. */
  function clearOwnerPanes() {
    ['bannerBox', 'dashTank', 'dashTiles', 'debtList', 'secTabs', 'selMonth', 'secBox'].forEach(function (id) {
      var el = $(id); if (el) el.innerHTML = '';
    });
    if (mode === 'owner') clearReports();
  }

  /** دکمهٔ تم همیشه تمِ **دیگر** را نشان می‌دهد. */
  function themeIcon() {
    var b = $('btnTheme');
    if (!b) return;
    var cur = document.documentElement.getAttribute('data-theme')
      || (window.matchMedia && matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
    b.innerHTML = icon(cur === 'dark' ? 'sun' : 'moon') + (cur === 'dark' ? ' حالت روشن' : ' حالت تیره');
    //  نوارِ وضعیتِ گوشی هم‌رنگِ سربرگ
    var m = document.querySelector('meta[name="theme-color"]');
    if (m) m.setAttribute('content', cur === 'dark' ? '#142237' : '#ffffff');
    try { if (window.PumpAndroid && PumpAndroid.bars) PumpAndroid.bars(cur === 'dark' ? '#142237' : '#ffffff', cur !== 'dark'); } catch (e) { }
  }

  /**
   *  ربات در درِ کارمندان فقط همان چیزی را می‌بیند که آن در نشان می‌دهد:
   *  حالِ هر قرض‌دار (بی دفترِ حساب)، و مخزن. هیچ بخشِ دیگری.
   */
  function staffView(d) {
    if (!d) return d;
    return {
      station: d.station, tank: d.tank, alerts: d.alerts, seq: d.seq,
      debtors: (d.debtors || []).map(function (p) {
        return {
          id: p.id, name: p.name, status: p.status, bal: p.bal, phone: p.phone,
          stP: p.stP, stD: p.stD, stM: p.stM, use: p.use,
          //  فقط سربرگِ حساب: عنوان، واحد، حال و بردگی/رسید/الباقیِ هر تیل —
          //  ⛔ نه فیصدیِ پمپ، نه ردیف‌ها، نه جمع‌های دفتر.
          accounts: (p.accounts || []).map(function (a) {
            return {
              title: a.title, unit: a.unit, st: a.st,
              fuels: (a.fuels || []).map(function (f) { return [String(f[0]).replace(/\s*\(.*\)\s*$/, ''), f[1], f[2], '', f[4]]; })
            };
          })
        };
      }),
      sections: {}
    };
  }

  // ══════════════════════════════════════════════════════════════════════
  //  سیم‌کشیِ دکمه‌ها
  // ══════════════════════════════════════════════════════════════════════

  function canReport() {
    return mode === 'owner' && ownerOk() && !$('appPane').classList.contains('hidden');
  }

  function reportButtons(attr, key) {
    var id = ' data-print-' + attr + '="' + esc(String(key)) + '"';
    return '<div class="exports"><button class="pbtn"' + id + '>' + icon('print') + ' PDF / چاپ</button>' +
      '<button data-image="1" data-report-kind="' + attr + '" data-report-key="' + esc(String(key)) + '">' +
      icon('photo') + ' عکس گزارش</button></div>';
  }

  function ownerSummary() {
    return { title: 'خلاصهٔ حساب‌ها', kv: (data.banner || []).map(function (b) { return [b[0], b[1] + ' افغانی']; }) };
  }

  function debtorSummary(filter, query) {
    return { title: 'فهرست حساب‌ها', table: {
      head: ['نام', 'حساب', 'وضعیت', 'الباقی'],
      rows: entryList(data.debtors || [], filter, query).map(function (e) {
        return [e.p.name, (e.a && e.a.title) || 'اصلی', e.s.word, e.s.lines.map(lineText).join(' · ')];
      })
    } };
  }

  function blockDoc(b) {
    var pump = (data.station || {}).name || cfg.name || 'پمپ بنزین';
    var kv = b.kv || [], table = b.table;
    return {
      title: pump + ' — ' + b.title, dates: pdocDates(), boxes: [],
      sub: table ? kv.map(function (x) { return x.join(' • '); }).join('  |  ') : '',
      head: table ? table.head : ['شرح', 'مقدار'],
      rows: table ? (b.reportRows || table.rows) : kv
    };
  }

  var reports = [], choices = [];

  function reportMonths() {
    var list = $('reportMonth'), previous = list.value;
    var section = canReport() && (data.sections || {})[$('reportSection').value];
    var months = new Set();
    (section && section.m || []).forEach(function (raw) {
      var key = toEn(raw || '');
      if (/^\d{4}\/(0[1-9]|1[0-2])$/.test(key)) months.add(key);
    });
    list.innerHTML = '<option value="">همهٔ ماه‌ها</option>' +
      Array.from(months).sort().reverse().map(function (m) {
        return '<option value="' + m + '">' + monthLabel(m) + '</option>';
      }).join('');
    if (months.has(previous)) list.value = previous;
    list.disabled = !months.size;
  }

  function defaultTools() {
    var wide = window.matchMedia('(min-width: 740px)').matches;
    $('monthlyTool').open = wide;
    $('personFinder').open = wide || !canReport();
  }

  function quickQuestions() {
    var owner = canReport();
    var list = [['مخزن', 'paneTank', 'موجودی مخزن'], ['کمبود تیل', 'warning', 'کمبود تیل']];
    if (owner) {
      if ((data.banner || []).length) list.unshift(['خلاصهٔ حساب‌ها', 'wallet', 'خلاصهٔ مالی']);
      list.push(['فهرست حساب‌ها', 'paneDebt', 'فهرست حساب‌ها']);
    }
    $('allReports').classList.toggle('hidden', !owner);
    $('askHint').textContent = owner ? 'کدام حساب را بررسی کنیم؟' : 'موجودی تیل چه کسی را می‌خواهید؟';
    $('askQuick').innerHTML = list.map(function (x) {
      return '<button data-question="' + x[0] + '">' + icon(x[1]) + x[2] + '</button>';
    }).join('');

    var select = $('reportSection'), selected = select.value;
    var sections = owner && data.sections || {};
    var keys = Object.keys(sections);
    $('monthlyTool').classList.toggle('hidden', !keys.length);
    select.innerHTML = keys.map(function (id) {
      return '<option value="' + esc(id) + '">' + esc(sections[id].t) + '</option>';
    }).join('');
    if (keys.indexOf(selected) >= 0) select.value = selected;
    else if (sections.expense) select.value = 'expense';
    reportMonths();

    // The picker uses public names only. Selection still passes through ask and staffView.
    var everyone = data && data.debtors || [];
    var people = everyone.slice(0, 4);
    $('morePeople').classList.toggle('hidden', everyone.length <= 4);
    $('personFinder').classList.toggle('hidden', !people.length);
    $('personOptions').innerHTML = people.map(function (p, i) {
      return '<button data-person="' + i + '" data-key="' + esc(p.id) + '"><span>' +
        esc(String(p.name || '').trim().slice(0, 1)) + '</span>' + esc(p.name) + icon('next') + '</button>';
    }).join('');
  }

  function newQuestion() {
    reports = []; choices = [];
    $('botOut').innerHTML = '';
    $('askMatches').innerHTML = '';
    $('askMatches').classList.add('hidden');
    $('queryTools').classList.add('hidden');
    $('paneBot').classList.remove('answered');
    $('inAsk').value = '';
    window.scrollTo(0, 0);
  }

  function homeFuel() {
    var tank = data && data.tank, box = $('homeFuel');
    box.classList.toggle('hidden', !tank);
    box.innerHTML = !tank ? '' : FUELS.map(function (f) {
      var v = tankView(tank[f[0]]);
      return '<div data-fuel="' + f[0] + '"><span>' + icon('paneTank') + ' ' + f[1] + '</span>' +
        '<strong class="num">' + volume(v.show) + '</strong>' + (v.show == null ? '' : ' لیتر') + tankBadge(v) + '</div>';
    }).join('');
  }

  function suggest() {
    var box = $('askMatches'), raw = $('inAsk').value, q = norm(raw).replace(/^(حساب|الباقی|گزارش) +/, '');
    choices = [];
    if (q.length >= 2 && data && curPane === 'paneBot') {
      var owner = canReport();
      if (owner) Object.keys(data.sections || {}).forEach(function (id) {
        var sec = data.sections[id], label = sec.t || '';
        if (norm(label).indexOf(q) >= 0 || (SEC_WORDS[id] || []).some(function (w) { return wholeWord(norm(raw), norm(w)); })) {
          var month = askedMonth(raw);
          choices.push({ section: id, month: month, label: label + (month ? ' · ' + monthLabel(month) : ''), hint: 'بخش' });
        }
      });
      // Search only the public name/title labels here. Restrict the actual result
      // through staffView when selected, without copying every ledger per keypress.
      var people = data.debtors || [];
      for (var i = 0; i < people.length && choices.length < 6; i++) {
        var p = people[i];
        if (norm(p.name).indexOf(q) >= 0) choices.push({ index: i, pid: p.id, label: p.name, hint: 'شخص' });
        else (p.accounts || []).some(function (a, k) {
          if (norm(a.title || '').indexOf(q) >= 0) choices.push({ index: i, pid: p.id, focus: k, label: p.name + ' · ' + a.title, hint: 'حساب' });
          return choices.length >= 6;
        });
      }
    }
    box.innerHTML = choices.slice(0, 6).map(function (x, i) {
      return '<button data-choice="' + i + '">' + icon(x.section ? 'book' : 'paneDebt') +
        esc(x.label) + '<small>' + x.hint + '</small></button>';
    }).join('');
    box.classList.toggle('hidden', !choices.length);
  }

  function ask(choice) {
    var q = $('inAsk').value, owner = canReport(), blocks;
    if (!choice && choices.length === 1 && choices[0].index != null &&
        norm(q).replace(/^(حساب|الباقی) +/, '').length >= 3 &&
        !askedMonth(q) && !anyWord(norm(q), ALL_WORDS.concat(TANK_WORDS, DEBT_WORDS))) {
      choice = choices[0];
    }
    var d = owner ? data : (choice ? staffView(data) : null);
    if (d && choice && choice.index != null && d.debtors[choice.index] && d.debtors[choice.index].id === choice.pid) {
      var b = personBlock(d.debtors[choice.index]);
      if (choice.focus != null) b.focus = choice.focus;
      blocks = [b];
    } else if (owner && choice && choice.section && d.sections[choice.section]) {
      blocks = [sectionBlock(choice.section, d.sections[choice.section], choice.month)];
    } else if (owner && /^(خلاصهٔ? حساب ها|خلاصهٔ? حسابها|چهار عدد|خلاصهٔ? مالی)$/.test(norm(q)) && (d.banner || []).length) {
      blocks = [ownerSummary()];
    } else if (owner && /^(فهرست حساب ها|لیست حساب ها|فهرست حسابها|لیست حسابها)$/.test(norm(q))) {
      blocks = [debtorSummary('', '')];
    } else {
      if (norm(q) === 'کمبود تیل') q = 'قرضداران';
      blocks = answer(q, mode === 'owner' && ownerOk() ? data : staffView(data));
    }
    reports = [];
    $('botOut').innerHTML = blocks.map(function (block) {
      block.staff = !owner;
      var actions = '';
      if (!owner && block.title === 'چیزی پیدا نشد') block.note = 'نام شخص، نام حساب یا «مخزن» را امتحان کنید.';
      if (owner && ((block.kv || []).length || (block.table && block.table.rows.length)) && !block.who) {
        reports.push(block);
        actions = reportButtons('result', reports.length - 1);
      }
      return blockHtml(block, actions);
    }).join('');
    choices = [];
    $('askMatches').innerHTML = '';
    $('askMatches').classList.add('hidden');
    $('inAsk').blur();
    $('paneBot').classList.add('answered');
    $('queryTools').classList.remove('hidden');
    window.scrollTo(0, 0);
  }

  function chooseQuestion(event) {
    var btn = event.target.closest('[data-question],[data-choice]');
    if (!btn) return;
    var choice = choices[btn.getAttribute('data-choice')];
    $('inAsk').value = choice ? choice.label : btn.getAttribute('data-question');
    ask(choice);
  }

  function clearReports() {
    resetEntries();
    $('staffList').textContent = '';
    $('staffCounts').textContent = '';
    $('tankBox').textContent = '';
    $('bothFuels').open = false;
    newQuestion();
    $('allReports').classList.add('hidden');
    $('monthlyTool').classList.add('hidden');
    $('personFinder').classList.add('hidden');
    ['askQuick', 'personOptions', 'reportSection', 'reportMonth', 'dashReports', 'debtReports', 'tankReports'].forEach(function (id) {
      $(id).innerHTML = '';
    });
    $('inAsk').value = '';
    if ($('printRoot')) $('printRoot').innerHTML = '';
    closeImage();
  }

  // Page through the same document used by print. Keep one bitmap in memory.
  var preview = null;

  function closeImage() {
    if (preview && preview.url) URL.revokeObjectURL(preview.url);
    preview = null;
    $('imageTitle').textContent = 'تصویر گزارش';
    $('imagePage').removeAttribute('src');
    $('saveImage').removeAttribute('href');
    var dialog = $('imageReport');
    if (dialog.open && dialog.close) dialog.close();
    else dialog.removeAttribute('open');
  }

  function drawImagePage(state, index) {
    if (!canReport() || preview !== state) return closeImage();
    var canvas = document.createElement('canvas');
    canvas.width = 1080; canvas.height = 1440;
    var ctx = canvas.getContext('2d');
    var pos = state.pages[index], row = pos.row, offset = pos.offset;
    var doc = state.doc;
    ctx.direction = 'rtl'; ctx.textAlign = 'right';
    ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, 1080, 1440);
    ctx.fillStyle = '#153e7b'; ctx.fillRect(0, 0, 1080, 164);
    ctx.fillStyle = '#ffffff'; ctx.font = 'bold 40px Vazirmatn, sans-serif';
    ctx.fillText(doc.title.replace(/^⛽\s*/, ''), 1024, 73, 968);
    ctx.font = '26px Vazirmatn, sans-serif'; ctx.fillStyle = '#d6e7ff';
    ctx.fillText(doc.dates, 1024, 128, 960);
    var y = 194, head = doc.head || [], count = head.length;
    // Reserve more space for descriptions, names and numbers with dates.
    var weights = head.map(function (h) {
      if (count === 2) return 1;
      return /توضیح|شرح|یادداشت|الباقی/.test(h) ? 1.85 : /نام|تاریخ/.test(h) ? 1.38 : 1;
    });
    var sum = weights.reduce(function (a,b) { return a + b; }, 0);
    var widths = weights.map(function (w) { return 932 * w / sum; });
    var fontSize = count > 6 ? 24 : 29;
    function strip(text, color, bg) {
      ctx.fillStyle = bg; ctx.fillRect(36, y, 1008, 64);
      ctx.fillStyle = color; ctx.font = 'bold 27px Vazirmatn, sans-serif';
      ctx.textAlign = 'right'; ctx.fillText(text, 1016, y + 42, 940);
      y += 68;
    }
    if (doc.sub) strip(doc.sub, '#143b75', '#e9f1ff');
    (doc.boxes || []).forEach(function (b) {
      var parts = [(b.diesel ? 'دیزل' : 'پطرول') + ' • ' + b.unit, 'برد', 'رسید', 'فیصدی' + (b.pct ? ' (' + b.pct + '٪)' : ''), 'الباقی'];
      var values = ['', b.bord, b.rasid, b.comm, b.alb];
      ctx.fillStyle = '#f3f7fd'; ctx.fillRect(36, y, 1008, 102);
      parts.forEach(function (part, j) {
        ctx.textAlign = 'center';
        ctx.fillStyle = j ? '#516782' : '#163f82'; ctx.font = 'bold 24px Vazirmatn, sans-serif';
        ctx.fillText(part, 944 - j * 202, y + (j ? 36 : 60), 192);
        ctx.fillStyle = j === 4 ? '#175cc8' : '#152c4b'; ctx.font = 'bold 30px Vazirmatn, sans-serif';
        ctx.fillText(values[j] || '', 944 - j * 202, y + 79, 188);
      });
      y += 108;
    });
    function wrap(cell, width) {
      var lines = [], line = '';
      String(cell == null || cell === '' ? '—' : cell).split(/\s+/).forEach(function (word) {
        var next = line ? line + ' ' + word : word;
        if (line && ctx.measureText(next).width > width - 14) { lines.push(line); line = word; }
        else line = next;
      });
      lines.push(line);
      return lines;
    }
    function tableRow(cells, label, kind, start, limit) {
      var bold = kind !== 'row', header = kind === 'head';
      ctx.font = (bold ? 'bold ' : '') + fontSize + 'px Vazirmatn, sans-serif';
      var lines = head.map(function (_, j) { return wrap(cells[j], widths[j]); });
      var max = lines.reduce(function (n, v) { return Math.max(n, v.length); }, 1);
      var n = Math.min(max - start, limit), height = n * 40 + 32;
      ctx.fillStyle = header ? '#244a82' : bold ? '#e1edff' : row % 2 ? '#eff5fc' : '#f9fbfe';
      ctx.fillRect(36, y, 1008, height - 2);
      ctx.fillStyle = header ? '#fff' : '#17385f'; ctx.textAlign = 'center';
      ctx.fillText(label, 1006, y + height / 2 + 8, 66);
      var x = 968;
      lines.forEach(function (words, j) {
        var w = widths[j], visible = words.slice(start, start + n);
        visible.forEach(function (word, k) {
          ctx.fillText(word, x - w / 2, y + height / 2 + 9 + (k - (visible.length - 1) / 2) * 40, w - 12);
        });
        x -= w;
      });
      y += height;
      return start + n >= max ? 0 : start + n;
    }
    if (count && doc.rows.length) tableRow(head, '#', 'head', 0, 2);
    var total = doc.rows.length + (doc.total ? 1 : 0);
    while (row < total) {
      var room = Math.floor((1336 - y - 32) / 40);
      if (room < 1) break;
      var last = row === doc.rows.length;
      offset = tableRow(last ? doc.total : doc.rows[row], last ? 'جمله' : fmt(row + 1), last ? 'total' : 'row', offset, room);
      if (!offset) row++;
      else break;
    }
    ctx.textAlign = 'right';
    var more = row < total;
    if (more) state.pages[index + 1] = { row: row, offset: offset };
    var label = 'صفحهٔ ' + fmt(index + 1);
    $('imageTitle').textContent = doc.title;
    ctx.fillStyle = '#526985'; ctx.font = '26px Vazirmatn, sans-serif';
    ctx.fillText(label + (more ? '   •   ادامه دارد' : '   •   پایان گزارش'), 1024, 1394);
    state.index = index;
    state.file = null;
    state.blob = null;
    $('imageNumber').textContent = label;
    $('prevImage').disabled = index === 0;
    $('nextImage').disabled = !more;
    $('saveImage').classList.add('hidden');
    $('shareImage').classList.add('hidden');
    $('imagePage').classList.add('hidden');
    $('saveImage').removeAttribute('href');
    $('imageStatus').textContent = 'در حال آماده‌سازی تصویر…';
    canvas.toBlob(function (blob) {
      canvas.width = canvas.height = 0;
      if (preview !== state || state.index !== index || !canReport()) return;
      if (!blob) { $('imageStatus').textContent = 'تصویر ساخته نشد. از گزینهٔ چاپ استفاده کنید.'; return; }
      if (state.url) URL.revokeObjectURL(state.url);
      state.blob = blob;
      state.url = URL.createObjectURL(blob);
      var name = 'pump-report-' + (index + 1) + '.png';
      $('imagePage').src = state.url;
      $('imagePage').classList.remove('hidden');
      $('imagePage').parentElement.scrollTop = 0;
      $('imageStatus').textContent = more || index ? 'هر عکس یک صفحه است. برای همهٔ صفحات، PDF را انتخاب کنید.' : 'تصویر آماده است.';
      $('saveImage').href = state.url;
      $('saveImage').download = name;
      $('saveImage').classList.remove('hidden');
      if (navigator.share && navigator.canShare && window.File) {
        state.file = new File([blob], name, { type: 'image/png' });
        if (navigator.canShare({files: [state.file]})) $('shareImage').classList.remove('hidden');
      }
    }, 'image/png');
  }

  function showImage(doc) {
    closeImage();
    preview = { doc: doc, pages: [{ row: 0, offset: 0 }], index: 0 };
    var dialog = $('imageReport');
    if (dialog.showModal) dialog.showModal();
    else dialog.setAttribute('open', '');
    drawImagePage(preview, 0);
  }

  function reportClick(event) {
    var b = event.target.closest && event.target.closest('[data-image],[data-print-acct],[data-print-sec],[data-print-result],[data-print-view]');
    if (!b || !canReport()) return;
    var image = b.hasAttribute('data-image');
    function key(kind) {
      if (!image) return b.getAttribute('data-print-' + kind);
      return b.getAttribute('data-report-kind') === kind ? b.getAttribute('data-report-key') : null;
    }
    var doc, id = key('sec'), result = key('result'), view = key('view');
    if (id && data.sections && data.sections[id]) {
      doc = sectionDoc(data.sections[id], $('selMonth').value || null);
    } else if (key('acct')) {
      var k = key('acct').split('|');
      var p = (data.debtors || []).filter(function (x) { return String(x.id) === k[0]; })[0];
      var a = p && (p.accounts || [])[Number(k[1])];
      if (a) doc = acctDoc(p, a, Number(k[2] || 0));
    } else if (result !== null && reports[result]) doc = blockDoc(reports[result]);
    else if (view === 'banner') doc = blockDoc(ownerSummary());
    else if (view === 'petrol' || view === 'diesel') doc = blockDoc(tankBlock(data, view));
    else if (view === 'tank') doc = blockDoc(tankBlock(data));
    else if (view === 'debt') doc = blockDoc(debtorSummary($('selSt').value, norm($('inFind').value)));
    if (!doc) return;
    if (data.from) doc.sub = (doc.sub || '') + ' • ردیف‌های دریافتی از ' + data.from;
    if (image) showImage(doc);
    else runPrint(doc);
  }

  /** جست‌وجوی صوتی — اگر مرورگر نداشته باشد، دکمه پنهان می‌شود. */
  function setupMic() {
    var SR = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SR) { $('btnMic').classList.add('hidden'); return; }
    var rec = new SR();
    rec.lang = 'fa-IR';
    rec.interimResults = false;
    rec.maxAlternatives = 1;
    var on = false;
    rec.onresult = function (e) {
      $('inAsk').value = e.results[0][0].transcript;
      suggest();
      ask();
    };
    rec.onend = function () { on = false; $('btnMic').innerHTML = icon('mic'); };
    rec.onerror = function () { on = false; $('btnMic').innerHTML = icon('mic'); };
    $('btnMic').addEventListener('click', function () {
      if (on) { try { rec.stop(); } catch (e) { } return; }
      try { rec.start(); on = true; $('btnMic').innerHTML = icon('stop'); } catch (e) { }
    });
  }

  function boot() {
    Array.prototype.forEach.call(document.querySelectorAll('[data-icon]'), function (el) {
      el.innerHTML = icon(el.getAttribute('data-icon'));
    });
    load();
    readUrl();

    // ── کدِ پمپ ──
    $('btnJoin').addEventListener('click', function () { joinWithCode($('inCode').value); });
    $('inCode').addEventListener('keydown', function (e) { if (e.key === 'Enter') joinWithCode($('inCode').value); });
    $('inCode').addEventListener('input', function () {
      //  همان‌طور که تایپ می‌کند خطِ تیره می‌نشیند: ‎4829-1736‎
      var el = $('inCode'), c = (window.PumpCloud ? PumpCloud.normalizeCode(el.value) : el.value).slice(0, 8);
      el.value = c.length > 4 ? c.slice(0, 4) + '-' + c.slice(4) : c;
      codeMsg('');
    });
    $('btnGoogleWay').addEventListener('click', function () { show('signinPane'); setupGoogle(); });
    $('btnBackCode').addEventListener('click', function () { show('codePane'); });
    $('btnPassIn').addEventListener('click', signInWithPassword);
    $('btnForgot').addEventListener('click', forgotPassword);
    $('btnReset').addEventListener('click', resetPassword);
    //  Enter در هر دو کادر همان دکمه را می‌زند
    ['inEmail', 'inPw'].forEach(function (id) {
      var el = $(id);
      if (el) el.addEventListener('keydown', function (e) {
        if (e.key === 'Enter') signInWithPassword();
      });
    });

    $('btnSetup').addEventListener('click', function () {
      var srv = $('inSrv').value.trim();
      var stn = $('inStn').value.trim();
      if (!srv) return;
      //  ⛔ بی کدِ پمپ به هیچ پمپی وصل نمی‌شویم — نه به «pump1»ِ کسِ دیگر
      if (!stn) { try { $('inStn').focus(); } catch (e) { } return; }
      switchStation(stn);
      cfg.srv = srv;
      cfg.tok = $('inTok').value.trim();
      cfg.code = '';
      save();
      chips();
      syncBackground();
      openApp();
      connect();
    });

    $('btnForget').addEventListener('click', function () {
      //  «پمپِ دیگر»: هر چه از این پمپ در گوشی مانده پاک می‌شود و از کد
      //  شروع می‌کنیم — نشانی چیزی است که سرور می‌دهد، نه چیزی که کارمند
      //  بنویسد.
      askLeave();
    });

    //  همان کار از خودِ برنامه — پمپِ بی‌رمز هیچ‌وقت صفحهٔ قفل را نمی‌بیند
    //  ⛔ پیش از بیرون رفتن می‌پرسد (صاحب ریپو، ۱۴۰۵/۰۷/۱۶: «می‌زنم بیرون
    //  می‌شود و تایید نمی‌آید»). بیرون رفتن کدِ پمپ و هر چه از آن در گوشی
    //  مانده را پاک می‌کند و برگشتن یعنی زدنِ دوبارهٔ کد.
    var menu = $('stationMenu');
    document.addEventListener('click', function (e) {
      if (menu.open && !menu.querySelector('summary').contains(e.target)) menu.open = false;
    });
    document.addEventListener('keydown', function (e) {
      if (e.key === 'Escape' && menu.open) {
        menu.open = false;
        menu.querySelector('summary').focus();
      }
    });
    $('btnOther').addEventListener('click', askLeave);
    // ── شورا چ۴: پمپ‌هایم ──
    $('btnAddPump').addEventListener('click', addPump);
    $('btnPumps').addEventListener('click', openPumps);
    $('btnPumpsTop').addEventListener('click', openPumps);
    $('btnCodePumps').addEventListener('click', openPumps);
    $('btnPumpsBack').addEventListener('click', closePumps);
    $('btnPumpsAdd').addEventListener('click', function () { pumpsGen++; pumpsSnap = {}; addPump(); });
    $('pumpsList').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-act]'), card = e.target.closest('.pump-card');
      if (!b || !card) return;
      var k = card.getAttribute('data-key');
      if (b.getAttribute('data-act') === 'pass') { pumpPass(card); return; }
      var p = loadPumps().filter(function (x) { return String(x.stn || x.code) === k; })[0];
      if (!p) return;
      pumpsGen++; pumpsSnap = {};
      if (String(cfg.stn) === String(p.stn) && cfg.stn) { openApp(); return; }
      show('codePane');
      joinWithCode(p.code);
    });
    pumpsButtons();

    $('btnManual').addEventListener('click', function () {
      $('inSrv').value = cfg.srv; $('inTok').value = cfg.tok; $('inStn').value = cfg.stn || '';
      show('setupPane');
    });

    $('btnBackSignin').addEventListener('click', function () { show('codePane'); });

    $('btnUnlock').addEventListener('click', unlock);
    $('inPass').addEventListener('keydown', function (e) { if (e.key === 'Enter') unlock(); });
    $('btnLock').addEventListener('click', function () {
      //  🔒 = «حساب‌ها» دوباره قفل.
      //  ⛔ کارمندان قفل نمی‌شوند — از همان صفحه یک دکمه تا آن‌جاست.
      dropOwner();
      clearOwnerPanes();
      mode = '';
      try { localStorage.removeItem(stnKey('mode')); } catch (e) { }
      buildNav();
      askOwner();
    });
    $('btnLockBack').addEventListener('click', function () {
      $('inPass').value = '';
      pendingOwner = false;
      show('appPane');
      setMode('staff');
    });
    $('btnTheme').addEventListener('click', function () {
      var cur = document.documentElement.getAttribute('data-theme')
        || (window.matchMedia && matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
      var next = cur === 'dark' ? 'light' : 'dark';
      document.documentElement.setAttribute('data-theme', next);
      try { localStorage.setItem('pumpKar.theme', next); } catch (e) { }
      themeIcon();
    });
    themeIcon();

    // ── دو در ──
    $('paneHome').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-mode]');
      if (b) setMode(b.getAttribute('data-mode'));
    });
    $('modeSeg').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-mode]');
      if (b) setMode(b.getAttribute('data-mode'));
    });
    $('dashTiles').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-sec]');
      if (!b) return;
      secTab = b.getAttribute('data-sec');
      $('selMonth').value = '';
      goPane('paneSec');
    });
    var atg = $('alertToggle');
    if (atg) atg.addEventListener('click', function () { alertOpen = !alertOpen; renderAlerts(); });
    $('inStaffFind').addEventListener('input', renderStaff);
    $('staffCounts').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-f]');
      if (!b) return;
      staffFilter = b.getAttribute('data-f');
      renderStaff();
    });
    //  کدام حسابِ همان شخص زده شد — اول همان دیده می‌شود
    function accOf(b) { var v = b.getAttribute('data-acc'); return v == null ? -1 : parseInt(v, 10); }
    $('staffList').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-pid]');
      if (!b) return;
      var id = b.getAttribute('data-pid');
      var p = ((data && data.debtors) || []).filter(function (x) { return String(x.id) === id; })[0];
      if (!p) return;
      //  کارمند حسابِ کامل را نمی‌خواهد؛ فقط حال و الباقی — همان بلوکِ ربات
      //  ⛔ همان سربرگِ مربعیِ هر حساب، ولی بی فیصدیِ پمپ و بی جدول (‎staff‎)
      var blk = personBlock(p); blk.staff = true; blk.focus = accOf(b);
      $('botOut').innerHTML = '<button class="back" id="btnBackStaff">› برگرد به فهرست</button>' + blockHtml(blk);
      goPane('paneBot');
      $('paneBot').classList.add('solo');   // فقط همین شخص، بی کادرِ پرسش
      navMark('paneStaff');
      $('btnBackStaff').addEventListener('click', function () { goPane('paneStaff'); });
    });

    $('startOver').addEventListener('click', newQuestion);
    var wideTools = window.matchMedia('(min-width: 740px)');
    if (wideTools.addEventListener) wideTools.addEventListener('change', defaultTools);
    else if (wideTools.addListener) wideTools.addListener(defaultTools);
    $('reportSection').addEventListener('change', reportMonths);
    $('reportBuilder').addEventListener('submit', function (e) {
      e.preventDefault();
      if (!canReport()) return;
      var id = $('reportSection').value, month = $('reportMonth').value;
      var sec = (data.sections || {})[id];
      if (!sec) return;
      $('inAsk').value = sec.t + (month ? ' · ' + monthLabel(month) : '');
      ask({ section: id, month: month || null });
    });
    $('personOptions').addEventListener('click', function (e) {
      var btn = e.target.closest('[data-person]');
      if (!btn || !data) return;
      var index = Number(btn.getAttribute('data-person')), p = (data.debtors || [])[index];
      if (!p || String(p.id) !== btn.getAttribute('data-key')) { quickQuestions(); return; }
      $('inAsk').value = p.name;
      ask({ index: index, pid: p.id });
    });
    $('btnAsk').addEventListener('click', function () { ask(); });
    $('inAsk').addEventListener('input', suggest);
    $('askQuick').addEventListener('click', chooseQuestion);
    $('allReports').addEventListener('click', chooseQuestion);
    $('morePeople').addEventListener('click', function () {
      if (canReport()) {
        $('inFind').value = ''; $('selSt').value = '';
        goPane('paneDebt');
      } else {
        $('inStaffFind').value = ''; staffFilter = '';
        goPane('paneStaff');
      }
    });
    $('askMatches').addEventListener('click', chooseQuestion);
    $('closeReport').addEventListener('click', closeImage);
    $('imageReport').addEventListener('cancel', closeImage);
    $('nextImage').addEventListener('click', function () {
      if (preview && preview.pages[preview.index + 1]) drawImagePage(preview, preview.index + 1);
    });
    $('prevImage').addEventListener('click', function () {
      if (preview && preview.index) drawImagePage(preview, preview.index - 1);
    });
    $('saveImage').addEventListener('click', function (event) {
      if (!window.PumpAndroid && canReport()) return;
      event.preventDefault();
      var state = preview;
      if (!state || !state.blob || !canReport()) return;
      if (typeof PumpAndroid.saveReportPng !== 'function') {
        $('imageStatus').textContent = 'برای ذخیرهٔ عکس، نسخهٔ اندروید را به‌روز کنید یا سایت را در مرورگر باز کنید.';
        return;
      }
      var reader = new FileReader(), index = state.index;
      reader.onload = function () {
        if (preview === state && state.index === index && canReport()) PumpAndroid.saveReportPng(reader.result);
      };
      reader.onerror = function () { $('imageStatus').textContent = 'عکس خوانده نشد. دوباره امتحان کنید.'; };
      reader.readAsDataURL(state.blob);
    });
    $('shareImage').addEventListener('click', function () {
      if (!preview || !preview.file || !canReport()) return;
      navigator.share({files:[preview.file], title:preview.doc.title}).catch(function (e) {
        if (e.name !== 'AbortError') $('imageStatus').textContent = 'اشتراک انجام نشد. عکس را ذخیره کنید.';
      });
    });
    $('inAsk').addEventListener('keydown', function (e) { if (e.key === 'Enter') ask(); });
    $('inFind').addEventListener('input', renderDebtors);
    $('selSt').addEventListener('change', renderDebtors);
    $('selMonth').addEventListener('change', renderSections);

    $('secTabs').addEventListener('change', function () {
      secTab = this.value;
      $('selMonth').value = '';
      renderSections();
    });

    $('debtList').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-pid]');
      if (!b) return;
      var id = b.getAttribute('data-pid');
      var p = ((data && data.debtors) || []).filter(function (x) { return String(x.id) === id; })[0];
      if (!p) return;
      var blk = personBlock(p); blk.focus = accOf(b);
      $('botOut').innerHTML = '<button class="back" id="btnBackDebt">› برگرد به قرض‌داران</button>' + blockHtml(blk);
      goPane('paneBot');
      $('paneBot').classList.add('solo');
      $('btnBackDebt').addEventListener('click', function () { goPane('paneDebt'); });
      navMark('paneDebt');
    });

    //  🖨 یک شنونده برای همهٔ دکمه‌های چاپ — کارت‌ها با هر عکس از نو ساخته می‌شوند
    document.addEventListener('click', reportClick);

    var lr = $('liveRow');
    if (lr) lr.addEventListener('click', function () { lr.classList.toggle('open'); });

    $('nav').addEventListener('click', function (e) {
      var b = e.target.closest('button[data-pane]');
      if (b) goPane(b.getAttribute('data-pane'));
    });

    //  ⛔ اپِ گوشی پیام‌رسان ندارد (خواستهٔ صاحب ریپو، ۱۴۰۵/۰۷/۱۶): پیام‌رسان فقط در
    //  برنامهٔ کامپیوتر و صفحهٔ کیو‌آر است. ردِ گروهِ نسخه‌های پیشین از گوشی پاک می‌شود.
    try {
      Object.keys(localStorage).forEach(function (k) {
        if (k.indexOf(KEY + '.chat') === 0) localStorage.removeItem(k);
        //  رمزِ «حساب‌ها» دیگر در گوشی به یاد نمی‌ماند — یادِ نسخه‌های پیشین هم برود
        if (k.indexOf(KEY + '.ok.') === 0) localStorage.removeItem(k);
      });
      if (typeof indexedDB !== 'undefined' && indexedDB.deleteDatabase) indexedDB.deleteDatabase('pump-kar-media');
    } catch (e) { }

    $('btnNotify').addEventListener('click', function () {
      if (typeof Notification === 'undefined') return;
      // ⚠️ درخواستِ اجازه باید از دلِ یک کلیکِ واقعی بیاید، وگرنه مرورگر
      // بی‌صدا ردش می‌کند و کاربر فکر می‌کند خراب است.
      // ⛔ سافاری/وب‌ویوی کهنه: ‎requestPermission‎ با callback و بی Promise — ‎.then‎ روی
      // ‎undefined‎ استثنا بود و هیچ اتفاقی نمی‌افتاد (۱۴۰۵/۰۷/۲۱). هر دو شکل.
      var once = false;
      var after = function () { if (once) return; once = true; renderAlerts(); registerPush(true); };
      try {
        var p = Notification.requestPermission(after);
        if (p && typeof p.then === 'function') p.then(after, after);
      } catch (e) { }
      try { if (window.PumpAlerts && window.PumpAlerts.checkNow) window.PumpAlerts.checkNow(); } catch (e) { }
    });

    setupMic();
    syncBackground();

    /*
     *  کدام صفحه اول باز شود.
     *
     *  ۱) کیو‌آر/لینک نشانی داده ⇒ همان، بی معطلی. کسی که کیو‌آر را اسکن
     *     کرده عمداً این راه را خواسته.
     *  ۲) وگرنه اگر از قبل نشانی داریم ⇒ قفل، و در پس‌زمینه از ابر
     *     می‌پرسیم که نشانی عوض نشده باشد (آی‌پیِ خانگی عوض می‌شود).
     *  ۳) وگرنه ⇒ ورود با گوگل. **هیچ فرمی نشان داده نمی‌شود.**
     */
    chips();
    // Reopening the same QR link should work with the cached pump even offline.
    // The normal resume path below still checks for revocation in the background.
    if (pendingCode && cfg.code && window.PumpCloud &&
        PumpCloud.normalizeCode(pendingCode) === cfg.code) pendingCode = '';
    if (pendingCode) {
      //  کیو‌آرِ کدِ پمپ اسکن شده ⇒ صفحهٔ کد با کدِ پُرشده، و همان لحظه برو
      show('codePane');
      $('inCode').value = window.PumpCloud ? PumpCloud.formatCode(pendingCode) : pendingCode;
      joinWithCode(pendingCode);
    } else if (cfg.srv || cfg.code) {
      protectStorage();
      openApp();
      //  درِ شبکهٔ پمپ، درِ تونل، و عکسِ سرورِ حساب — هر سه هم‌زمان
      connect();
      //  نشانیِ تازه‌تر، اگر ابر یکی دارد — بی‌صدا، چون کارِ کارمند نباید
      //  منتظرِ اینترنت بماند. اول با کدِ پمپ، وگرنه با نشستِ گوگل.
      (cfg.code ? resumeCode() : resumeCloud()).then(function (moved) {
        if (moved) connect();
      });
    } else {
      //  ⚠️ صفحهٔ اول **کدِ پمپ** است — نه فرمِ نشانی، نه گوگل. خواستهٔ صریحِ
      //  صاحب ریپو: «هر کسی که برنامه را نصب می‌کند باید آن کد را بزند.»
      show('codePane');
      gateReady();
      //  شاید نشستِ گوگلی از قبل هست (صاحبِ پمپ) و فقط نشانی پاک شده
      resumeCloud().then(function (ok) {
        if (!ok) return;
        openApp();
        connect();
      });
    }

    if ('serviceWorker' in navigator)
      navigator.serviceWorker.register('./sw.js').catch(function () { });

    //  ⚠️ پردهٔ لودینگِ اندروید فقط با همین برداشته می‌شود (وگرنه ۳۰ ثانیه
    //  می‌ماند). تا پیش از این هیچ‌جا صدا زده نمی‌شد.
    try { if (window.PumpAndroid && PumpAndroid.boot) PumpAndroid.boot('ready'); } catch (e) { }
  }

  /** کدام دکمهٔ نوارِ پایین روشن باشد — صفحهٔ یک شخص زیرِ فهرستِ خودش است. */
  function navMark(id) {
    Array.prototype.forEach.call($('nav').querySelectorAll('button'), function (b) {
      b.setAttribute('aria-selected', String(b.getAttribute('data-pane') === id));
    });
  }

  function goPane(id, skipRender) {
    ALL_PANES.forEach(function (p) {
      var el = $(p);
      if (el) el.classList.toggle('hidden', p !== id);
    });
    if (id === 'paneBot') {
      defaultTools();
    }
    var pb = $('paneBot');
    if (pb.classList.contains('solo') && $('botOut').querySelector('.back')) newQuestion();
    if (pb) pb.classList.remove('solo');
    //  خبرها فقط جایی که به کار می‌آیند: داشبورد، چراغِ کارمندان و مخزن.
    //  روی خانه، گروه، ربات و بخش‌ها نه — آن‌جا فقط جلوی کار را می‌گرفتند.
    var ac = $('alertCard');
    curPane = id;
    if (!skipRender) renderActive();
    if (ac && ALERT_PANES.indexOf(id) < 0) ac.classList.add('hidden');
    else if (ac) renderAlerts();
    navMark(id);
    window.scrollTo(0, 0);
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', boot);
  else boot();
})();
