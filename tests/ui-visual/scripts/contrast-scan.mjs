// Shared in-page contrast scan (WCAG 1.4.3 text + 1.4.11 non-text). Used by theme-check.mjs (Tabler pages) and app-contrast.mjs (Ad Astra's own pages over CDP).
// The function is serialised into the page by Playwright, so it must stay self-contained (no imports, no outer variables).
// Runs inside the page: returns text elements whose contrast is below the threshold.
export function scanContrast({ normalMin, largeMin, nonTextMin }) {
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 1;
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  const toRGBA = (css) => {              // any CSS color (oklch, color-mix, rgb…) → [r,g,b,a] in sRGB
    ctx.clearRect(0, 0, 1, 1);
    ctx.fillStyle = '#000';
    ctx.fillStyle = css;
    ctx.fillRect(0, 0, 1, 1);
    const [r, g, b, a] = ctx.getImageData(0, 0, 1, 1).data;
    return [r, g, b, a / 255];
  };
  const over = (top, bottom) => {        // composite top (with alpha) over an opaque bottom
    const a = top[3];
    return [top[0] * a + bottom[0] * (1 - a), top[1] * a + bottom[1] * (1 - a), top[2] * a + bottom[2] * (1 - a), 1];
  };
  const lum = ([r, g, b]) => {
    const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; };
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
  };
  const ratio = (a, b) => { const [hi, lo] = [lum(a), lum(b)].sort((x, y) => y - x); return (hi + 0.05) / (lo + 0.05); };

  const bgOf = (el) => {                 // effective opaque background: composite ancestors' backgrounds
    const chain = [];
    for (let n = el; n; n = n.parentElement) chain.push(n);
    let bg = toRGBA(getComputedStyle(document.documentElement).getPropertyValue('--tblr-body-bg') || '#fff');
    bg = bg[3] === 1 ? bg : [255, 255, 255, 1];
    for (const n of chain.reverse()) {
      const c = toRGBA(getComputedStyle(n).backgroundColor);
      if (c[3] > 0) bg = over(c, bg);
    }
    return bg;
  };

  const failures = [];
  let checked = 0;
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  const seen = new Set();
  for (let t = walker.nextNode(); t; t = walker.nextNode()) {
    const text = t.nodeValue.trim();
    const el = t.parentElement;
    if (!text || !el || seen.has(el)) continue;
    const tag = el.tagName;
    if (['SCRIPT', 'STYLE', 'NOSCRIPT', 'OPTION'].includes(tag)) continue;
    const cs = getComputedStyle(el);
    const rect = el.getBoundingClientRect();
    if (cs.visibility === 'hidden' || cs.display === 'none' || rect.width < 2 || rect.height < 2) continue;
    if (rect.bottom < 0 || rect.top > document.documentElement.scrollHeight) continue;
    if (el.closest('[aria-hidden="true"], [disabled], .disabled, .offcanvas:not(.show), .modal:not(.show), .dropdown-menu:not(.show), .tblr-banner')) continue;
    let opacity = 1;
    for (let n = el; n; n = n.parentElement) opacity *= parseFloat(getComputedStyle(n).opacity);
    if (opacity < 0.05) continue;
    seen.add(el);
    let fg = toRGBA(cs.color);
    const bg = bgOf(el);
    fg = over([fg[0], fg[1], fg[2], fg[3] * opacity], bg);
    const size = parseFloat(cs.fontSize);
    const bold = parseInt(cs.fontWeight, 10) >= 700;
    const large = size >= 24 || (size >= 18.66 && bold);
    const need = large ? largeMin : normalMin;
    const r = ratio(fg, bg);
    checked++;
    if (r < need) {
      // Tabler's demo palette (btn-yellow, text-red, bg-azure-lt …) is not used by Ad Astra: the UI uses
      // semantic colours only (primary, secondary, success, warning, danger, info). Such failures are
      // reported separately and do not fail the check.
      const PALETTE = /(?:^|\s)(?:btn|badge|bg|text|alert|status|avatar|btn-outline|btn-ghost)-(?:red|green|blue|azure|indigo|purple|pink|orange|yellow|lime|teal|cyan|facebook|twitter|google|youtube|vimeo|dribbble|github|instagram|pinterest|vk|rss|flickr|bitbucket|tabler|x|light|dark|white)(?:-lt|-fg)?(?:\s|$)/;
      let classes = '';
      for (let n = el, i = 0; n && i < 4; n = n.parentElement, i++) classes += ' ' + (typeof n.className === 'string' ? n.className : '');
      failures.push({
        palette: PALETTE.test(classes),
        el: `${tag.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/).slice(0, 3).join('.') : ''}`,
        text: text.slice(0, 40), ratio: Math.round(r * 100) / 100, need,
        fg: `rgb(${fg.slice(0, 3).map(Math.round)})`, bg: `rgb(${bg.slice(0, 3).map(Math.round)})`,
      });
    }
  }

  // ---- Non-text contrast (WCAG 2.1 SC 1.4.11, threshold nonTextMin = 3:1) ----------------------
  // (a) boundaries of form controls, (b) icons, (c) the keyboard focus indicator.
  const nonText = [];
  let nonTextChecked = 0;
  const live = (el) => {
    const cs = getComputedStyle(el), r = el.getBoundingClientRect();
    if (cs.visibility === 'hidden' || cs.display === 'none' || r.width < 4 || r.height < 4) return null;
    if (cs.clip !== 'auto' || cs.clipPath !== 'none' && el.matches('.btn-check, .form-selectgroup-input')) return null;   // visually-hidden inputs: the visible control is their label
    if (el.closest('[aria-hidden="true"], [disabled], .disabled, .offcanvas:not(.show), .modal:not(.show), .dropdown-menu:not(.show), .tblr-banner')) return null;
    let o = 1;
    for (let n = el; n; n = n.parentElement) o *= parseFloat(getComputedStyle(n).opacity);
    return o < 0.05 ? null : { cs, o };
  };
  const label = (el) => `${el.tagName.toLowerCase()}${typeof el.className === 'string' && el.className ? '.' + el.className.trim().split(/\s+/).slice(0, 3).join('.') : ''}`;
  const addNT = (kind, el, r, detail) => { nonTextChecked++; if (r < nonTextMin) nonText.push({ kind, el: label(el), ratio: Math.round(r * 100) / 100, need: nonTextMin, detail }); };
  const parentBg = (el) => bgOf(el.parentElement || el);

  for (const el of document.querySelectorAll('input:not([type=hidden]), select, textarea, .form-check-input, .form-selectgroup-input + *')) {
    const v = live(el); if (!v) continue;
    const pbg = parentBg(el);
    const border = parseFloat(v.cs.borderTopWidth) > 0 ? over(toRGBA(v.cs.borderTopColor), pbg) : null;
    const fill = over(toRGBA(v.cs.backgroundColor), pbg);
    if (el.matches('.form-range') || el.matches('.otp-rendered .otp-input')) continue;   // slider: track checked in Phase 2; OTP: real input is hidden behind separately drawn boxes   // slider: the track is checked as part of the component in Phase 2
    let best = Math.max(border ? ratio(border, pbg) : 0, ratio(fill, pbg));
    // Some inputs sit inside a bordered wrapper (Tom Select, input groups): the wrapper draws the boundary.
    for (let n = el.parentElement, i = 0; best < nonTextMin && n && i < 3; n = n.parentElement, i++) {
      const w = getComputedStyle(n), wbg = bgOf(n.parentElement || n);
      const wb = parseFloat(w.borderTopWidth) > 0 ? ratio(over(toRGBA(w.borderTopColor), wbg), wbg) : 0;
      best = Math.max(best, wb, ratio(over(toRGBA(w.backgroundColor), wbg), wbg));
    }
    addNT('control boundary', el, best, `border ${border ? ratio(border, pbg).toFixed(2) : 'none'}, fill ${ratio(fill, pbg).toFixed(2)}`);
  }
  for (const el of document.querySelectorAll('svg.icon')) {
    const v = live(el); if (!v) continue;
    if (/(?:^|\s)(?:text|btn|badge|bg)-(?:red|green|blue|azure|indigo|purple|pink|orange|yellow|lime|teal|cyan|facebook|twitter|google|youtube|github|x|white)(?:-lt|-fg)?(?:\s|$)/.test(el.closest('[class]')?.className + ' ' + (el.getAttribute('class') || ''))) continue;
    const bg = bgOf(el);
    const fg = toRGBA(v.cs.color);
    addNT('icon', el, ratio(over([fg[0], fg[1], fg[2], fg[3] * v.o], bg), bg), '');
  }
  const focusables = [...document.querySelectorAll('input:not([type=hidden]):not([type=checkbox]):not([type=radio]), select, textarea, button, a.btn, .form-check-input')].filter((e) => live(e)).slice(0, 8);
  for (const el of focusables) {
    try { el.focus({ focusVisible: true }); } catch { el.focus(); }
    const cs = getComputedStyle(el), pbg = parentBg(el);
    const colours = [];
    if (cs.outlineStyle !== 'none' && parseFloat(cs.outlineWidth) > 0) colours.push(toRGBA(cs.outlineColor));
    const m = cs.boxShadow.match(/(rgba?\([^)]*\)|color\([^)]*\)|oklch\([^)]*\)|#[0-9a-f]{3,8})\s+(-?\d+(?:\.\d+)?)px\s+(-?\d+(?:\.\d+)?)px\s+(\d+(?:\.\d+)?)px\s+(\d+(?:\.\d+)?)px/);
    if (m && cs.boxShadow !== 'none') colours.push(toRGBA(m[1]));
    colours.push(toRGBA(cs.borderTopColor));      // a focus style that changes the border colour counts too
    const best = Math.max(...colours.map((c) => ratio(over(c, pbg), pbg)));
    addNT('focus indicator', el, best, `outline ${cs.outlineStyle} ${cs.outlineWidth}, shadow ${cs.boxShadow.slice(0, 50)}`);
    el.blur();
  }
  return { checked, failures, nonText, nonTextChecked };
}

