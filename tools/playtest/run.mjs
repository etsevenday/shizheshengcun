#!/usr/bin/env node
// 可重放试玩场景（零依赖：Node 自带 WebSocket + Chrome DevTools Protocol，本机 Chrome／Edge）。
// 一个进程跑完一组场景文件，每个场景在三档分辨率各跑一遍（各用独立的浏览器上下文，存档互不干扰），
// 每一步后自动检查：控制台错误与未捕获异常、页面横向溢出、关键按钮是否在视口内／被盖住、可见文字最小字号；
// 场景里的 shot 步与基线逐像素对比，超阈值的出差异图。用法与场景写法见 tools/playtest/README.md。
//
//   node tools/playtest/run.mjs [场景文件或目录…] [选项]
//     默认跑 tools/playtest/scenarios/ 下所有 .json（下划线开头的除外）
//     --base <网址>        游戏地址根（默认：serve.mjs start 为本仓库 publish/local/wwwroot 记下的实际地址，没有就 http://localhost:5199），场景里的 open 路径接在后面
//     --sizes 1280x720,…   分辨率（默认 1280x720,1600x900,1920x1080；场景自己写了 sizes 的按场景的，不受这里限制）
//     --quick              快速档：每个场景只跑最挤的一档（--sizes 里面积最小的，默认 1280x720；自带 sizes 的场景取它列的最小一档）；
//                          摘要第一行标明「快速档」。只给打包后的首轮回归用，推送前必须对最终包跑三档全量（不加 --quick）
//     --jobs <n>           同时跑几个（场景×分辨率）任务，默认 8（2026-12-06 起；以前 3。和变异测试同时跑会拖慢、易出偶发失败）
//     --out <目录>         输出根（默认 tools/playtest/out，已 gitignore）；本次结果在 <out>/runs/<时间>/
//     --update-baseline    本次截图直接覆盖基线（界面有意改动后用）
//     --write-fixtures     允许 saveFixture 步把存档写回 tools/playtest/fixtures/（造存档局面用）
//     --headful            有界面运行（调试场景用）
//     --keep-going         某步失败后继续后面的步骤（默认该任务就此停）
import { spawn } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync, mkdirSync, readdirSync, statSync, rmSync, copyFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve, dirname, basename, extname, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createHash } from 'node:crypto';
import { decodePng, encodePng, diffPng } from './png.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
// 与 serve.mjs 的 currentFile 同一算法（不能 import serve.mjs：它顶层会起服务）
const currentFile = dir => join(tmpdir(), `survival-serve-root-${createHash('md5').update(dir.toLowerCase()).digest('hex').slice(0, 8)}.json`);
const sleep = ms => new Promise(r => setTimeout(r, ms));
// 第 3 步（2026-12-07）：轮询间隔（locate／waitFor／等加载／等禁用解除，原来 150—200ms）与「DOM 安静」判定时长
const POLL = 50, QUIET = 80;

// ───────────── 参数 ─────────────
const argv = process.argv.slice(2);
const opt = { files: [], base: 'http://localhost:5199', sizes: '1280x720,1600x900,1920x1080', jobs: 8, out: join(HERE, 'out') };
for (let i = 0; i < argv.length; i++) {
  const a = argv[i];
  if (a === '--base') opt.base = argv[++i];
  else if (a === '--sizes') opt.sizes = argv[++i];
  else if (a === '--jobs') opt.jobs = Number(argv[++i]);
  else if (a === '--out') opt.out = resolve(argv[++i]);
  else if (a === '--update-baseline') opt.updateBaseline = true;
  else if (a === '--write-fixtures') opt.writeFixtures = true;
  else if (a === '--headful') opt.headful = true;
  else if (a === '--keep-going') opt.keepGoing = true;
  else if (a === '--quick') opt.quick = true;
  else if (a.startsWith('--')) { console.error('未知选项 ' + a); process.exit(2); }
  else opt.files.push(a);
}
if (!process.argv.includes('--base')) {
  // serve.mjs start 在 5199 被占时会换端口，并把实际地址记在临时目录（按发布目录区分）
  try { opt.base = JSON.parse(readFileSync(currentFile(resolve(HERE, '..', '..', 'publish', 'local', 'wwwroot')), 'utf8')).url; } catch { }
}
opt.base = opt.base.replace(/\/+$/, '');
const area = s => s.split('x').reduce((a, b) => a * Number(b), 1);
const smallest = list => [...list].sort((a, b) => area(a) - area(b))[0];
// 快速档：每个场景只跑最挤的一档（默认 1280x720；场景自己写了 sizes 的取它自己列的最小一档）
const SIZES = (l => opt.quick ? [smallest(l)] : l)(opt.sizes.split(',').map(s => s.trim()).filter(Boolean));
const sizesOf = sc => sc.sizes ? (opt.quick ? [smallest(sc.sizes)] : sc.sizes) : SIZES;
const PORT = Number(process.env.PLAYTEST_RUN_PORT || 9350);
const CHROMES = [process.env.CHROME, 'C:/Program Files/Google/Chrome/Application/chrome.exe',
  'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'].filter(Boolean);
const FIXTURES = join(HERE, 'fixtures');
const LIB = join(HERE, 'scenarios', '_lib');

function scenarioFiles() {
  const inputs = opt.files.length ? opt.files : [join(HERE, 'scenarios')];
  const out = [];
  for (const p of inputs) {
    const full = resolve(p);
    if (existsSync(full) && statSync(full).isDirectory()) {
      for (const f of readdirSync(full).sort()) if (extname(f) === '.json' && !f.startsWith('_')) out.push(join(full, f));
    } else if (existsSync(full)) out.push(full);
    else if (existsSync(join(HERE, 'scenarios', p))) out.push(join(HERE, 'scenarios', p));
    else if (existsSync(join(HERE, 'scenarios', p + '.json'))) out.push(join(HERE, 'scenarios', p + '.json'));
    else { console.error('找不到场景 ' + p); process.exit(2); }
  }
  return out;
}

// 展开 use（引用 scenarios/_lib/<名>.json 的步骤列表，可嵌套）
function expand(steps, depth = 0) {
  if (depth > 8) throw new Error('use 嵌套过深');
  const out = [];
  for (const s of steps) {
    if (s && typeof s === 'object' && 'use' in s) {
      const f = join(LIB, s.use + '.json');
      if (!existsSync(f)) throw new Error('找不到步骤库 ' + s.use);
      const lib = JSON.parse(readFileSync(f, 'utf8'));
      for (const x of expand(lib.steps || lib, depth + 1)) out.push({ ...x, from: s.use });
    } else out.push(s);
  }
  return out;
}

