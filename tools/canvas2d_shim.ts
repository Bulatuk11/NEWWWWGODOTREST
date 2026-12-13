import zlib from 'zlib';

// Pure-TypeScript PNG encoder + Canvas2D software shim for Node.js procedural PBR & GLB export.

const CRC_TABLE = new Uint32Array(256);
for (let i = 0; i < 256; i++) {
  let c = i;
  for (let k = 0; k < 8; k++) c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
  CRC_TABLE[i] = c >>> 0;
}

function crc32(buf: Uint8Array): number {
  let crc = 0xffffffff;
  for (let i = 0; i < buf.length; i++) crc = CRC_TABLE[(crc ^ buf[i]) & 0xff] ^ (crc >>> 8);
  return (crc ^ 0xffffffff) >>> 0;
}

function pngChunk(type: string, data: Uint8Array): Buffer {
  const len = data.length;
  const out = Buffer.alloc(12 + len);
  out.writeUInt32BE(len, 0);
  out.write(type, 4, 4, 'ascii');
  Buffer.from(data).copy(out, 8);
  const crc = crc32(out.subarray(4, 8 + len));
  out.writeUInt32BE(crc, 8 + len);
  return out;
}

export function encodeRgbaPng(width: number, height: number, rgba: Uint8ClampedArray): Buffer {
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = 6; // RGBA
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;

  const stride = width * 4;
  const raw = Buffer.alloc(height * (1 + stride));
  for (let y = 0; y < height; y++) {
    const rowOff = y * (1 + stride);
    raw[rowOff] = 0; // filter None
    Buffer.from(rgba.buffer, rgba.byteOffset + y * stride, stride).copy(raw, rowOff + 1);
  }

  const idat = zlib.deflateSync(raw, { level: 6 });
  return Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    pngChunk('IHDR', ihdr),
    pngChunk('IDAT', idat),
    pngChunk('IEND', Buffer.alloc(0)),
  ]);
}

type RGBA = [number, number, number, number];

function parseCssColor(input: string): RGBA {
  const s = (input || '#000000').trim().toLowerCase();
  if (s.startsWith('#')) {
    const hex = s.slice(1);
    if (hex.length === 3) {
      return [
        parseInt(hex[0] + hex[0], 16),
        parseInt(hex[1] + hex[1], 16),
        parseInt(hex[2] + hex[2], 16),
        255,
      ];
    }
    if (hex.length === 6) {
      return [
        parseInt(hex.slice(0, 2), 16),
        parseInt(hex.slice(2, 4), 16),
        parseInt(hex.slice(4, 6), 16),
        255,
      ];
    }
    if (hex.length === 8) {
      return [
        parseInt(hex.slice(0, 2), 16),
        parseInt(hex.slice(2, 4), 16),
        parseInt(hex.slice(4, 6), 16),
        parseInt(hex.slice(6, 8), 16),
      ];
    }
  }
  const m = s.match(/rgba?\(\s*([\d.]+)\s*,\s*([\d.]+)\s*,\s*([\d.]+)(?:\s*,\s*([\d.]+))?\s*\)/);
  if (m) {
    return [
      Math.max(0, Math.min(255, Math.round(Number(m[1])))),
      Math.max(0, Math.min(255, Math.round(Number(m[2])))),
      Math.max(0, Math.min(255, Math.round(Number(m[3])))),
      m[4] !== undefined ? Math.max(0, Math.min(255, Math.round(Number(m[4]) * 255))) : 255,
    ];
  }
  if (s === 'white') return [255, 255, 255, 255];
  if (s === 'black') return [0, 0, 0, 255];
  if (s === 'transparent') return [0, 0, 0, 0];
  return [128, 128, 128, 255];
}

