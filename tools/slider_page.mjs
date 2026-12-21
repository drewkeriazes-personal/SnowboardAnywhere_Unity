// A drag slider of two stills, one over the other, for the compare pages (gpu_round.mjs, forest_check.mjs): SLIDER_CSS in
// the page's style, slider() per pair, SLIDER_SCRIPT once at the end of the body. Drag it, or focus it and use the arrows.

const ENTITIES = { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' };
export const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ENTITIES[c]);

/** The slider of `left` over `right` (image paths relative to the page), then the two side by side under it. */
export function slider(left, right, leftLabel, rightLabel) {
  return `<div class="slider" tabindex="0"><img src="${esc(right)}" alt="${esc(rightLabel)}">`
    + `<div class="top"><img src="${esc(left)}" alt="${esc(leftLabel)}"></div>`
    + `<div class="bar"></div><span class="l">${esc(leftLabel)}</span><span class="r">${esc(rightLabel)}</span></div>`
    + `<div class="pair"><figure><img src="${esc(left)}"><figcaption>${esc(leftLabel)}</figcaption></figure>`
    + `<figure><img src="${esc(right)}"><figcaption>${esc(rightLabel)}</figcaption></figure></div>`;
}

export const SLIDER_CSS = `.slider{position:relative;display:inline-block;max-width:100%;cursor:ew-resize;user-select:none;outline:none}
.slider img{display:block;max-width:100%}.slider .top{position:absolute;inset:0;width:50%;overflow:hidden}
.slider .top img{max-width:none;height:100%}.slider .bar{position:absolute;top:0;bottom:0;left:50%;width:2px;background:#fff}
.slider span{position:absolute;top:6px;padding:2px 6px;background:#000a}.slider .l{left:6px}.slider .r{right:6px}
.pair{display:flex;gap:8px}.pair figure{margin:0;flex:1}.pair img,.solo{width:100%}`;

export const SLIDER_SCRIPT = `for (const s of document.querySelectorAll('.slider')) {
  const top = s.querySelector('.top'), bar = s.querySelector('.bar'), img = top.querySelector('img');
  let f = 0.5;
  const set = (v) => {
    f = Math.min(1, Math.max(0, v));
    top.style.width = bar.style.left = (f * 100) + '%';
    img.style.width = s.clientWidth + 'px';
  };
  const at = (e) => set((e.clientX - s.getBoundingClientRect().left) / s.clientWidth);
  s.addEventListener('pointerdown', (e) => { s.setPointerCapture(e.pointerId); at(e); });
  s.addEventListener('pointermove', (e) => { if (e.buttons) at(e); });
  s.addEventListener('keydown', (e) => { if (e.key === 'ArrowLeft') set(f - 0.05); if (e.key === 'ArrowRight') set(f + 0.05); });
  addEventListener('resize', () => set(f));
  s.querySelector('img').addEventListener('load', () => set(f));
  set(f);
}`;