// ───────────── CDP（一个浏览器级连接，多个 flatten 会话） ─────────────
let ws, msgId = 0; const waiters = new Map(); const listeners = new Map();
function send(method, params = {}, sessionId) {
  return new Promise((ok, bad) => {
    const i = ++msgId; waiters.set(i, { ok, bad, method });
    ws.send(JSON.stringify(sessionId ? { id: i, method, params, sessionId } : { id: i, method, params }));
  });
}
async function launch() {
  const exe = CHROMES.find(existsSync); if (!exe) throw new Error('找不到 Chrome/Edge（可设环境变量 CHROME）');
  const profile = join(tmpdir(), `survival-run-${PORT}-${process.pid}`);
  const args = [`--remote-debugging-port=${PORT}`, `--user-data-dir=${profile}`, '--no-first-run', '--no-default-browser-check',
    '--disable-gpu', '--hide-scrollbars', '--force-device-scale-factor=1', '--window-size=1920,1080', '--mute-audio',
    '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', 'about:blank'];
  if (!opt.headful) args.unshift('--headless=new');
  const proc = spawn(exe, args, { stdio: 'ignore' });
  let ver;
  for (let i = 0; i < 80 && !ver; i++) { try { ver = await (await fetch(`http://127.0.0.1:${PORT}/json/version`)).json(); } catch { await sleep(250); } }
  if (!ver) throw new Error(`Chrome 没在端口 ${PORT} 上起来（端口被占可设 PLAYTEST_RUN_PORT）`);
  ws = new WebSocket(ver.webSocketDebuggerUrl);
  await new Promise((ok, bad) => { ws.onopen = ok; ws.onerror = bad; });
  ws.onmessage = m => {
    const d = JSON.parse(m.data);
    if (d.id && waiters.has(d.id)) { const w = waiters.get(d.id); waiters.delete(d.id); d.error ? w.bad(new Error(`${w.method}: ${d.error.message}`)) : w.ok(d.result); }
    else if (d.method && d.sessionId && listeners.has(d.sessionId)) listeners.get(d.sessionId)(d);
  };
  return async () => {
    try { await send('Browser.close'); } catch { }
    try { proc.kill(); } catch { }
    await sleep(300); try { rmSync(profile, { recursive: true, force: true }); } catch { }
  };
}