class SoftwareGradient {
  public stops: { offset: number; color: RGBA }[] = [];
  constructor(
    public kind: 'linear' | 'radial',
    public p0: number,
    public p1: number,
    public p2: number,
    public p3: number,
    public p4 = 0,
    public p5 = 0,
  ) {}
  addColorStop(offset: number, color: string) {
    this.stops.push({ offset, color: parseCssColor(color) });
    this.stops.sort((a, b) => a.offset - b.offset);
  }
  sample(x: number, y: number): RGBA {
    if (this.stops.length === 0) return [0, 0, 0, 255];
    let t = 0;
    if (this.kind === 'linear') {
      const dx = this.p2 - this.p0;
      const dy = this.p3 - this.p1;
      const lenSq = dx * dx + dy * dy;
      t = lenSq > 0 ? ((x - this.p0) * dx + (y - this.p1) * dy) / lenSq : 0;
    } else {
      const d = Math.hypot(x - this.p3, y - this.p4);
      const span = Math.max(0.001, this.p5 - this.p2);
      t = (d - this.p2) / span;
    }
    t = Math.max(0, Math.min(1, t));
    if (t <= this.stops[0].offset) return this.stops[0].color;
    for (let i = 0; i < this.stops.length - 1; i++) {
      const a = this.stops[i];
      const b = this.stops[i + 1];
      if (t <= b.offset) {
        const f = b.offset > a.offset ? (t - a.offset) / (b.offset - a.offset) : 0;
        return [
          Math.round(a.color[0] + (b.color[0] - a.color[0]) * f),
          Math.round(a.color[1] + (b.color[1] - a.color[1]) * f),
          Math.round(a.color[2] + (b.color[2] - a.color[2]) * f),
          Math.round(a.color[3] + (b.color[3] - a.color[3]) * f),
        ];
      }
    }
    return this.stops[this.stops.length - 1].color;
  }
}

interface Pt { x: number; y: number }

export class SoftwareContext2D {
  public fillStyle: string | SoftwareGradient = '#000000';
  public strokeStyle: string | SoftwareGradient = '#000000';
  public lineWidth = 1;
  public lineCap = 'butt';
  public lineJoin = 'miter';
  public globalAlpha = 1;
  public font = '16px sans-serif';
  public textAlign = 'left';
  public textBaseline = 'alphabetic';

  private data: Uint8ClampedArray;
  private path: Pt[][] = [];
  private curSub: Pt[] = [];
  private stack: { fillStyle: any; strokeStyle: any; lineWidth: number; globalAlpha: number; tx: number; ty: number; sx: number; sy: number }[] = [];
  private tx = 0;
  private ty = 0;
  private sx = 1;
  private sy = 1;

  constructor(public readonly width: number, public readonly height: number, data?: Uint8ClampedArray) {
    this.data = data ?? new Uint8ClampedArray(width * height * 4);
  }

  public getBuffer(): Uint8ClampedArray {
    return this.data;
  }

  save() {
    this.stack.push({
      fillStyle: this.fillStyle,
      strokeStyle: this.strokeStyle,
      lineWidth: this.lineWidth,
      globalAlpha: this.globalAlpha,
      tx: this.tx,
      ty: this.ty,
      sx: this.sx,
      sy: this.sy,
    });
  }

  restore() {
    const s = this.stack.pop();
    if (!s) return;
    this.fillStyle = s.fillStyle;
    this.strokeStyle = s.strokeStyle;
    this.lineWidth = s.lineWidth;
    this.globalAlpha = s.globalAlpha;
    this.tx = s.tx;
    this.ty = s.ty;
    this.sx = s.sx;
    this.sy = s.sy;
  }

  translate(x: number, y: number) { this.tx += x * this.sx; this.ty += y * this.sy; }
  scale(x: number, y: number) { this.sx *= x; this.sy *= y; }
  rotate(_rad: number) { /* minimal no-op for texture signs */ }

  private xform(x: number, y: number): Pt {
    return { x: x * this.sx + this.tx, y: y * this.sy + this.ty };
  }

