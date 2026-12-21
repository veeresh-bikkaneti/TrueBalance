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

/** A signpost board: eyebrow, title, and a quiet rule under it. */
export function signTexture(eyebrow: string, title: string) {
  return surface(`sign:${eyebrow}:${title}`, 320, 200, (ctx, w, h) => {
    ctx.fillStyle = paper;
    ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 6;
    ctx.strokeRect(5, 5, w - 10, h - 10);
    ctx.fillStyle = done;
    ctx.font = '700 13px "Geist Mono", ui-monospace, monospace';
    ctx.letterSpacing = '2px';
    ctx.fillText(eyebrow.toUpperCase(), 24, 44);
    ctx.letterSpacing = '0px';
    ctx.fillStyle = ink;
    ctx.font = '600 30px Fraunces, Georgia, serif';
    const lines = wrap(ctx, title, w - 48).slice(0, 3);
    lines.forEach((line, i) => ctx.fillText(line, 24, 92 + i * 36));
    ctx.fillStyle = rule;
    ctx.fillRect(24, h - 34, w - 48, 3);
  });
}

/** A milestone board: the chunk, its count, and the bar that count draws. */
export function boardTexture(eyebrow: string, title: string, count: string, ratio: number) {
  return surface(`board:${eyebrow}:${title}:${count}`, 340, 150, (ctx, w, h) => {
    ctx.fillStyle = paper;
    ctx.fillRect(0, 0, w, h);
    ctx.strokeStyle = ink;
    ctx.lineWidth = 5;
    ctx.strokeRect(4, 4, w - 8, h - 8);
    ctx.fillStyle = soft;
    ctx.font = '700 12px "Geist Mono", ui-monospace, monospace';
    ctx.letterSpacing = '2px';
    ctx.fillText(eyebrow.toUpperCase(), 20, 36);
    ctx.letterSpacing = '0px';
    ctx.fillStyle = ink;
    ctx.font = '600 24px Fraunces, Georgia, serif';
    wrap(ctx, title, w - 130).slice(0, 3).forEach((line, i) => ctx.fillText(line, 20, 70 + i * 28));
    ctx.fillStyle = count === '—' ? soft : done;
    ctx.font = '700 22px "Geist Mono", ui-monospace, monospace';
    ctx.textAlign = 'right';
    ctx.fillText(count, w - 20, 44);
    ctx.textAlign = 'left';
    ctx.fillStyle = rule;
    ctx.fillRect(20, h - 32, w - 40, 8);
    ctx.fillStyle = done;
    ctx.fillRect(20, h - 32, (w - 40) * Math.min(1, Math.max(0, ratio)), 8);
  });
}

/** A ticket plate: filled means Done, outlined means still open. */
export function plateTexture(id: string, isDone: boolean) {
  return surface(`plate:${id}:${isDone}`, 110, 46, (ctx, w, h) => {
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
    ctx.font = '700 20px "Geist Mono", ui-monospace, monospace';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(id, w / 2, h / 2 + 1);
    ctx.textAlign = 'left';
    ctx.textBaseline = 'alphabetic';
  });
}