// ───────────── 页面内工具（每个新文档注入） ─────────────
const PAGE_LIB = String.raw`(() => { if (window.__pt) return;
// 界面稳定判断（2026-12-07 第 3 步）：记下 DOM 最近一次变化、最近一次滚动的时间（MutationObserver 只看变化发生的时刻，不看内容）
let lastDom = performance.now(), lastScroll = performance.now();
try { new MutationObserver(() => { lastDom = performance.now(); }).observe(document, { subtree: true, childList: true, attributes: true, characterData: true }); } catch (e) { }
addEventListener('scroll', () => { lastScroll = lastDom = performance.now(); }, { capture: true, passive: true });
const frame = () => new Promise(r => requestAnimationFrame(() => r(performance.now())));
const vis = el => { const r = el.getBoundingClientRect(); if (r.width < 1 || r.height < 1) return false;
  const st = getComputedStyle(el); return st.visibility !== 'hidden' && st.display !== 'none' && st.opacity !== '0'; };
const desc = el => { if (!el || !el.tagName) return String(el); let s = el.tagName.toLowerCase();
  if (el.id) s += '#' + el.id; const pt = el.getAttribute('data-pt'); if (pt) s += '[data-pt=' + pt + ']';
  const c = String(el.className && el.className.baseVal !== undefined ? el.className.baseVal : el.className || '').trim().split(/\s+/).filter(Boolean).slice(0, 2);
  if (c.length) s += '.' + c.join('.'); const t = (el.innerText || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 30); if (t) s += ' "' + t + '"'; return s; };
const ownText = el => { let t = ''; for (const n of el.childNodes) if (n.nodeType === 3) t += n.nodeValue; return t.trim(); };
const textOf = el => (el.innerText || el.getAttribute('aria-label') || el.title || '').replace(/\s+/g, ' ').trim();
// 玩家看得见的文字：innerText 去掉只给读屏用的视觉隐藏块（.sr-only 之类：渲染了但只有 ≤1px 大）。B56 复验时 expectNoText 被 sr-only 原因误报
const srOnly = root => { const hits = []; for (const e of root.querySelectorAll('*')) { if (!e.getClientRects().length) continue;
  const r = e.getBoundingClientRect(); if (r.width > 1 || r.height > 1 || !(e.innerText || '').trim()) continue;
  if (!hits.some(h => h.contains(e))) hits.push(e); } return hits; };
const seenText = el => { let t = el.innerText || ''; for (const h of srOnly(el)) t = t.replace(h.innerText, ''); return t; };
const INTER = 'button,a,[role=button],input,select,textarea,summary,[data-pt],[tabindex]';
// 选择器：用 " >> " 串起来逐层缩小范围；每段可以是 pt=名（[data-pt="名"]）、text=子串、text==全文、或 CSS
function matchPart(roots, part) {
  part = part.trim().replace(/\s+/g, ' '); const out = new Set();
  let css = null, text = null, exact = false;
  if (part.startsWith('pt=')) css = '[data-pt="' + part.slice(3) + '"]';
  else if (part.startsWith('text==')) { text = part.slice(6); exact = true; }
  else if (part.startsWith('text=')) text = part.slice(5);
  else css = part;
  for (const root of roots) {
    if (css) { for (const el of root.querySelectorAll(css)) if (vis(el)) out.add(el); continue; }
    const cand = [];
    for (const el of root.querySelectorAll('*')) {
      const s = textOf(el); if (!(exact ? s === text : s.includes(text))) continue;
      if (!vis(el)) continue;
      if ([...el.children].some(c => { const cs = textOf(c); return (exact ? cs === text : cs.includes(text)) && vis(c); })) continue;
      cand.push(el);
    }
    // 命中文字的最小元素若在按钮里，取按钮；按钮排前
    for (const el of cand) out.add(el.closest('button,a,[role=button],summary,label') || el);
  }
  const arr = [...out]; arr.sort((a, b) => (b.tagName === 'BUTTON') - (a.tagName === 'BUTTON')); return arr;
}
function findAll(spec) { let roots = [document]; for (const p of String(spec).split(' >> ')) { roots = matchPart(roots, p); if (!roots.length) break; } return roots; }
function hitInfo(el) {
  const r = el.getBoundingClientRect(); const cx = r.x + r.width / 2, cy = r.y + r.height / 2;
  const inView = cx >= 0 && cy >= 0 && cx < innerWidth && cy < innerHeight;
  const full = r.left >= -1 && r.top >= -1 && r.right <= innerWidth + 1 && r.bottom <= innerHeight + 1;
  let covered = false, by = null;
  if (inView) { const h = document.elementFromPoint(cx, cy); if (h && h !== el && !el.contains(h)) { covered = true; by = desc(h); } }
  return { x: Math.round(cx), y: Math.round(cy), w: Math.round(r.width), h: Math.round(r.height), inView, full, covered, coveredBy: by,
    disabled: !!(el.disabled || el.closest('[disabled],[inert],[aria-disabled=true]')), title: (el.title || '').slice(0, 80), desc: desc(el) };
}
window.__pt = {
  desc, findAll,
  // 至少过 minFrames 帧，且 DOM（含滚动）连续 quietMs 没变就返回；一直在变（进度条刷新等）到 maxMs 为止。
  // extra：额外条件（图片解码完、字体加载完，截图用）
  async quiet(quietMs, maxMs, minFrames, extra) {
    const t0 = performance.now(); let n = 0, now = t0;
    for (; ;) {
      now = await frame(); n++;
      if (n >= (minFrames || 2) && now - lastDom >= quietMs && (!extra || (document.fonts.status === 'loaded' && [...document.images].every(i => i.complete))))
        return { ms: Math.round(now - t0), capped: false };
      if (now - t0 >= maxMs) return { ms: Math.round(now - t0), capped: true };
    }
  },
  // 出手前等目标停稳：同一个元素（没被重画替换）的矩形连续两帧不变、最近 50ms 没有滚动，且 DOM 安静 50ms
  // （DOM 一直在变的话矩形稳住 100ms 也算：行动进度窗期间进度条一直刷新，等久了场景会和游戏时钟赛跑）；最多 maxMs，到点照样出手（之后遮挡照常检查）。
  // 试过去掉「DOM 安静」只看矩形：第 2、3 遍全量 b36b-city-outline 等出新失败，撤回
  async steady(spec, nth, maxMs) {
    const t0 = performance.now(); let el = null, prev = null, same = 0, since = t0;
    for (; ;) {
      const now = await frame();
      if (!el || !el.isConnected) { el = findAll(spec)[nth || 0] || null; prev = null; same = 0; }
      const r = el && el.getBoundingClientRect(); const k = r ? [r.x, r.y, r.width, r.height].map(v => Math.round(v * 2)).join(',') : 'none';
      if (k === prev) same++; else { same = 0; since = now; } prev = k;
      if (el && same >= 2 && now - lastScroll >= 50 && (now - lastDom >= 50 || now - since >= 100)) return { ms: Math.round(now - t0), capped: false, hit: { found: true, ...hitInfo(el) } };
      if (now - t0 >= maxMs) return { ms: Math.round(now - t0), capped: true, hit: el && el.isConnected ? { found: true, ...hitInfo(el) } : null };
    }
  },
  // 对白遮罩：没有「下一句」、也没有可见的 .dlg-focus（淡出期间 visibility 仍是 visible，照样挡点击）
  dlgClear() { return !document.querySelector('[data-dlg-next]') && ![...document.querySelectorAll('.dlg-focus')].some(e => getComputedStyle(e).visibility === 'visible'); },
  locate(spec, nth, scroll) {
    const all = findAll(spec); const el = all[nth || 0]; if (!el) return { found: false, count: all.length };
    // 像玩家一样先把它滚进来：不完整可见或中心被盖住就滚到容器中间（只滚它所在的滚动容器链）
    if (scroll) { const h = hitInfo(el); if (!h.full || h.covered) el.scrollIntoView({ block: 'center', inline: 'nearest' }); }
    return { found: true, count: all.length, ...hitInfo(el) };
  },
  seen: seenText,
  text(spec) { if (!spec) return seenText(document.body); return findAll(spec).map(seenText).join('\n'); },
  check(watch, minFont) {
    const vw = innerWidth, vh = innerHeight; const res = { overflow: [], watch: [], smallFonts: [], clipped: [], errorUi: false };
    const eu = document.querySelector('#blazor-error-ui'); if (eu && getComputedStyle(eu).display !== 'none') res.errorUi = true;
    const all = document.body.querySelectorAll('*'); const off = new Set();
    for (const el of all) {
      const r = el.getBoundingClientRect(); if (r.width < 1 || r.height < 1) continue;
      if (r.right > vw + 1 || r.left < -1) {
        // 被有横滚／裁切的祖先容器（容器本身在视口内）兜住的不算
        let clip = false;
        for (let p = el.parentElement; p && p !== document.documentElement; p = p.parentElement) {
          const ox = getComputedStyle(p).overflowX;
          if (ox !== 'visible') { const pr = p.getBoundingClientRect(); if (pr.right <= vw + 1 && pr.left >= -1) { clip = true; break; } }
        }
        if (!clip && vis(el)) {
          if (!(el.parentElement && off.has(el.parentElement))) res.overflow.push({ el: desc(el), left: Math.round(r.left), right: Math.round(r.right) });
          off.add(el);
        }
      }
      const t = ownText(el);
      if (t && r.width > 2 && r.height > 2 && r.bottom > 0 && r.top < vh && r.right > 0 && r.left < vw && vis(el)) {
        const st = getComputedStyle(el); const fs = parseFloat(st.fontSize);
        if (fs < minFont) res.smallFonts.push({ el: desc(el), size: fs, text: t.slice(0, 20) });
        if ((st.overflowX === 'hidden' || st.overflowX === 'clip') && el.scrollWidth > el.clientWidth + 1 && st.textOverflow !== 'ellipsis')
          res.clipped.push({ el: desc(el), scrollWidth: el.scrollWidth, clientWidth: el.clientWidth });
      }
    }
    res.overflow = res.overflow.slice(0, 8); res.smallFonts = res.smallFonts.slice(0, 12); res.clipped = res.clipped.slice(0, 8);
    // 关键元素：默认只看第一个匹配（列表里靠后的行本来就可能要滚动）；{ "sel": …, "all": true } 看全部。对白盖着时不查（对白本来就盖全屏）
    const dimmed = document.querySelector('[data-dlg-next]') || [...document.querySelectorAll('.dlg-focus')].some(e => getComputedStyle(e).visibility === 'visible');
    if (!dimmed) for (const w of watch || []) {
      const spec = typeof w === 'string' ? w : w.sel; const els = findAll(spec);
      for (const el of (w.all ? els : els.slice(0, 1))) { const h = hitInfo(el); if (!h.inView || !h.full || h.covered) res.watch.push({ spec, ...h }); }
    }
    return res;
  },
  dump() {
    const items = [];
    for (const el of document.querySelectorAll(INTER)) { if (!vis(el)) continue; const h = hitInfo(el);
      items.push({ pt: el.getAttribute('data-pt') || undefined, tag: el.tagName.toLowerCase(), text: textOf(el).replace(/\s+/g, ' ').slice(0, 40), x: h.x, y: h.y,
        disabled: h.disabled || undefined, offscreen: !h.inView || undefined, covered: h.covered || undefined }); }
    return { text: document.body.innerText.slice(0, 6000), items: items.slice(0, 300) };
  },
  storage(prefix) { const o = {}; for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (k.startsWith(prefix)) o[k] = localStorage.getItem(k); } return o; },
};
})()`;

// 截图前冻结动画与光标（配合 prefers-reduced-motion），减少基线对比的噪声；
// 键盘焦点框是否出现取决于脚本把焦点挪过去的时机（同一版本两次截图会时有时无），截图时也藏掉
const FREEZE_CSS = `*,*::before,*::after{animation-duration:0s!important;animation-delay:0s!important;animation-iteration-count:1!important;transition:none!important;caret-color:transparent!important}:focus,:focus-visible{outline-color:transparent!important}`;