  private blendPixel(x: number, y: number, c: RGBA) {
    const ix = Math.floor(x);
    const iy = Math.floor(y);
    if (ix < 0 || ix >= this.width || iy < 0 || iy >= this.height) return;
    const a = (c[3] / 255) * this.globalAlpha;
    if (a <= 0) return;
    const idx = (iy * this.width + ix) * 4;
    if (a >= 0.999) {
      this.data[idx] = c[0];
      this.data[idx + 1] = c[1];
      this.data[idx + 2] = c[2];
      this.data[idx + 3] = 255;
      return;
    }
    const inv = 1 - a;
    this.data[idx] = Math.round(c[0] * a + this.data[idx] * inv);
    this.data[idx + 1] = Math.round(c[1] * a + this.data[idx + 1] * inv);
    this.data[idx + 2] = Math.round(c[2] * a + this.data[idx + 2] * inv);
    this.data[idx + 3] = Math.min(255, Math.round(this.data[idx + 3] + a * (255 - this.data[idx + 3])));
  }

  private sampleStyle(style: string | SoftwareGradient, x: number, y: number): RGBA {
    if (typeof style === 'string') return parseCssColor(style);
    return style.sample(x, y);
  }

  clearRect(x: number, y: number, w: number, h: number) {
    const x0 = Math.max(0, Math.floor(x));
    const y0 = Math.max(0, Math.floor(y));
    const x1 = Math.min(this.width, Math.ceil(x + w));
    const y1 = Math.min(this.height, Math.ceil(y + h));
    for (let py = y0; py < y1; py++) {
      for (let px = x0; px < x1; px++) {
        const idx = (py * this.width + px) * 4;
        this.data[idx] = 0;
        this.data[idx + 1] = 0;
        this.data[idx + 2] = 0;
        this.data[idx + 3] = 0;
      }
    }
  }

  fillRect(x: number, y: number, w: number, h: number) {
    const p0 = this.xform(x, y);
    const p1 = this.xform(x + w, y + h);
    const x0 = Math.max(0, Math.floor(Math.min(p0.x, p1.x)));
    const y0 = Math.max(0, Math.floor(Math.min(p0.y, p1.y)));
    const x1 = Math.min(this.width, Math.ceil(Math.max(p0.x, p1.x)));
    const y1 = Math.min(this.height, Math.ceil(Math.max(p0.y, p1.y)));
    if (typeof this.fillStyle === 'string') {
      const c = parseCssColor(this.fillStyle);
      for (let py = y0; py < y1; py++) {
        for (let px = x0; px < x1; px++) this.blendPixel(px, py, c);
      }
    } else {
      for (let py = y0; py < y1; py++) {
        for (let px = x0; px < x1; px++) this.blendPixel(px, py, this.fillStyle.sample(px, py));
      }
    }
  }

  strokeRect(x: number, y: number, w: number, h: number) {
    this.beginPath();
    this.moveTo(x, y);
    this.lineTo(x + w, y);
    this.lineTo(x + w, y + h);
    this.lineTo(x, y + h);
    this.closePath();
    this.stroke();
  }

  fillText(_text: string, _x: number, _y: number) {
    // Text labels are skipped in software rasterizer; geometry/UVs remain intact.
  }

  strokeText(_text: string, _x: number, _y: number) {}

  beginPath() {
    this.path = [];
    this.curSub = [];
  }

  moveTo(x: number, y: number) {
    if (this.curSub.length > 0) this.path.push(this.curSub);
    this.curSub = [this.xform(x, y)];
  }

  lineTo(x: number, y: number) {
    const p = this.xform(x, y);
    if (this.curSub.length === 0) this.curSub.push(p);
    else this.curSub.push(p);
  }

