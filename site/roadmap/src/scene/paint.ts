import * as THREE from 'three';

/** The same colours as the CSS variables in styles.css, spelled for a canvas. */
export const ink = '#0f1b2b';
export const paper = '#fbf8ef';
export const soft = '#41506a';
export const rule = '#c9d1dd';
export const done = '#1f6b4f';
const SCALE = 2;

const cache = new Map<string, THREE.CanvasTexture>();

function surface(key: string, width: number, height: number, paint: (ctx: CanvasRenderingContext2D, w: number, h: number) => void) {
  const hit = cache.get(key);
  if (hit) return hit;
  const canvas = document.createElement('canvas');
  canvas.width = width * SCALE;
  canvas.height = height * SCALE;
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('no 2d canvas');
  ctx.scale(SCALE, SCALE);
  paint(ctx, width, height);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 4;
  cache.set(key, texture);
  return texture;
}

function wrap(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string[] {
  const words = text.split(/\s+/);
  const lines: string[] = [];
  let line = '';
  for (const word of words) {
    const next = line ? `${line} ${word}` : word;
    if (ctx.measureText(next).width > maxWidth && line) {
      lines.push(line);
      line = word;
    } else {
      line = next;
    }
  }
  if (line) lines.push(line);
  return lines;
}

/**
 * A signpost board: the eyebrow, the title and the stop's short sign line, all in sentence case. The
 * title shrinks to fit, and the sign line sits under it in two lines at most.
 */
export function signTexture(eyebrow: string, title: string, line = '') {
  return surface(`sign:${eyebrow}:${title}:${line}`, 320, 260, (ctx, w, h) => {
    ctx.fillStyle = paper;
    ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 6;
    ctx.strokeRect(5, 5, w - 10, h - 10);
    ctx.fillStyle = done;
    ctx.font = '700 16px Geist, system-ui, sans-serif';
    ctx.fillText(eyebrow, 24, 46);
    ctx.fillStyle = soft;
    ctx.font = '400 16px Geist, system-ui, sans-serif';
    const sub = line ? wrap(ctx, line, w - 48).slice(0, 2) : [];
    const subTop = h - 56 - (sub.length - 1) * 21;
    sub.forEach((text, i) => ctx.fillText(text, 24, subTop + i * 21));
    ctx.fillStyle = ink;
    const room = (sub.length ? subTop - 26 : h - 56) - 86;
    let size = 30;
    let lines: string[] = [];
    for (; size > 16; size -= 2) {
      ctx.font = `600 ${size}px Fraunces, Georgia, serif`;
      lines = wrap(ctx, title, w - 48);
      if (lines.length * (size + 6) <= room + 6) break;
    }
    lines.forEach((text, i) => ctx.fillText(text, 24, 86 + i * (size + 6)));
    ctx.fillStyle = rule;
    ctx.fillRect(24, h - 40, w - 48, 3);
  });
}

/** A milestone board: the chunk, its count, and the bar that count draws. */
export function boardTexture(eyebrow: string, title: string, count: string, ratio: number) {
  return surface(`board:${eyebrow}:${title}:${count}`, 340, 176, (ctx, w, h) => {
    ctx.fillStyle = paper;
    ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 5;
    ctx.strokeRect(4, 4, w - 8, h - 8);
    ctx.fillStyle = soft;
    ctx.font = '700 12px Geist, system-ui, sans-serif';
    ctx.letterSpacing = '2px';
    ctx.fillText(eyebrow.toUpperCase(), 20, 36);
    ctx.letterSpacing = '0px';
    ctx.fillStyle = ink;
    ctx.font = '600 24px Fraunces, Georgia, serif';
    wrap(ctx, title, w - 130).slice(0, 3).forEach((line, i) => ctx.fillText(line, 20, 68 + i * 27));
    ctx.fillStyle = count === '—' ? soft : done;
    ctx.font = '700 22px Geist, system-ui, sans-serif';
    ctx.textAlign = 'right';
    ctx.fillText(count, w - 20, 44);
    ctx.textAlign = 'left';
    ctx.fillStyle = rule;
    ctx.fillRect(20, h - 24, w - 40, 8);
    ctx.fillStyle = done;
    ctx.fillRect(20, h - 24, (w - 40) * Math.min(1, Math.max(0, ratio)), 8);
  });
}

/** A ticket plate: filled means Done, outlined means still open. */
export function plateTexture(id: string, isDone: boolean) {
  return surface(`plate:${id}:${isDone}`, 132, 54, (ctx, w, h) => {
    if (isDone) {
      ctx.fillStyle = done;
      ctx.fillRect(0, 0, w, h);
      ctx.fillStyle = paper;
    } else {
      ctx.fillStyle = paper;
      ctx.fillRect(0, 0, w, h);
      ctx.setLineDash([6, 5]);
      ctx.strokeStyle = soft;
      ctx.lineWidth = 3;
      ctx.strokeRect(3, 3, w - 6, h - 6);
      ctx.setLineDash([]);
      ctx.fillStyle = ink;
    }
    ctx.font = '700 25px Geist, system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(id, w / 2, h / 2 + 1);
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
  });
}

/** The finish banner: the destination's title, with its date line under it, on the dark ink ground. */
export function archTexture(title: string, line: string) {
  return surface(`arch:${title}:${line}`, 512, 128, (ctx, w, h) => {
    ctx.fillStyle = ink;
    ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = done;
    ctx.lineWidth = 4;
    ctx.strokeRect(6, 6, w - 12, h - 12);
    ctx.fillStyle = paper;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.font = '600 40px Fraunces, Georgia, serif';
    ctx.fillText(title, w / 2, 50, w - 40);
    ctx.font = '400 24px Geist, system-ui, sans-serif';
    ctx.fillStyle = rule;
    ctx.fillText(line, w / 2, 96, w - 40);
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
  });
}

/** The sky the road runs into: the page's own wash, so the scene has depth instead of a cut-out. */
export function skyTexture() {
  return surface('sky', 32, 256, (ctx, w, h) => {
    const wash = ctx.createLinearGradient(0, 0, 0, h);
    wash.addColorStop(0, '#dde8e6');
    wash.addColorStop(0.42, '#eef1e6');
    wash.addColorStop(0.7, '#ece4cf');
    wash.addColorStop(1, '#d7d1bf');
    ctx.fillStyle = wash;
    ctx.fillRect(0, 0, w, h);
  });
}

/** The plain under the road: lit near the road, quieter at the edges, so the ground has depth. */
export function groundTexture() {
  return surface('ground', 256, 256, (ctx, w, h) => {
    const wash = ctx.createRadialGradient(w * 0.5, h * 0.6, w * 0.04, w * 0.5, h * 0.5, w * 0.6);
    wash.addColorStop(0, '#f2edde');
    wash.addColorStop(0.5, '#e8e2d1');
    wash.addColorStop(1, '#d3cdbc');
    ctx.fillStyle = wash;
    ctx.fillRect(0, 0, w, h);
  });
}