// ───────────── 一个任务：一个场景 × 一档分辨率 ─────────────
class Job {
  constructor(sc, size, runDir) {
    this.sc = sc; this.size = size; this.runDir = runDir;
    [this.w, this.h] = size.split('x').map(Number);
    this.errs = []; this.issues = new Map(); this.steps = [];
  }
  async ev(expr) {
    const r = await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true, userGesture: true }, this.sid);
    if (r.exceptionDetails) throw new Error('页面执行出错：' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text).split('\n')[0]);
    return r.result.value;
  }
  pt(call) { return this.ev(`(window.__pt || (${PAGE_LIB}, window.__pt)).${call}`); }
  async open() {
    this.ctx = (await send('Target.createBrowserContext', { disposeOnDetach: true })).browserContextId;
    const { targetId } = await send('Target.createTarget', { url: 'about:blank', browserContextId: this.ctx });
    this.tid = targetId;
    this.sid = (await send('Target.attachToTarget', { targetId, flatten: true })).sessionId;
    listeners.set(this.sid, d => this.onEvent(d));
    const s = (m, p) => send(m, p, this.sid);
    await s('Page.enable'); await s('Runtime.enable'); await s('Log.enable');
    await s('Emulation.setDeviceMetricsOverride', { width: this.w, height: this.h, deviceScaleFactor: 1, mobile: false });
    await s('Emulation.setEmulatedMedia', { features: [{ name: 'prefers-reduced-motion', value: 'reduce' }] });
    await s('Page.addScriptToEvaluateOnNewDocument', { source: PAGE_LIB });
  }
  onEvent(d) {
    const p = d.params;
    if (d.method === 'Runtime.exceptionThrown') this.errs.push('未捕获异常：' + (p.exceptionDetails.exception?.description || p.exceptionDetails.text).slice(0, 400));
    else if (d.method === 'Runtime.consoleAPICalled' && (p.type === 'error' || p.type === 'assert'))
      this.errs.push('console.error：' + p.args.map(a => a.value ?? a.description ?? '').join(' ').slice(0, 400));
    else if (d.method === 'Log.entryAdded' && p.entry.level === 'error') this.errs.push(`日志错误（${p.entry.source}）：${(p.entry.text + ' ' + (p.entry.url || '')).slice(0, 400)}`);
    else if (d.method === 'Page.javascriptDialogOpening') send('Page.handleJavaScriptDialog', { accept: true }, this.sid).catch(() => { });
    else if (d.method === 'Page.loadEventFired') this.loaded = true;
  }
  async close() { listeners.delete(this.sid); try { await send('Target.closeTarget', { targetId: this.tid }); } catch { } try { await send('Target.disposeBrowserContext', { browserContextId: this.ctx }); } catch { } }

  async navigate(url) {
    this.loaded = false;
    await send('Page.navigate', { url }, this.sid);
    for (let i = 0; i < 200 && !this.loaded; i++) await sleep(50);
    await this.waitReady();
  }
  async waitReady(ms = 60000) {
    const end = Date.now() + ms;
    while (Date.now() < end) {
      // index.html 的载入占位是 #app > .boot，Blazor 渲染后被替换
      try { if (await this.ev(`document.readyState === 'complete' && !!document.querySelector('#app') && !document.querySelector('#app > .boot') && (document.querySelector('#app').innerText || '').trim().length > 0`)) { await this.settle(); return; } } catch { }
      await sleep(POLL);
    }
    throw new Error('页面加载超时（60 秒）');
  }
  // 等界面稳定（第 3 步，原来是固定的「两帧＋ms」）：至少两帧，DOM 与滚动连续 QUIET 毫秒没变就继续；
  // 一直在变（行动进度条刷新等）就等满原来的「两帧＋ms」为止——不比原来慢，也不比原来早停
  async settle(ms = 120, quietMs = QUIET) {
    let r; try { r = await this.pt(`quiet(${Math.min(quietMs, ms)}, ${ms + 33}, 2)`); } catch { await sleep(ms); return; }
    this.waitStat('settle', r);
  }
  async settleFixed(ms) { try { await this.ev('new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))'); } catch { } await sleep(ms); }
  // 场景里明写的 "settle": 毫秒 仍按固定等待（写的人要的就是那么久）
  async settleStep(st, ms) { if (st.settle != null) { await this.settle(0); await sleep(st.settle); } else await this.settle(ms); }
  // 断言类步骤（expect／expectText／expectNoText／eval 是一次性或「成立即过」的判断）离上一个动作不早于原来的「两帧＋150ms」：
  // 动作的效果若晚到（Task.Delay、JS 互调往返），原来是靠这段固定等待接住的，提前判断可能把「还没变」当成「没变」
  async sinceAct(ms = 183) { const left = (this.actAt || 0) + ms - Date.now(); if (left > 0) { await sleep(left); this.waitStat('assertGap', { ms: left }); } }
  waitStat(kind, r) { const s = (this.waits ||= {})[kind] ||= { n: 0, ms: 0, capped: 0 }; s.n++; s.ms += r.ms || 0; if (r.capped) s.capped++; }

  async locate(spec, nth = 0, timeout = 5000, scroll = true) {
    const end = Date.now() + timeout; let last;
    for (; ;) {
      last = await this.pt(`locate(${JSON.stringify(spec)}, ${nth}, ${scroll})`);
      if (last.found) { if (scroll) last = await this.pt(`locate(${JSON.stringify(spec)}, ${nth}, false)`); return last; }
      if (Date.now() > end) throw new Error(`找不到 ${spec}${nth ? ' 第' + nth + '个' : ''}（${last.count} 个匹配）`);
      await sleep(POLL);
    }
  }
  // 出手（点击／悬停／拖拽）前：等目标矩形停稳（平移、滚动、重画替换、过渡收尾），最多 1 秒；再重新定位取坐标与遮挡。
  // 停稳后仍被盖住照样报「点击目标被盖住」——只是不再在它还在动的时候判
  async steadyLocate(spec, nth = 0, timeout = 5000) {
    let h = await this.locate(spec, nth, timeout);
    if (Array.isArray(spec)) return h;
    const r = await this.pt(`steady(${JSON.stringify(spec)}, ${nth}, 1000)`); this.waitStat('steady', r);
    if (r.hit) return r.hit;   // 停稳那一刻的坐标、遮挡、禁用
    try { h = await this.locate(spec, nth, 1000, false); } catch { }
    return h;
  }
  async mouse(type, x, y, extra = {}) {
    await send('Input.dispatchMouseEvent', { type, x, y, button: type === 'mouseMoved' ? 'none' : 'left', buttons: type === 'mousePressed' ? 1 : 0, clickCount: 1, pointerType: 'mouse', ...extra }, this.sid);
  }
  async clickAt(x, y) { await this.mouse('mouseMoved', x, y); await this.mouse('mousePressed', x, y); await this.mouse('mouseReleased', x, y); }
  async point(t, nth) { if (Array.isArray(t)) return { x: t[0], y: t[1] }; return this.steadyLocate(t, nth || 0); }
  async key(k) {
    const parts = k.split('+'); const key = parts.pop(); const mods = parts.reduce((m, p) => m | ({ alt: 1, ctrl: 2, meta: 4, shift: 8 }[p.toLowerCase()] || 0), 0);
    const one = key.length === 1;
    const code = key === ' ' || key === 'Space' ? 'Space' : one ? (/[a-z]/i.test(key) ? 'Key' + key.toUpperCase() : /\d/.test(key) ? 'Digit' + key : key) : key;
    const realKey = key === 'Space' ? ' ' : key;
    const vk = { Escape: 27, Enter: 13, Tab: 9, Backspace: 8, Delete: 46, Space: 32, ' ': 32, ArrowUp: 38, ArrowDown: 40, ArrowLeft: 37, ArrowRight: 39, Home: 36, End: 35, PageUp: 33, PageDown: 34 }[key] ?? (one ? key.toUpperCase().charCodeAt(0) : 0);
    await send('Input.dispatchKeyEvent', { type: 'keyDown', key: realKey, code, windowsVirtualKeyCode: vk, modifiers: mods, text: realKey.length === 1 && !(mods & 6) ? realKey : undefined }, this.sid);
    await send('Input.dispatchKeyEvent', { type: 'keyUp', key: realKey, code, windowsVirtualKeyCode: vk, modifiers: mods }, this.sid);
  }
  // 对白自动读完：剧情对白随首次行为随时插进来，场景默认不关心，遇到就按空格读完（记次数）；
  // 要测对白本身时场景写 "autoDialogue": false，或在这一步写 "dialogue": true
  async dismissDialogue(st) {
    if (this.sc.autoDialogue === false || st.dialogue) return;
    let n = 0;
    // 读对白的每一下仍用原来的固定「两帧＋120ms」：对白退场影子（140ms×动画速度）期间 DOM 不变，按「安静」判断会过早再按空格，
    // 空格落到退场后拿到焦点的按钮上（第 3 步试过，b60a-page-return 慢速下会误开系统说明）
    while (n < 60 && (await this.pt(`locate('[data-dlg-next]', 0, false)`)).found) { await this.key('Space'); await this.settleFixed(120); n++; }
    // 对白遮罩 .dlg-focus 淡出约 140ms，期间仍挡点击：原来固定等 300ms，现在等到遮罩真的不可见（最多仍 300ms）
    if (n) { this.dialogues = (this.dialogues || 0) + n; const t = Date.now(); while (Date.now() - t < 300 && !(await this.pt('dlgClear()'))) await sleep(30); this.waitStat('dialogue', { ms: Date.now() - t }); }
  }
  issue(kind, sev, key, detail, stepNo) {
    const k = kind + '|' + key; if (this.issues.has(k)) { this.issues.get(k).count++; return; }
    this.issues.set(k, { kind, sev, detail, firstStep: stepNo, count: 1 });
  }
  async waitFor(pred, timeout, what) {
    const end = Date.now() + timeout;
    for (; ;) { const v = await pred(); if (v === true) return; if (Date.now() > end) throw new Error(typeof v === 'string' ? v : what); await sleep(POLL); }
  }

  // 执行一步
  async step(st, no) {
    const sc = this.sc; const v = Object.keys(st).find(k => VERBS.has(k)); if (!v) throw new Error('无法识别的步骤：' + JSON.stringify(st));
    const a = st[v]; const rec = { no, verb: v, arg: typeof a === 'string' || typeof a === 'number' ? a : undefined };
    if (st.label) rec.label = st.label;
    switch (v) {
      case 'open': await this.navigate(opt.base + (a.startsWith('/') ? a : '/' + a)); break;
      case 'reload': this.loaded = false; await send('Page.reload', { ignoreCache: false }, this.sid); for (let i = 0; i < 200 && !this.loaded; i++) await sleep(50); await this.waitReady(); break;
      case 'size': { const [w, h] = a.split('x').map(Number); await send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 1, mobile: false }, this.sid); this.w = w; this.h = h; await this.settle(300, 100); break; }
      case 'loadSave': await this.loadSave(a); break;
      case 'saveFixture': {
        if (!opt.writeFixtures) { rec.skipped = '未加 --write-fixtures'; break; }
        const store = await this.pt(`storage('survival.')`);
        const keep = Object.fromEntries(Object.entries(store).filter(([k]) => !k.endsWith('.tmp') && !k.endsWith('.owner')));
        mkdirSync(FIXTURES, { recursive: true });
        writeFileSync(join(FIXTURES, a + '.json'), JSON.stringify({ note: st.note || '', from: relative(join(HERE, '..', '..'), sc.file).replace(/\\/g, '/'), storage: keep }, null, 1) + '\n');
        rec.wrote = a + '.json'; break;
      }
      case 'click': case 'dblclick': case 'rclick': {
        let h = await this.steadyLocate(a, st.nth || 0, st.timeout ?? 5000);
        // 禁用时等它变可用（对白锁、行动收尾等），期间照样读掉插进来的对白
        for (const end = Date.now() + (st.timeout ?? 5000); h.disabled && !st.allowDisabled && Date.now() < end;) {
          await sleep(POLL); await this.dismissDialogue(st); h = await this.locate(a, st.nth || 0, 2000);
          if (!h.disabled) h = await this.steadyLocate(a, st.nth || 0, 2000);
        }
        rec.target = h.desc;
        if (h.disabled && !st.allowDisabled) throw new Error(`${a} 是禁用的${h.title ? '（悬停：' + h.title + '）' : ''}`);
        if (!h.inView) throw new Error(`${a} 不在视口内（滚动后仍看不到）`);
        if (h.covered) this.issue('点击目标被盖住', 'error', a, `${h.desc} 被 ${h.coveredBy} 盖住，点击落在后者上`, no);
        if (v === 'rclick') { await this.mouse('mouseMoved', h.x, h.y); await this.mouse('mousePressed', h.x, h.y, { button: 'right', buttons: 2 }); await this.mouse('mouseReleased', h.x, h.y, { button: 'right' }); }
        else { await this.clickAt(h.x, h.y); if (v === 'dblclick') { await this.mouse('mousePressed', h.x, h.y, { clickCount: 2 }); await this.mouse('mouseReleased', h.x, h.y, { clickCount: 2 }); } }
        break;
      }
      // 悬停后的 250ms 保留固定：悬停提示由计时器延后弹出（app.js 260ms 等），弹出前 DOM 不变，按「安静」判断会提前走
      case 'hover': { const p = await this.point(a, st.nth); await this.mouse('mouseMoved', p.x, p.y); await sleep(250); break; }
      case 'drag': {
        const p1 = await this.point(a, st.nth); const p2 = await this.point(st.to, st.toNth);
        // "toAt": [fx, fy] 落点取 to 元素矩形里的比例位置（如 [0.5, 0.97] 贴下沿）；"dwell": 毫秒 起拖后先在源卡处停这么久（试自动滚动的停留资格）
        const at = q => st.toAt && q.w != null ? { x: Math.round(q.x - q.w / 2 + st.toAt[0] * q.w), y: Math.round(q.y - q.h / 2 + st.toAt[1] * q.h) } : { x: q.x, y: q.y };
        Object.assign(p2, at(p2));
        // "shift": true 按住 Shift 松手（拖放数量框）；"hold": 毫秒 在落点悬停这么久再松手（看高亮／拖影标签时配合前一步截不到，用 holdShot）
        const mods = st.shift ? 8 : 0;
        await this.mouse('mouseMoved', p1.x, p1.y); await this.mouse('mousePressed', p1.x, p1.y);
        if (st.dwell) { await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: p1.x + 8, y: p1.y + 8, button: 'left', buttons: 1, pointerType: 'mouse' }, this.sid); await sleep(st.dwell); }
        const N = st.steps || 12, gap = st.stepMs || 16;   // "steps"／"stepMs"：放慢拖动（模拟人手，试贴边自动滚动）；"noRelocate": true 不重取落点
        for (let i = 1; i <= N; i++) {
          // 起拖后界面可能重排（选中源卡、落点高亮、面板内容变化），落点在第 4 步后按当时位置重新取一次（不滚动）
          // 第 N-1 步前原来固定等 200ms 让落点重排完，现在等 DOM 安静 50ms（最多仍 200ms）
          if (!st.noRelocate && (i === 4 || i === N - 1) && typeof st.to === 'string') { if (i === N - 1) { const r = await this.pt('quiet(50, 200, 2)'); this.waitStat('dragRelayout', r); } try { const q = await this.locate(st.to, st.toNth || 0, 1000, false); if (q.found !== false && q.x != null) Object.assign(p2, at(q)); } catch { } }
          await send('Input.dispatchMouseEvent', { type: 'mouseMoved', x: p1.x + (p2.x - p1.x) * i / N, y: p1.y + (p2.y - p1.y) * i / N, button: 'left', buttons: 1, pointerType: 'mouse', modifiers: i === N ? mods : 0 }, this.sid); await sleep(gap);
        }
        if (st.holdEval) { await sleep(st.hold || 200); rec.holdValue = await this.ev(`(async () => (${st.holdEval}))()`); }
        await this.mouse('mouseReleased', p2.x, p2.y, { modifiers: mods });
        if (st.holdEval && 'holdEquals' in st && JSON.stringify(rec.holdValue) !== JSON.stringify(st.holdEquals)) throw new Error(`拖到落点未松手时 ${st.holdEval} 为 ${JSON.stringify(rec.holdValue)}，应为 ${JSON.stringify(st.holdEquals)}`);
        break;
      }
      case 'wheel': { const p = await this.point(a, st.nth); await send('Input.dispatchMouseEvent', { type: 'mouseWheel', x: p.x, y: p.y, deltaX: st.dx || 0, deltaY: st.dy ?? 300, modifiers: st.shift ? 8 : 0 }, this.sid); await this.settle(150); break; }
      case 'key': for (let i = 0; i < (st.repeat || 1); i++) await this.key(a); break;
      case 'type': await send('Input.insertText', { text: a }, this.sid); break;
      case 'select': {
        // 下拉框选值（按 option 的 value，找不到再按显示文字），触发 change 让 Blazor 的 @bind/@onchange 收到
        const h = await this.locate(a, st.nth || 0, st.timeout ?? 5000); rec.target = h.desc;
        const r = await this.ev(`(() => { const el = window.__pt.findAll(${JSON.stringify(a)})[${st.nth || 0}];
          const o = [...el.options].find(o => o.value === ${JSON.stringify(st.value)}) || [...el.options].find(o => o.text.includes(${JSON.stringify(st.value)}));
          if (!o) return 'no'; el.value = o.value; el.dispatchEvent(new Event('change', { bubbles: true })); return o.value; })()`);
        if (r === 'no') throw new Error(`${a} 没有选项 ${st.value}`);
        break;
      }
      case 'wait':
        if (typeof a === 'number') await sleep(a);
        else await this.locate(a, st.nth || 0, st.timeout ?? 8000, false);
        break;
      case 'waitGone': await this.waitFor(async () => !(await this.pt(`locate(${JSON.stringify(a)}, 0, false)`)).found, st.timeout ?? 8000, `${a} 一直没消失`); break;
      case 'expectText': case 'expectNoText': {
        const texts = Array.isArray(a) ? a : [a]; const want = v === 'expectText';
        await this.waitFor(async () => {
          const body = await this.pt(`text(${JSON.stringify(st.in || '')})`);
          const bad = texts.filter(t => body.includes(t) !== want);
          return bad.length ? `${want ? '没出现' : '仍出现'}：${bad.join('｜')}${st.in ? '（范围 ' + st.in + '）' : ''}` : true;
        }, st.timeout ?? (want ? 4000 : 1500));
        break;
      }
      case 'expect': {
        await this.waitFor(async () => {
          const all = await this.ev(`(window.__pt.findAll(${JSON.stringify(a)})).map(e => ({ t: window.__pt.seen(e) || e.value || '', d: !!(e.disabled || e.closest('[disabled],[inert],[aria-disabled=true]')) }))`);
          if (st.absent) return all.length === 0 || `${a} 应不存在，实有 ${all.length} 个`;
          if (st.count !== undefined && all.length !== st.count) return `${a} 应有 ${st.count} 个，实有 ${all.length} 个`;
          if (!all.length) return `找不到 ${a}`;
          const e = all[st.nth || 0]; if (!e) return `${a} 没有第 ${st.nth} 个`;
          if (st.disabled !== undefined && e.d !== st.disabled) return `${a} 应${st.disabled ? '' : '不'}禁用`;
          if (st.text !== undefined && !e.t.includes(st.text)) return `${a} 文字应含「${st.text}」，实为「${e.t.slice(0, 80)}」`;
          if (st.textIs !== undefined && e.t.trim() !== st.textIs) return `${a} 文字应为「${st.textIs}」，实为「${e.t.slice(0, 80)}」`;
          if (st.inView) { const h = await this.locate(a, st.nth || 0, 1000, false); if (!h.inView || !h.full || h.covered) return `${a} 不完整可见：${h.covered ? '被 ' + h.coveredBy + ' 盖住' : '超出视口'}（不滚动）`; }
          return true;
        }, st.timeout ?? 4000);
        break;
      }
      case 'eval': {
        const val = await this.ev(`(async () => (${a}))()`); rec.value = val;
        if ('equals' in st) { if (JSON.stringify(val) !== JSON.stringify(st.equals)) throw new Error(`eval 结果 ${JSON.stringify(val)}，应为 ${JSON.stringify(st.equals)}`); }
        else if (!st.noAssert && !val) throw new Error(`eval 为假：${a}`);
        break;
      }
      case 'shot': rec.shot = await this.shot(a, st); break;
      case 'dump': {
        const d = await this.pt('dump()');
        const f = join(this.runDir, 'dumps', `${sc.name}@${this.size}-${a}.txt`); mkdirSync(dirname(f), { recursive: true });
        writeFileSync(f, d.items.map(i => `${i.pt ? '[' + i.pt + '] ' : ''}<${i.tag}> ${i.text} @${i.x},${i.y}${i.disabled ? ' 禁用' : ''}${i.offscreen ? ' 视口外' : ''}${i.covered ? ' 被盖住' : ''}`).join('\n') + '\n\n──── 页面文字 ────\n' + d.text);
        rec.dump = relative(this.runDir, f); break;
      }
      case 'note': break;
    }
    return rec;
  }
  async loadSave(name) {
    const f = join(FIXTURES, name.endsWith('.json') ? name : name + '.json');
    if (!existsSync(f)) throw new Error('找不到存档 fixture ' + name);
    const { storage } = JSON.parse(readFileSync(f, 'utf8'));
    // 先停在同源的一个不存在的静态文件上（不启动游戏），写好 localStorage 再进游戏
    const cur = await this.ev('location.origin').catch(() => '');
    // 原来固定等 300ms，现在等这个空白页的 load 事件（最多 3 秒）
    if (cur !== new URL(opt.base).origin) { this.loaded = false; await send('Page.navigate', { url: opt.base + '/__pt_blank.txt' }, this.sid); for (let i = 0; i < 100 && !this.loaded; i++) await sleep(30); }
    await this.ev(`(() => { for (const k of Object.keys(localStorage)) if (k.startsWith('survival.')) localStorage.removeItem(k);
      const s = ${JSON.stringify(storage)}; for (const k in s) localStorage.setItem(k, s[k]); return true; })()`);
    await this.navigate(opt.base + (this.sc.url || '/?dev=1'));
  }
  async shot(name, st) {
    await this.ev(`(() => { const s = document.createElement('style'); s.id = '__pt_freeze'; s.textContent = ${JSON.stringify(FREEZE_CSS)}; document.head.appendChild(s); return true; })()`);
    if (st.mask) await this.ev(`(() => { for (const spec of ${JSON.stringify(st.mask)}) for (const el of window.__pt.findAll(spec)) { el.style.setProperty('visibility', 'hidden', 'important'); el.setAttribute('data-pt-masked', ''); } return true; })()`);
    // 鼠标挪到左上角（避免上一步点击留下的悬停态让截图时有时无），等动画收尾
    if (st.park !== false) await this.mouse('mouseMoved', 0, 0);
    // 原来固定「两帧＋400ms」；现在 DOM 与滚动安静 100ms、图片解码完、字体加载完就截（最多仍「两帧＋400ms」）。场景明写 settle 的仍固定等
    if (st.settle != null) await this.settleStep(st, 0);
    else { const r = await this.pt(`quiet(100, ${400 + 33}, 2, true)`); this.waitStat('shot', r); }
    const p = {};
    if (st.clip) { await this.locate(st.clip, 0, 3000, false); p.clip = await this.ev(`(() => { const r = window.__pt.findAll(${JSON.stringify(st.clip)})[0].getBoundingClientRect(); return { x: r.x, y: r.y, width: r.width, height: r.height, scale: 1 }; })()`); }
    const r = await send('Page.captureScreenshot', { format: 'png', ...p }, this.sid);
    await this.ev(`(() => { document.getElementById('__pt_freeze')?.remove(); return true; })()`);
    // 按标记恢复：findAll 只认可见元素，隐藏后再按选择器找会找不到（B56 并行试用发现）
    if (st.mask) await this.ev(`(() => { for (const el of document.querySelectorAll('[data-pt-masked]')) { el.style.removeProperty('visibility'); el.removeAttribute('data-pt-masked'); } return true; })()`);
    const rel = join(this.sc.name, this.size, name + '.png');
    const cur = join(this.runDir, 'shots', rel); mkdirSync(dirname(cur), { recursive: true });
    const buf = Buffer.from(r.data, 'base64'); writeFileSync(cur, buf);
    const base = join(opt.out, 'baseline', rel); const out = { file: relative(this.runDir, cur) };
    if (opt.updateBaseline || !existsSync(base)) { mkdirSync(dirname(base), { recursive: true }); copyFileSync(cur, base); out.baseline = opt.updateBaseline ? 'updated' : 'new'; return out; }
    const d = diffPng(decodePng(readFileSync(base)), decodePng(buf), st.tol ?? 24);
    out.ratio = Number(d.ratio.toFixed(5)); out.box = d.box;
    const limit = st.threshold ?? this.sc.shotThreshold ?? 0.002;
    if (d.sizeChanged || d.ratio > limit) {
      const df = join(this.runDir, 'diffs', rel); mkdirSync(dirname(df), { recursive: true });
      if (d.image) writeFileSync(df, encodePng(d.image));
      out.diff = relative(this.runDir, df);
      this.issue('截图与基线不同', 'warn', name, d.sizeChanged ? '尺寸变了' : `变化 ${(d.ratio * 100).toFixed(2)}%，区域 ${JSON.stringify(d.box)}，差异图 ${out.diff}（基线 ${relative(this.runDir, base)}）`, -1);
    }
    return out;
  }
  async autoCheck(no, st) {
    if (st.checks === false || this.sc.checks === false) return;
    const errs = this.errs.splice(0);
    const allow = (this.sc.allowErrors || []).map(s => new RegExp(s));
    for (const e of errs) if (!allow.some(r => r.test(e))) this.issue('控制台错误', 'error', e.slice(0, 120), e, no);
    const call = `check(${JSON.stringify(this.sc.watch || [])}, ${this.sc.minFont ?? 12})`;
    let c; const t = Date.now(); try { c = await this.pt(call); } catch (e) { return; }
    this.waitStat('check', { ms: Date.now() - t });
    // 界面稳定后比原来早查：查出布局类问题（关键元素被盖、横向溢出、截断、字号）时，等到原来的时刻（离动作两帧＋150ms）再查一次，以那一次为准——
    // 短行动的进度遮罩、刚弹出的浮层在原来的时刻已经撤了，早查会误报（第 3 步第 2 遍全量 b35a2b-companion-craft 三档误报「开始制作被进度遮罩盖住」）
    if ((c.watch.length || c.overflow.length || c.clipped.length || c.smallFonts.length) && this.actAt && Date.now() - this.actAt < 183) {
      await this.sinceAct(); try { c = await this.pt(call); } catch (e) { return; } this.waitStat('recheck', { ms: 0 });
    }
    if (c.errorUi) this.issue('Blazor 错误条', 'error', 'blazor-error-ui', '页面底部出现 Blazor 未处理异常提示条', no);
    for (const o of c.overflow) this.issue('横向溢出', 'error', o.el, `${o.el} 超出视口（left ${o.left}，right ${o.right}，视口宽 ${this.w}）`, no);
    for (const wv of c.watch) this.issue('关键元素不可见', 'error', wv.spec + '|' + wv.desc,
      `${wv.desc}（${wv.spec}）${wv.covered ? '被 ' + wv.coveredBy + ' 盖住' : wv.inView ? '只露出一部分' : '在视口外'} @${wv.x},${wv.y} ${wv.w}×${wv.h}`, no);
    for (const f of c.smallFonts) this.issue('字号过小', 'warn', f.el, `${f.el} 字号 ${f.size}px（下限 ${this.sc.minFont ?? 12}px）「${f.text}」`, no);
    for (const f of c.clipped) this.issue('文字被截断', 'warn', f.el, `${f.el} 内容宽 ${f.scrollWidth} > 可见宽 ${f.clientWidth}，且没有省略号`, no);
  }

  async run() {
    const t0 = Date.now(); const sc = this.sc; let failed = null;
    await this.open();
    try {
      // 起点：有 fixture 就先读档，否则直接开网址（新浏览器上下文，存档为空）
      if (sc.fixture) await this.loadSave(sc.fixture); else await this.navigate(opt.base + (sc.url || '/?dev=1'));
      this.errs.length = 0;
      const steps = expand(sc.steps);
      for (let i = 0; i < steps.length; i++) {
        const st = steps[i]; const no = i + 1;
        if (st.sizes && !st.sizes.includes(this.size)) continue;
        const ts = Date.now(); let rec;
        try {
          // 对白自动读完：剧情对白随首次行为随时插进来，场景默认不关心，遇到就按空格读完再做这一步（记次数）；
          // 要测对白本身时场景写 "autoDialogue": false，或在这一步写 "dialogue": true
          const verb = Object.keys(st).find(k => VERBS.has(k));
          const talk = !['wait', 'note', 'dump', 'shot', 'saveFixture', 'open', 'reload', 'loadSave'].includes(verb);
          if (talk) { const t = Date.now(); await this.dismissDialogue(st); this.waitStat('dlgBefore', { ms: Date.now() - t }); }
          if (st.while || st.until) {
            // 重复本步：while 指的元素还在就继续／until 指的元素出现就停（最多 max 次，默认 50）
            const spec = st.while || st.until, want = !!st.while;
            const go = async () => (await this.pt(`locate(${JSON.stringify(spec)}, 0, false)`)).found === want;
            let n = 0; const max = st.max ?? 50;
            // 重复步之间仍用原来的固定「两帧＋150ms」：判断条件的界面若是延时出现（Task.Delay 150ms 等），提前判「还没出现」会多按一次
            while (n < max && await go()) { rec = await this.step(st, no); this.actAt = Date.now(); await this.settleFixed(st.settle ?? 150); n++; }
            if (await go()) throw new Error(`重复 ${max} 次后 ${spec} ${want ? '仍在' : '仍没出现'}`);
            rec = rec || { no, verb }; rec.repeated = n;
          } else {
            if (ASSERTS.has(verb)) await this.sinceAct();
            rec = await this.step(st, no);
          }
          if (!['wait', 'note', 'dump', 'shot', 'saveFixture', 'expect', 'expectText', 'expectNoText', 'eval'].includes(rec.verb)) { this.actAt = Date.now(); await this.settleStep(st, 150); }
          if (talk) { const t = Date.now(); await this.dismissDialogue(st); this.waitStat('dlgAfter', { ms: Date.now() - t }); }
          await this.autoCheck(no, st);
          rec.ok = true;
        } catch (e) {
          rec = rec || { no, verb: Object.keys(st).find(k => VERBS.has(k)), label: st.label };
          rec.ok = false; rec.error = e.message;
          if (st.from) rec.from = st.from;
          const f = join(this.runDir, 'fail', `${sc.name}@${this.size}-step${no}.png`); mkdirSync(dirname(f), { recursive: true });
          try { const r = await send('Page.captureScreenshot', { format: 'png' }, this.sid); writeFileSync(f, Buffer.from(r.data, 'base64')); rec.failShot = relative(this.runDir, f); } catch { }
          await this.autoCheck(no, {}).catch(() => { });
          if (st.optional) rec.optional = true;
          else if (!failed) failed = `第 ${no} 步（${rec.label || rec.verb}${rec.arg !== undefined ? ' ' + rec.arg : ''}）：${e.message}`;
        }
        rec.ms = Date.now() - ts; if (st.from) rec.from = st.from; this.steps.push(rec);
        if (failed && !opt.keepGoing) break;
      }
    } catch (e) { failed = failed || '起点失败：' + e.message; }
    finally { await this.close(); }
    const issues = [...this.issues.values()];
    return { scenario: sc.name, file: relative(join(HERE, '..', '..'), sc.file).replace(/\\/g, '/'), size: this.size, ok: !failed && !issues.some(i => i.sev === 'error'),
      failed, ms: Date.now() - t0, autoDialogueLines: this.dialogues || 0, waits: this.waits || {}, issues, steps: this.steps };
  }
}
const ASSERTS = new Set(['expect', 'expectText', 'expectNoText', 'eval']);
const VERBS = new Set(['open', 'reload', 'size', 'loadSave', 'saveFixture', 'click', 'dblclick', 'rclick', 'hover', 'drag', 'wheel', 'key', 'type', 'select', 'wait', 'waitGone', 'expectText', 'expectNoText', 'expect', 'eval', 'shot', 'dump', 'note']);