  quadraticCurveTo(cx: number, cy: number, x: number, y: number) {
    const p0 = this.curSub[this.curSub.length - 1] ?? this.xform(cx, cy);
    const p1 = this.xform(cx, cy);
    const p2 = this.xform(x, y);
    for (let i = 1; i <= 8; i++) {
      const t = i / 8;
      const u = 1 - t;
      this.curSub.push({
        x: u * u * p0.x + 2 * u * t * p1.x + t * t * p2.x,
        y: u * u * p0.y + 2 * u * t * p1.y + t * t * p2.y,
      });
    }
  }

  bezierCurveTo(c1x: number, c1y: number, c2x: number, c2y: number, x: number, y: number) {
    const p0 = this.curSub[this.curSub.length - 1] ?? this.xform(c1x, c1y);
    const p1 = this.xform(c1x, c1y);
    const p2 = this.xform(c2x, c2y);
    const p3 = this.xform(x, y);
    for (let i = 1; i <= 10; i++) {
      const t = i / 10;
      const u = 1 - t;
      this.curSub.push({
        x: u * u * u * p0.x + 3 * u * u * t * p1.x + 3 * u * t * t * p2.x + t * t * t * p3.x,
        y: u * u * u * p0.y + 3 * u * u * t * p1.y + 3 * u * t * t * p2.y + t * t * t * p3.y,
      });
    }
  }

  arc(x: number, y: number, r: number, startAngle: number, endAngle: number, ccw = false) {
    const steps = Math.max(8, Math.ceil((Math.abs(endAngle - startAngle) / (Math.PI * 2)) * 24));
    let a0 = startAngle;
    let a1 = endAngle;
    if (ccw && a1 > a0) a1 -= Math.PI * 2;
    else if (!ccw && a1 < a0) a1 += Math.PI * 2;
    for (let i = 0; i <= steps; i++) {
      const a = a0 + ((a1 - a0) * i) / steps;
      const p = this.xform(x + Math.cos(a) * r, y + Math.sin(a) * r);
      this.curSub.push(p);
    }
  }

  ellipse(x: number, y: number, rx: number, ry: number, rot: number, startAngle: number, endAngle: number) {
    const steps = 20;
    const cosR = Math.cos(rot);
    const sinR = Math.sin(rot);
    for (let i = 0; i <= steps; i++) {
      const a = startAngle + ((endAngle - startAngle) * i) / steps;
      const lx = Math.cos(a) * rx;
      const ly = Math.sin(a) * ry;
      this.curSub.push(this.xform(x + lx * cosR - ly * sinR, y + lx * sinR + ly * cosR));
    }
  }

  closePath() {
    if (this.curSub.length > 1) this.curSub.push({ ...this.curSub[0] });
  }

  private drawThickSegment(a: Pt, b: Pt, halfW: number, style: string | SoftwareGradient) {
    const dx = b.x - a.x;
    const dy = b.y - a.y;
    const steps = Math.max(1, Math.ceil(Math.hypot(dx, dy)));
    const r = Math.max(0.5, halfW);
    const rSq = r * r;
    const rCeil = Math.ceil(r);
    for (let i = 0; i <= steps; i++) {
      const t = i / steps;
      const cx = a.x + dx * t;
      const cy = a.y + dy * t;
      for (let oy = -rCeil; oy <= rCeil; oy++) {
        for (let ox = -rCeil; ox <= rCeil; ox++) {
          if (ox * ox + oy * oy <= rSq + 0.25) {
            const px = Math.round(cx + ox);
            const py = Math.round(cy + oy);
            this.blendPixel(px, py, this.sampleStyle(style, px, py));
          }
        }
      }
    }
  }

  stroke() {
    const subs = this.curSub.length > 0 ? [...this.path, this.curSub] : this.path;
    const halfW = this.lineWidth * 0.5;
    for (const sub of subs) {
      for (let i = 0; i < sub.length - 1; i++) {
        this.drawThickSegment(sub[i], sub[i + 1], halfW, this.strokeStyle);
      }
    }
  }

  fill() {
    const subs = this.curSub.length > 0 ? [...this.path, this.curSub] : this.path;
    for (const sub of subs) {
      if (sub.length < 3) continue;
      let minX = this.width, minY = this.height, maxX = 0, maxY = 0;
      for (const p of sub) {
        if (p.x < minX) minX = p.x;
        if (p.y < minY) minY = p.y;
        if (p.x > maxX) maxX = p.x;
        if (p.y > maxY) maxY = p.y;
      }
      const x0 = Math.max(0, Math.floor(minX));
      const y0 = Math.max(0, Math.floor(minY));
      const x1 = Math.min(this.width - 1, Math.ceil(maxX));
      const y1 = Math.min(this.height - 1, Math.ceil(maxY));
      for (let py = y0; py <= y1; py++) {
        const nodes: number[] = [];
        for (let i = 0, j = sub.length - 1; i < sub.length; j = i++) {
          const pi = sub[i], pj = sub[j];
          if ((pi.y < py + 0.5 && pj.y >= py + 0.5) || (pj.y < py + 0.5 && pi.y >= py + 0.5)) {
            nodes.push(pi.x + ((py + 0.5 - pi.y) / (pj.y - pi.y)) * (pj.x - pi.x));
          }
        }
        nodes.sort((a, b) => a - b);
        for (let i = 0; i < nodes.length - 1; i += 2) {
          const sx = Math.max(x0, Math.floor(nodes[i]));
          const ex = Math.min(x1, Math.ceil(nodes[i + 1]));
          for (let px = sx; px <= ex; px++) {
            this.blendPixel(px, py, this.sampleStyle(this.fillStyle, px, py));
          }
        }
      }
    }
  }

  createLinearGradient(x0: number, y0: number, x1: number, y1: number) {
    return new SoftwareGradient('linear', x0, y0, x1, y1);
  }

  createRadialGradient(x0: number, y0: number, r0: number, x1: number, y1: number, r1: number) {
    return new SoftwareGradient('radial', x0, y0, r0, x1, y1, r1);
  }

  createImageData(w: number, h: number) {
    return { width: w, height: h, data: new Uint8ClampedArray(w * h * 4) };
  }

  getImageData(x: number, y: number, w: number, h: number) {
    const out = new Uint8ClampedArray(w * h * 4);
    for (let row = 0; row < h; row++) {
      const sy = Math.max(0, Math.min(this.height - 1, Math.floor(y + row)));
      for (let col = 0; col < w; col++) {
        const sx = Math.max(0, Math.min(this.width - 1, Math.floor(x + col)));
        const srcIdx = (sy * this.width + sx) * 4;
        const dstIdx = (row * w + col) * 4;
        out[dstIdx] = this.data[srcIdx];
        out[dstIdx + 1] = this.data[srcIdx + 1];
        out[dstIdx + 2] = this.data[srcIdx + 2];
        out[dstIdx + 3] = this.data[srcIdx + 3];
      }
    }
    return { width: w, height: h, data: out };
  }

  setLineDash(_segments: number[]) {}

  drawImage(img: any, dx = 0, dy = 0, dw?: number, dh?: number) {
    if (!img) return;
    let srcData: Uint8ClampedArray | null = null;
    let sw = img.width || 0;
    let sh = img.height || 0;
    if (img instanceof SoftwareCanvas) {
      srcData = img.getContext('2d')!.getBuffer();
    } else if (img.data instanceof Uint8ClampedArray) {
      srcData = img.data;
    }
    if (!srcData || sw <= 0 || sh <= 0) return;
    const tw = Math.max(1, Math.round(dw ?? sw));
    const th = Math.max(1, Math.round(dh ?? sh));
    for (let y = 0; y < th; y++) {
      const sy = Math.min(sh - 1, Math.floor((y * sh) / th));
      for (let x = 0; x < tw; x++) {
        const sx = Math.min(sw - 1, Math.floor((x * sw) / tw));
        const sIdx = (sy * sw + sx) * 4;
        this.blendPixel(dx + x, dy + y, [srcData[sIdx], srcData[sIdx + 1], srcData[sIdx + 2], srcData[sIdx + 3]]);
      }
    }
  }