// ───────────── 主流程 ─────────────
async function main() {
  const files = scenarioFiles();
  const scs = files.map(f => { let sc; try { sc = JSON.parse(readFileSync(f, 'utf8')); } catch (e) { throw new Error(`场景文件 ${f} 不是合法 JSON：${e.message}`); } sc.file = f; sc.name = sc.name || basename(f, '.json'); return sc; });
  for (const sc of scs) expand(sc.steps); // 先展开一遍，步骤库写错尽早报
  try { await fetch(opt.base + '/', { cache: 'no-store' }); } catch { console.error(`${opt.base} 访问不了：先 node tools/playtest/serve.mjs start`); process.exit(1); }
  const d = new Date(), p2 = n => String(n).padStart(2, '0');
  const stamp = `${d.getFullYear()}${p2(d.getMonth() + 1)}${p2(d.getDate())}-${p2(d.getHours())}${p2(d.getMinutes())}${p2(d.getSeconds())}`;
  const runDir = join(opt.out, 'runs', stamp); mkdirSync(runDir, { recursive: true });
  // 场景自己写了 sizes 的不受 --sizes 限制（快速档下取它自己列的最小一档）
  const queue = []; for (const sc of scs) for (const size of sizesOf(sc)) queue.push([sc, size]);
  const QUICK = opt.quick ? `【快速档：每个场景只跑 ${SIZES[0]}（自带分辨率的场景只跑它列的最小一档），不是三档全量，不能作推送依据】` : '';
  const t0 = Date.now(); const quit = await launch(); const results = [];
  console.log(`${QUICK}跑 ${scs.length} 个场景 × 分辨率 = ${queue.length} 个任务，并发 ${opt.jobs}，结果目录 ${runDir}`);
  try {
    await Promise.all(Array.from({ length: Math.min(opt.jobs, queue.length) }, async () => {
      while (queue.length) {
        const [sc, size] = queue.shift(); const r = await new Job(sc, size, runDir).run(); results.push(r);
        const e = r.issues.filter(i => i.sev === 'error').length, w = r.issues.length - e;
        console.log(`${r.ok ? '通过' : '失败'}  ${sc.name} @${size}  ${(r.ms / 1000).toFixed(1)}s  步骤 ${r.steps.filter(s => s.ok).length}/${r.steps.length}  问题 ${e} 错 ${w} 警${r.failed ? '\n      ' + r.failed : ''}`);
      }
    }));
  } finally { await quit(); }
  results.sort((a, b) => a.scenario.localeCompare(b.scenario) || a.size.localeCompare(b.size, undefined, { numeric: true }));
  const total = Date.now() - t0;
  const summary = { base: opt.base, startedAt: stamp, quick: !!opt.quick, concurrency: opt.jobs, totalMs: total, jobs: results.length, passed: results.filter(r => r.ok).length, results };
  writeFileSync(join(runDir, 'results.json'), JSON.stringify(summary, null, 1));
  // 给人／代理看的摘要（快速档在第一行开头标明，免得被当成全量）
  const lines = [`${QUICK}试玩场景回归 ${stamp}  ${opt.base}  并发 ${opt.jobs}  用时 ${(total / 1000).toFixed(1)} 秒  通过 ${summary.passed}/${summary.jobs}`, ''];
  for (const r of results) {
    lines.push(`${r.ok ? '✔' : '✘'} ${r.scenario} @${r.size}  ${(r.ms / 1000).toFixed(1)}s`);
    if (r.failed) lines.push(`    失败：${r.failed}`);
    for (const i of r.issues) lines.push(`    [${i.sev === 'error' ? '错' : '警'}] ${i.kind}：${i.detail}${i.firstStep > 0 ? `（首见第 ${i.firstStep} 步${i.count > 1 ? '，共 ' + i.count + ' 次' : ''}）` : ''}`);
  }
  writeFileSync(join(runDir, 'summary.txt'), lines.join('\n') + '\n');
  console.log('\n' + lines.join('\n'));
  console.log(`\n结果：${join(runDir, 'results.json')}`);
  if (QUICK) console.log(QUICK);
  process.exitCode = summary.passed === summary.jobs ? 0 : 1;
}
main().catch(e => { console.error('失败：' + (e.stack || e.message)); process.exit(1); });