  putImageData(img: { width: number; height: number; data: Uint8ClampedArray }, dx: number, dy: number) {
    for (let row = 0; row < img.height; row++) {
      const ty = Math.floor(dy + row);
      if (ty < 0 || ty >= this.height) continue;
      for (let col = 0; col < img.width; col++) {
        const tx = Math.floor(dx + col);
        if (tx < 0 || tx >= this.width) continue;
        const sIdx = (row * img.width + col) * 4;
        const dIdx = (ty * this.width + tx) * 4;
        this.data[dIdx] = img.data[sIdx];
        this.data[dIdx + 1] = img.data[sIdx + 1];
        this.data[dIdx + 2] = img.data[sIdx + 2];
        this.data[dIdx + 3] = img.data[sIdx + 3];
      }
    }
  }
}

export class SoftwareCanvas {
  public width = 256;
  public height = 256;
  private ctx2d: SoftwareContext2D | null = null;

  getContext(type: string): SoftwareContext2D | null {
    if (type !== '2d') return null;
    if (!this.ctx2d || this.ctx2d.width !== this.width || this.ctx2d.height !== this.height) {
      this.ctx2d = new SoftwareContext2D(this.width, this.height);
    }
    return this.ctx2d;
  }

  toPngBuffer(): Buffer {
    const ctx = this.getContext('2d')!;
    return encodeRgbaPng(this.width, this.height, ctx.getBuffer());
  }

  toBlob(callback: (blob: Blob | null) => void, mime = 'image/png') {
    const buf = this.toPngBuffer();
    callback(new Blob([buf], { type: mime }));
  }

  toDataURL(mime = 'image/png'): string {
    const b64 = this.toPngBuffer().toString('base64');
    return `data:${mime};base64,${b64}`;
  }
}

export class SoftwareImageData {
  public readonly width: number;
  public readonly height: number;
  public readonly data: Uint8ClampedArray;
  constructor(dataOrWidth: Uint8ClampedArray | number, widthOrHeight: number, maybeHeight?: number) {
    if (typeof dataOrWidth === 'number') {
      this.width = dataOrWidth;
      this.height = widthOrHeight;
      this.data = new Uint8ClampedArray(this.width * this.height * 4);
    } else {
      this.data = dataOrWidth;
      this.width = widthOrHeight;
      this.height = maybeHeight ?? Math.floor(dataOrWidth.length / (4 * widthOrHeight));
    }
  }
}

export function installDomShims() {
  if (typeof (globalThis as any).document === 'undefined') {
    (globalThis as any).document = {
      createElement: (tag: string) => {
        if (tag === 'canvas') return new SoftwareCanvas();
        return {};
      },
    };
  }
  if (typeof (globalThis as any).HTMLCanvasElement === 'undefined') {
    (globalThis as any).HTMLCanvasElement = SoftwareCanvas;
  }
  if (typeof (globalThis as any).ImageData === 'undefined') {
    (globalThis as any).ImageData = SoftwareImageData;
  }
  if (typeof (globalThis as any).FileReader === 'undefined') {
    (globalThis as any).FileReader = class {
      result: any = null;
      onloadend: any = null;
      onload: any = null;
      readAsArrayBuffer(blob: Blob) {
        blob.arrayBuffer().then((buf) => {
          this.result = buf;
          this.onloadend?.({ target: this });
          this.onload?.({ target: this });
        });
      }
      readAsDataURL(blob: Blob) {
        blob.arrayBuffer().then((buf) => {
          this.result = `data:${blob.type || 'application/octet-stream'};base64,${Buffer.from(buf).toString('base64')}`;
          this.onloadend?.({ target: this });
          this.onload?.({ target: this });
        });
      }
    };
  }
}
