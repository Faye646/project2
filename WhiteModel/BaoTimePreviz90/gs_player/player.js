// 《包子时间》可选视角 · real-time Gaussian splat player.
// One 3D scene of Gaussians (b9_gs_export.py → b9_gs_pack.py). The shop is fixed; what moves has a matrix per frame;
// flour, steam and soup are written frame by frame. The story runs on the sound's clock; the eye is yours.
'use strict';
const M = GS_META, S = GS_SIDE, FPS = M.fps, NF = M.nf, TITLE = M.title, END = 90;
const $ = id => document.getElementById(id);
const stage = $('stage'), cv = $('gl'), ov = $('ov'), ox = ov.getContext('2d'), snd = $('snd');
const VIEWS = ['film', 'bun', 'chef', 'free'];

// ------------------------------------------------------------------ small maths
const clamp = (x, a = 0, b = 1) => x < a ? a : x > b ? b : x;
const smooth = x => { x = clamp(x); return x * x * (3 - 2 * x); };
const lerp = (a, b, u) => a + (b - a) * u;
const ramp = (t, a, b) => b > a ? smooth((t - a) / (b - a)) : +(t >= a);
const win = (t, a, b, fin = .15, fout) => { fout = fout === undefined ? fin : fout; return Math.min(ramp(t, a - fin, a), 1 - ramp(t, b, b + fout)); };
const env = (t, a, b, fin = .15, fout = .2) => (t <= a || t >= b) ? 0 : smooth((t - a) / Math.max(fin, 1e-6)) * smooth((b - t) / Math.max(fout, 1e-6));
const backOut = (x, s = 2.2) => { x = clamp(x) - 1; return 1 + x * x * ((s + 1) * x + s); };
const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const mul = (a, s) => [a[0] * s, a[1] * s, a[2] * s];
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const norm = a => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };
const mix3 = (a, b, u) => [lerp(a[0], b[0], u), lerp(a[1], b[1], u), lerp(a[2], b[2], u)];

// ------------------------------------------------------------------ the data
function decode() {
  const parts = GS_CHUNKS, total = M.bytes, out = new Uint8Array(total + 8);
  let k = 0;
  for (const p of parts) { const s = atob(p); for (let i = 0; i < s.length; i++) out[k++] = s.charCodeAt(i); }
  return out.buffer;
}
const BUF = decode();
window.GS_CHUNKS = null;
const T = { uint16: Uint16Array, int8: Int8Array, uint8: Uint8Array, float32: Float32Array, uint32: Uint32Array, float16: Uint16Array, int64: BigInt64Array };
function arr(name) { const [off, len, dt] = M.index[name]; const C = T[dt]; return new C(BUF, off, len / C.BYTES_PER_ELEMENT); }
const HALF = new Float32Array(65536);
(() => { for (let h = 0; h < 65536; h++) { const s = h & 0x8000 ? -1 : 1, e = (h >> 10) & 31, f = h & 1023;
  HALF[h] = e === 0 ? s * 5.960464477539063e-8 * f : e === 31 ? (f ? NaN : s * Infinity) : s * Math.pow(2, e - 15) * (1 + f / 1024); } })();

const N = M.n, NB = M.nblobmax + 8, NT = N + NB, TW = 2048, TH = Math.ceil(NT / TW);
const nobj = M.nobj, BLOB_OBJ = nobj;                 // the blobs use one more (identity) matrix
const qpos = arr('pos'), oid = arr('obj'), quat = arr('quat'), sigh = arr('sig'), col = arr('col'), mat = arr('mat'), nrm = arr('nrm');
const LO = M.lo, HI = M.hi;
// textures: A pos+obj, B cov xx xy xz yy, C cov yz zz mat kind, D colour+opacity, E normal
const tA = new Float32Array(TW * TH * 4), tB = new Float32Array(TW * TH * 4), tC = new Float32Array(TW * TH * 4);
const tD = new Uint8Array(TW * TH * 4), tE = new Uint8Array(TW * TH * 4);
const localPos = new Float32Array(NT * 3), objOf = new Uint16Array(NT);
for (let i = 0; i < N; i++) {
  const o = oid[i], lo = LO[o], hi = HI[o];
  const x = lo[0] + qpos[3 * i] / 65535 * (hi[0] - lo[0]), y = lo[1] + qpos[3 * i + 1] / 65535 * (hi[1] - lo[1]), z = lo[2] + qpos[3 * i + 2] / 65535 * (hi[2] - lo[2]);
  localPos[3 * i] = x; localPos[3 * i + 1] = y; localPos[3 * i + 2] = z; objOf[i] = o;
  tA[4 * i] = x; tA[4 * i + 1] = y; tA[4 * i + 2] = z; tA[4 * i + 3] = o;
  let w = quat[4 * i] / 127, qx = quat[4 * i + 1] / 127, qy = quat[4 * i + 2] / 127, qz = quat[4 * i + 3] / 127;
  const ql = Math.hypot(w, qx, qy, qz) || 1; w /= ql; qx /= ql; qy /= ql; qz /= ql;
  const r = [1 - 2 * (qy * qy + qz * qz), 2 * (qx * qy - w * qz), 2 * (qx * qz + w * qy),
             2 * (qx * qy + w * qz), 1 - 2 * (qx * qx + qz * qz), 2 * (qy * qz - w * qx),
             2 * (qx * qz - w * qy), 2 * (qy * qz + w * qx), 1 - 2 * (qx * qx + qy * qy)];
  const s0 = HALF[sigh[3 * i]], s1 = HALF[sigh[3 * i + 1]], s2 = HALF[sigh[3 * i + 2]];
  const m0 = [r[0] * s0, r[1] * s1, r[2] * s2], m1 = [r[3] * s0, r[4] * s1, r[5] * s2], m2 = [r[6] * s0, r[7] * s1, r[8] * s2];
  tB[4 * i] = dot(m0, m0); tB[4 * i + 1] = dot(m0, m1); tB[4 * i + 2] = dot(m0, m2); tB[4 * i + 3] = dot(m1, m1);
  tC[4 * i] = dot(m1, m2); tC[4 * i + 1] = dot(m2, m2); tC[4 * i + 2] = mat[i]; tC[4 * i + 3] = o === 0 ? 0 : 1;
  tD[4 * i] = col[3 * i]; tD[4 * i + 1] = col[3 * i + 1]; tD[4 * i + 2] = col[3 * i + 2]; tD[4 * i + 3] = o === 0 ? 245 : 250;
  tE[4 * i] = nrm[3 * i] + 128; tE[4 * i + 1] = nrm[3 * i + 1] + 128; tE[4 * i + 2] = nrm[3 * i + 2] + 128; tE[4 * i + 3] = 255;
}
for (let i = N; i < NT; i++) { objOf[i] = BLOB_OBJ; tA[4 * i + 3] = BLOB_OBJ; tC[4 * i + 3] = 2; }

// matrices: hold each object's last key
const nd = M.ndyn, MAT = new Float32Array(NF * nd * 12);
{ const kn = arr('mkeyn'), kf = arr('mkeyf'), km = arr('mkeym'); let p = 0;
  for (let j = 0; j < nd; j++) { for (let k = 0; k < kn[j]; k++) { const f0 = kf[p + k], f1 = k + 1 < kn[j] ? kf[p + k + 1] : NF;
      for (let f = f0; f < f1; f++) MAT.set(km.subarray((p + k) * 12, (p + k) * 12 + 12), (f * nd + j) * 12); }
    p += kn[j]; } }
const nmat = M.mats.length, MAT0 = arr('mat0'), MATANIM = arr('matanim'), MATCOL = arr('matcol');
const BOFF = arr('boff'), BLOBS = arr('blobs'), CAMS = arr('cams'), ANCH = arr('anch'), FZC = arr('fz'), SWEAT = arr('sweat');
const SUN = M.sun, SKY = M.sky.map(c => c <= .0031308 ? 12.92 * c : 1.055 * Math.pow(c, 1 / 2.4) - .055);
// who an eye must not see
const HIDE = M.hide;   // [obj, view, t0, t1]

// ------------------------------------------------------------------ WebGL
const gl = cv.getContext('webgl2', { antialias: false, premultipliedAlpha: false, alpha: false, preserveDrawingBuffer: true, powerPreference: 'high-performance' });
if (!gl) { $('load').innerHTML = '<div>WebGL 2 is needed 需要支持 WebGL 2 的浏览器（Edge / Chrome）</div>'; throw new Error('no webgl2'); }
gl.getExtension('EXT_color_buffer_float');
function tex(fmt, ifmt, type, data, w, h) {
  const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t);
  gl.texImage2D(gl.TEXTURE_2D, 0, ifmt, w, h, 0, fmt, type, data);
  for (const p of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, p, gl.NEAREST);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  return t;
}
const TX = {
  A: tex(gl.RGBA, gl.RGBA32F, gl.FLOAT, tA, TW, TH), B: tex(gl.RGBA, gl.RGBA32F, gl.FLOAT, tB, TW, TH), C: tex(gl.RGBA, gl.RGBA32F, gl.FLOAT, tC, TW, TH),
  D: tex(gl.RGBA, gl.RGBA8, gl.UNSIGNED_BYTE, tD, TW, TH), E: tex(gl.RGBA, gl.RGBA8, gl.UNSIGNED_BYTE, tE, TW, TH),
  M: tex(gl.RGBA, gl.RGBA32F, gl.FLOAT, new Float32Array((nobj + 1) * 3 * 4), (nobj + 1) * 3, 1),
  L: tex(gl.RGBA, gl.RGBA8, gl.UNSIGNED_BYTE, new Uint8Array(nmat * 2 * 4), nmat * 2, 1),
};
const VS = `#version 300 es
precision highp float; precision highp int; precision highp sampler2D;
layout(location=0) in vec2 corner; layout(location=1) in uint idx;
uniform sampler2D tA, tB, tC, tD, tE, tM, tL;
uniform mat3 W; uniform vec3 Wt; uniform vec2 focal, vp; uniform vec3 sun, campos; uniform float fz, time, near;
out vec4 vCol; out vec2 vPos;
ivec2 at(uint i) { return ivec2(int(i & 2047u), int(i >> 11u)); }
void main() {
  ivec2 q = at(idx);
  vec4 a = texelFetch(tA, q, 0), b = texelFetch(tB, q, 0), c = texelFetch(tC, q, 0), d = texelFetch(tD, q, 0);
  int o = int(a.w + .5), kind = int(c.w + .5);
  vec4 r0 = texelFetch(tM, ivec2(o * 3, 0), 0), r1 = texelFetch(tM, ivec2(o * 3 + 1, 0), 0), r2 = texelFetch(tM, ivec2(o * 3 + 2, 0), 0);
  mat3 R = mat3(r0.x, r1.x, r2.x, r0.y, r1.y, r2.y, r0.z, r1.z, r2.z);
  if (abs(determinant(R)) < 1e-14) { gl_Position = vec4(0., 0., 2., 1.); return; }
  vec3 pw = R * a.xyz + vec3(r0.w, r1.w, r2.w);
  mat3 Sg = mat3(b.x, b.y, b.z, b.y, b.w, c.x, b.z, c.x, c.y);
  mat3 Sw = R * Sg * transpose(R);
  float h = fract(sin(float(idx) * 12.9898) * 43758.5453);
  if (kind == 0 && fz > 0.) {               // time stops: the shop loosens into paint
    float g = 1. + .55 * fz; Sw *= g * g; Sw += mat3(1.) * (fz * .00012);
    pw += fz * .007 * vec3(sin(1.3 * time + h * 6.28), cos(1.1 * time + h * 6.28), .6 * sin(.9 * time + h * 6.28));
  }
  vec3 pv = W * pw + Wt;                     // camera space: x right, y down, z forward
  if (pv.z < near) { gl_Position = vec4(0., 0., 2., 1.); return; }
  float z = pv.z;
  mat3 J = mat3(focal.x / z, 0., 0., 0., focal.y / z, 0., -focal.x * pv.x / (z * z), -focal.y * pv.y / (z * z), 0.);
  mat3 Tm = J * W;
  mat3 cov = Tm * Sw * transpose(Tm);
  float cxx = cov[0][0] + .3, cxy = cov[0][1], cyy = cov[1][1] + .3;
  float mid = .5 * (cxx + cyy), rad = length(vec2(.5 * (cxx - cyy), cxy));
  float l1 = mid + rad, l2 = max(mid - rad, .1);
  if (l1 > 4.0e5) { gl_Position = vec4(0., 0., 2., 1.); return; }   // a splat right on the lens
  vec2 dir = normalize(vec2(cxy, l1 - cxx) + vec2(1e-9, 0.));
  vec2 ax1 = min(sqrt(2. * l1), 1400.) * dir, ax2 = min(sqrt(2. * l2), 1400.) * vec2(dir.y, -dir.x);
  vec2 cpx = vec2(focal.x * pv.x / z, focal.y * pv.y / z);
  vec2 off = corner.x * ax1 + corner.y * ax2;
  vec2 ndc = (cpx + off) / (.5 * vp);
  gl_Position = vec4(ndc.x, -ndc.y, 0., 1.);
  vPos = corner;
  vec3 colr = d.rgb;
  if (kind == 1) {                          // what moves: toon light from the sun, worked out here
    int m = int(c.z + .5);
    vec3 lit = texelFetch(tL, ivec2(m * 2, 0), 0).rgb, sh = texelFetch(tL, ivec2(m * 2 + 1, 0), 0).rgb;
    vec3 nl = texelFetch(tE, q, 0).rgb * 2. - 1.;
    vec3 nw = normalize(R * nl);
    float lam = abs(dot(nw, -sun));
    if (nw.z > .6) lam = .85;
    float k = clamp((lam - .25) / .4, 0., 1.);
    colr = mix(sh, lit, k) * (d.r * 2.);
  }
  float alpha = d.a * smoothstep(near, near * 4. + .02, z);
  vCol = vec4(colr, alpha);
}`;
const FS = `#version 300 es
precision highp float;
in vec4 vCol; in vec2 vPos; out vec4 frag;
void main() {
  float A = -dot(vPos, vPos);
  if (A < -4.) discard;
  float B = exp(A) * vCol.a;
  if (B < 1. / 255.) discard;
  frag = vec4(vCol.rgb * B, B);
}`;
function prog(vs, fs) {
  const p = gl.createProgram();
  for (const [t, s] of [[gl.VERTEX_SHADER, vs], [gl.FRAGMENT_SHADER, fs]]) {
    const sh = gl.createShader(t); gl.shaderSource(sh, s); gl.compileShader(sh);
    if (!gl.getShaderParameter(sh, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(sh));
    gl.attachShader(p, sh);
  }
  gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p));
  return p;
}
const P = prog(VS, FS); gl.useProgram(P);
const U = n => gl.getUniformLocation(P, n);
['tA', 'tB', 'tC', 'tD', 'tE', 'tM', 'tL'].forEach((n, i) => { gl.uniform1i(U(n), i); gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, TX[n[1]]); });
const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
const qb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, qb);
gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-2, -2, 2, -2, 2, 2, -2, 2]), gl.STATIC_DRAW);
gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
const ib = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, ib);
gl.bufferData(gl.ARRAY_BUFFER, new Uint32Array(NT), gl.DYNAMIC_DRAW);
gl.enableVertexAttribArray(1); gl.vertexAttribIPointer(1, 1, gl.UNSIGNED_INT, 0, 0); gl.vertexAttribDivisor(1, 1);
const eb = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, eb);
gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array([0, 1, 2, 0, 2, 3]), gl.STATIC_DRAW);
gl.disable(gl.DEPTH_TEST); gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
let drawCount = 0;

// ------------------------------------------------------------------ sorting, off the main thread
const WORKER = `
let P, O, n, keys, cnt, out;
onmessage = e => {
  const d = e.data;
  if (d.init) { P = d.pos; O = d.obj; n = d.n; keys = new Uint32Array(n); out = new Uint32Array(n); cnt = new Uint32Array(65536); return; }
  const Mx = d.mats, c = d.cam, f = d.fwd, near = d.near, bl = d.blobs, nb = d.nb, hid = d.hidden;
  if (nb) P.set(bl.subarray(0, nb * 3), d.blob0 * 3);
  let m = 0, zmin = 1e9, zmax = -1e9;
  const depth = new Float32Array(n), id = new Uint32Array(n);
  const total = d.blob0 + nb;
  for (let i = 0; i < total; i++) {
    const o = O[i];
    if (hid[o]) continue;
    let x = P[3 * i], y = P[3 * i + 1], z = P[3 * i + 2];
    if (o !== 0) { const b = o * 12; const X = Mx[b] * x + Mx[b + 1] * y + Mx[b + 2] * z + Mx[b + 3], Y = Mx[b + 4] * x + Mx[b + 5] * y + Mx[b + 6] * z + Mx[b + 7], Z = Mx[b + 8] * x + Mx[b + 9] * y + Mx[b + 10] * z + Mx[b + 11]; x = X; y = Y; z = Z; }
    const dz = (x - c[0]) * f[0] + (y - c[1]) * f[1] + (z - c[2]) * f[2];
    if (dz < near) continue;
    depth[m] = dz; id[m] = i; m++;
    if (dz < zmin) zmin = dz; if (dz > zmax) zmax = dz;
  }
  cnt.fill(0);
  const lzmin = Math.log(zmin), sc = 65535 / Math.max(Math.log(zmax) - lzmin, 1e-6);
  for (let i = 0; i < m; i++) { const k = 65535 - Math.min(65535, (Math.log(depth[i]) - lzmin) * sc | 0); keys[i] = k; cnt[k]++; }
  for (let i = 1; i < 65536; i++) cnt[i] += cnt[i - 1];
  for (let i = m - 1; i >= 0; i--) out[--cnt[keys[i]]] = id[i];
  const res = out.slice(0, m);
  postMessage({ idx: res, m, tag: d.tag }, [res.buffer]);
};`;
const worker = new Worker(URL.createObjectURL(new Blob([WORKER], { type: 'text/javascript' })));
worker.postMessage({ init: true, pos: localPos, obj: objOf, n: NT });
let sorting = false, sortStamp = 0;
let recResolve = null;
worker.onmessage = e => {
  sorting = false;
  gl.bindBuffer(gl.ARRAY_BUFFER, ib); gl.bufferSubData(gl.ARRAY_BUFFER, 0, e.data.idx); drawCount = e.data.m;
  if (recResolve) { const r = recResolve; recResolve = null; r(); }
};

// ------------------------------------------------------------------ the frame's state
function frameAt(t) { const x = clamp(t * FPS, 0, NF - 1.001); const f = Math.floor(x); return [f, x - f]; }
function camOf(view, t) {
  const v = VIEWS.indexOf(view), [f, u] = frameAt(t);
  const a = CAMS.subarray((v * NF + f) * 10, (v * NF + f) * 10 + 10), b = CAMS.subarray((v * NF + f + 1) * 10, (v * NF + f + 1) * 10 + 10);
  const cut = Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]) > .5 || Math.hypot(a[3] - b[3], a[4] - b[4], a[5] - b[5]) > 1.5;
  const w = cut ? 0 : u, g = i => lerp(a[i], b[i], w);
  return { pos: [g(0), g(1), g(2)], aim: [g(3), g(4), g(5)], up: norm([g(6), g(7), g(8)]), lens: g(9), clip: M.clip[view] };
}
const matsNow = new Float32Array((nobj + 1) * 12), hidden = new Uint8Array(nobj + 1);
function matricesAt(t, view) {
  const [f, u] = frameAt(t);
  matsNow.fill(0); matsNow.set([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0], 0); matsNow.set([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0], BLOB_OBJ * 12);
  for (let j = 0; j < nd; j++) {
    const a = (f * nd + j) * 12, b = ((f + 1) * nd + j) * 12, o = (j + 1) * 12;
    let big = false;
    for (let k = 0; k < 12; k++) if (Math.abs(MAT[a + k] - MAT[b + k]) > .4) big = true;    // a jump (a cut, a pop): no blend
    for (let k = 0; k < 12; k++) matsNow[o + k] = big ? MAT[a + k] : lerp(MAT[a + k], MAT[b + k], u);
  }
  hidden.fill(0);
  for (const [o, v, t0, t1] of HIDE) if (v === view && t >= t0 && t < t1) hidden[o] = 1;
  for (let o = 0; o <= nobj; o++) if (hidden[o]) matsNow.fill(0, o * 12, o * 12 + 12);
  const tm = new Float32Array((nobj + 1) * 12);       // as texture rows (each row = 4 floats)
  tm.set(matsNow);
  gl.activeTexture(gl.TEXTURE5); gl.bindTexture(gl.TEXTURE_2D, TX.M);
  gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, (nobj + 1) * 3, 1, gl.RGBA, gl.FLOAT, tm);
  // materials (flour on the chef, the bun going grey)
  const L = new Uint8Array(nmat * 8);
  for (let m = 0; m < nmat; m++) for (let s = 0; s < 2; s++) for (let c = 0; c < 3; c++) L[(m * 2 + s) * 4 + c] = MAT0[(m * 2 + s) * 3 + c];
  const na = MATANIM.length, fr = Math.round(clamp(t * FPS, 0, NF - 1));
  for (let k = 0; k < na; k++) { const m = MATANIM[k]; for (let s = 0; s < 2; s++) for (let c = 0; c < 3; c++) L[(m * 2 + s) * 4 + c] = MATCOL[((fr * na + k) * 2 + s) * 3 + c]; }
  for (let i = 3; i < L.length; i += 4) L[i] = 255;
  gl.activeTexture(gl.TEXTURE6); gl.bindTexture(gl.TEXTURE_2D, TX.L);
  gl.texSubImage2D(gl.TEXTURE_2D, 0, 0, 0, nmat * 2, 1, gl.RGBA, gl.UNSIGNED_BYTE, L);
}
let blobFrame = -1, blobN = 0;
const blobPos = new Float32Array(NB * 3);
function blobsAt(t) {
  const f = Math.round(clamp(t * FPS, 0, NF - 1));
  if (f === blobFrame) return;
  blobFrame = f;
  const a = BOFF[f], b = BOFF[f + 1], n = Math.min(b - a, NB);
  blobN = n;
  if (!n) return;
  const A = new Float32Array(n * 4), Bc = new Float32Array(n * 4), Cc = new Float32Array(n * 4), D = new Uint8Array(n * 4);
  for (let i = 0; i < n; i++) {
    const r = (a + i) * 11, g = k => HALF[BLOBS[r + k]];
    const x = g(0), y = g(1), z = g(2);
    blobPos[3 * i] = x; blobPos[3 * i + 1] = y; blobPos[3 * i + 2] = z;
    A[4 * i] = x; A[4 * i + 1] = y; A[4 * i + 2] = z; A[4 * i + 3] = BLOB_OBJ;
    const sx = g(3) * .5, sy = g(4) * .5, sz = g(5) * .5;
    Bc[4 * i] = sx * sx; Bc[4 * i + 3] = sy * sy; Cc[4 * i + 1] = sz * sz; Cc[4 * i + 3] = 2;
    D[4 * i] = clamp(g(7)) * 255; D[4 * i + 1] = clamp(g(8)) * 255; D[4 * i + 2] = clamp(g(9)) * 255; D[4 * i + 3] = clamp(g(6)) * 235;
  }
  // blob slots start at N: write whole rows from there (N may not start a row: write the span texel by texel rows)
  writeSpan(TX.A, gl.FLOAT, A, 4); writeSpan(TX.B, gl.FLOAT, Bc, 4); writeSpan(TX.C, gl.FLOAT, Cc, 4); writeSpan(TX.D, gl.UNSIGNED_BYTE, D, 4);
}
function writeSpan(t, type, data, comps) {
  gl.activeTexture(gl.TEXTURE7); gl.bindTexture(gl.TEXTURE_2D, t);
  let i = 0, p = N;
  const n = data.length / comps;
  while (i < n) {
    const x = p % TW, y = (p / TW) | 0, w = Math.min(TW - x, n - i);
    gl.texSubImage2D(gl.TEXTURE_2D, 0, x, y, w, 1, gl.RGBA, type, data.subarray(i * comps, (i + w) * comps));
    i += w; p += w;
  }
}

// ------------------------------------------------------------------ the eye
let REC = null;                                    // recording: the clock is the film's, frame by frame
const clk = () => REC ? REC.t * 1000 : performance.now();
let view = 'film', fly = null;                     // fly: {from cam, t0}: from one eye to the other through the scene
const free = { user: false, yaw: 0, pitch: .3, dist: 2.2, target: null, follow: true, pan: [0, 0, 0] };
function bunAt(t) { const f = Math.round(clamp(t * FPS, 0, NF - 1)); return [ANCH[f * 9 + 3], ANCH[f * 9 + 4], ANCH[f * 9 + 5] - .08]; }
let tgtSmooth = null;
function freeCam(t) {
  if (!free.user) return camOf('free', t);
  const b = bunAt(t);
  tgtSmooth = tgtSmooth ? mix3(tgtSmooth, b, .08) : b;
  const tg = add(free.follow ? tgtSmooth : free.target, free.pan);
  const cp = Math.cos(free.pitch);
  const pos = add(tg, [free.dist * cp * Math.cos(free.yaw), free.dist * cp * Math.sin(free.yaw), free.dist * Math.sin(free.pitch)]);
  return { pos, aim: tg, up: [0, 0, 1], lens: 26, clip: .012 };
}
function eyeOf(v, t) { return v === 'free' ? freeCam(t) : camOf(v, t); }
function currentCam(t) {
  let c = eyeOf(view, t);
  if (fly) {
    const u = (clk() - fly.t0) / 650;
    if (u >= 1) fly = null;
    else {
      const k = smooth(u), a = fly.from;
      // through the air: rise a little on the way
      const lift = Math.sin(Math.PI * k) * Math.min(.6, .25 * Math.hypot(...sub(a.pos, c.pos)));
      c = { pos: add(mix3(a.pos, c.pos, k), [0, 0, lift]), aim: mix3(a.aim, c.aim, k), up: norm(mix3(a.up, c.up, k)), lens: lerp(a.lens, c.lens, k), clip: Math.min(a.clip, c.clip) };
    }
  }
  return c;
}
let lastCam = null;
function setView(v, viaFly = true) {
  if (v === view) return;
  if (viaFly && lastCam && !(v === 'chef' && chefBlank(now())) && !(view === 'chef' && chefBlank(now()))) fly = { from: lastCam, t0: clk() };
  if (v === 'free' && !free.user) tgtSmooth = null;
  view = v;
  document.querySelectorAll('#bar button').forEach(b => b.setAttribute('aria-pressed', b.dataset.v === v));
  stage.classList.toggle('free', v === 'free');
}
const chefBlank = t => t > 55.85 && t < 73.0;

// ------------------------------------------------------------------ clock: the sound is the master
let playing = false, tPaused = 0;
const now = () => playing ? snd.currentTime : tPaused;
function play() { if (snd.ended || snd.currentTime >= END - .05) snd.currentTime = 0; snd.play(); playing = true; $('go').hidden = true; $('pp').textContent = '❚❚'; }
function pause() { tPaused = snd.currentTime; snd.pause(); playing = false; $('pp').textContent = '▶'; }
function seekTo(t) { t = clamp(t, 0, END - .01); snd.currentTime = t; tPaused = t; blobFrame = -1; }
snd.onended = () => { playing = false; tPaused = END; $('pp').textContent = '▶'; $('go').hidden = false; };

// ------------------------------------------------------------------ draw
function resize() {
  const r = stage.getBoundingClientRect(), dpr = Math.min(devicePixelRatio || 1, 1.5);
  const w = Math.round(r.width * dpr), h = Math.round(r.height * dpr);
  if (cv.width !== w || cv.height !== h) { cv.width = w; cv.height = h; }
}
function viewMatrix(c) {
  const f = norm(sub(c.aim, c.pos));
  let r = cross(f, c.up); if (Math.hypot(...r) < 1e-6) r = cross(f, [0, 1, 0]); r = norm(r);
  const d = cross(f, r);                         // down
  const Wm = [r[0], d[0], f[0], r[1], d[1], f[1], r[2], d[2], f[2]];   // column-major mat3 with rows r, d, f
  const Wt = [-dot(r, c.pos), -dot(d, c.pos), -dot(f, c.pos)];
  return { Wm, Wt, f };
}
let fpsT = performance.now(), fpsN = 0;
function frameSetup(t) {
  resize();
  const c = currentCam(t); lastCam = c;
  const blank = view === 'chef' && chefBlank(t) && !fly, st = { c, blank, t };
  if (blank || t >= TITLE) return st;
  matricesAt(t, fly ? 'free' : view);
  blobsAt(t);
  const V = viewMatrix(c), fx = c.lens / M.sensor * cv.width;
  gl.useProgram(P);
  gl.uniformMatrix3fv(U('W'), false, V.Wm); gl.uniform3fv(U('Wt'), V.Wt);
  gl.uniform2f(U('focal'), fx, fx); gl.uniform2f(U('vp'), cv.width, cv.height);
  gl.uniform3fv(U('sun'), SUN); gl.uniform3fv(U('campos'), c.pos);
  const [f] = frameAt(t);
  gl.uniform1f(U('fz'), FZC[f]); gl.uniform1f(U('time'), t); gl.uniform1f(U('near'), Math.max(c.clip, .02));
  st.msg = { mats: matsNow.slice(), cam: c.pos, fwd: V.f, near: Math.max(c.clip, .02), blobs: blobPos.slice(0, blobN * 3), nb: blobN, blob0: N,
             hidden: hidden.slice(), tag: ++sortStamp };
  return st;
}
function frameDraw(st) {
  const t = st.t;
  gl.viewport(0, 0, cv.width, cv.height);
  if (t >= TITLE) { gl.clearColor(...S.paper.map(c => c / 255), 1); gl.clear(gl.COLOR_BUFFER_BIT); overlay(t, null); return; }
  gl.clearColor(SKY[0], SKY[1], SKY[2], 1); gl.clear(gl.COLOR_BUFFER_BIT);
  if (!st.blank && drawCount) { gl.bindVertexArray(vao); gl.drawElementsInstanced(gl.TRIANGLES, 6, gl.UNSIGNED_SHORT, 0, drawCount); }
  overlay(t, st.blank ? null : st.c);
}
function render() {
  requestAnimationFrame(render);
  if (REC) return;
  const t = now();
  $('seek').value = t; $('clock').textContent = fmt(t) + ' / 1:30';
  const st = frameSetup(t);
  if (st.msg && !sorting) { sorting = true; worker.postMessage(st.msg); }
  frameDraw(st);
  fpsN++;
  if (performance.now() - fpsT > 1000) { $('stats').textContent = fpsN + ' fps · ' + drawCount + ' splats'; fpsN = 0; fpsT = performance.now(); }
}
async function recFrame(t, v, orb) {   // one frame of a recording: wait for its own sort
  REC = { t }; tPaused = t; playing = false;
  if (v !== view) { if (v === 'free' && !orb) free.user = false; setView(v, true); }
  if (orb) { free.user = true; free.follow = true; free.pan = [0, 0, 0]; Object.assign(free, orb); }
  else if (v === 'free') free.user = false;
  const st = frameSetup(t);
  if (st.msg) await new Promise(r => { recResolve = r; sorting = true; worker.postMessage(st.msg); });
  frameDraw(st);
  if (orb && t < TITLE) {                       // the hand that drags
    ox.save(); ox.fillStyle = 'rgba(30,20,14,.62)'; ox.beginPath(); ox.roundRect(OW - 470, OH - 112, 430, 72, 36); ox.fill();
    ox.fillStyle = '#fff6e4'; ox.font = '34px "Comic Sans MS", "Microsoft YaHei UI"'; ox.fillText('✋ Dragging 拖动看', OW - 440, OH - 64); ox.restore();
  }
  $('seek').value = t; $('clock').textContent = fmt(t) + ' / 1:30';
  return drawCount;
}
const fmt = t => Math.floor(t / 60) + ':' + (t % 60).toFixed(1).padStart(4, '0');

// ------------------------------------------------------------------ what is drawn over the picture (1920 x 1080)
const OW = 1920, OH = 1080, IMG = {};
for (const k of Object.keys(S.sizes)) { const im = new Image(); im.src = 'img/' + k + '.png'; IMG[k] = im; }
const DARK = 'rgb(14,9,6)';
const maskC = document.createElement('canvas'); maskC.width = 480; maskC.height = 270;
const mx = maskC.getContext('2d'), mimg = mx.createImageData(480, 270);
function maskDraw(fn) {           // fn(u, v) → how much of the picture shows (1 = all)
  const d = mimg.data;
  for (let j = 0; j < 270; j++) for (let i = 0; i < 480; i++) {
    const m = clamp(fn((i + .5) / 480, (j + .5) / 270)), p = (j * 480 + i) * 4;
    d[p] = 14; d[p + 1] = 9; d[p + 2] = 6; d[p + 3] = (1 - m) * 255;
  }
  mx.putImageData(mimg, 0, 0);
  ox.drawImage(maskC, 0, 0, OW, OH);
}
const slitFn = open => (u, v) => { const c = .5 + .05 * ((u - .5) * 2) ** 2, h = .29 * open * Math.sqrt(clamp(1 - (Math.abs(u - .5) / .6) ** 2)); return (h - Math.abs(v - c)) * OH / 26 + .5; };
const darkFn = crack => (u, v) => { const band = Math.exp(-(((v - .47 - .03 * ((u - .5) * 2) ** 2) / (.035 + .12 * crack)) ** 2)); const w = 1 - .55 * clamp(Math.hypot((u - .5) * 1.5, v - .5) * 1.6); return (.2 + .1 * crack) * w + (.62 + .3 * crack) * band; };
function flat(m) { if (m < .999) { ox.fillStyle = DARK; ox.globalAlpha = 1 - m; ox.fillRect(0, 0, OW, OH); ox.globalAlpha = 1; } }
function paste(k, cx, cy, h, a = 1, rot = 0, keep = true) {
  const im = IMG[k]; if (!im.complete || a <= .01 || h < 2) return;
  const s = h / im.height, w = im.width * s;
  if (keep) { cx = clamp(cx, w / 2 + 10, OW - w / 2 - 10); cy = clamp(cy, h / 2 + 10, OH - h / 2 - 10); }
  ox.save(); ox.globalAlpha = clamp(a); ox.translate(cx, cy); if (rot) ox.rotate(-rot * Math.PI / 180); ox.drawImage(im, -w / 2, -h / 2, w, h); ox.restore();
}
function project(c, p) {            // → [x px, y px, depth] on the 1920 x 1080 overlay, or null
  const V = viewMatrix(c), x = V.Wm[0] * p[0] + V.Wm[3] * p[1] + V.Wm[6] * p[2] + V.Wt[0], y = V.Wm[1] * p[0] + V.Wm[4] * p[1] + V.Wm[7] * p[2] + V.Wt[1],
    z = V.Wm[2] * p[0] + V.Wm[5] * p[1] + V.Wm[8] * p[2] + V.Wt[2];
  if (z <= .15) return null;
  const fx = c.lens / M.sensor * OW, u = OW / 2 + fx * x / z, v = OH / 2 + fx * y / z;
  if (u < -.12 * OW || u > 1.12 * OW || v < -.12 * OH || v > 1.12 * OH) return null;
  return [u, v, z];
}
const AN = { chef_head: 0, bun_top: 1, guest: 2 };
function anchor(c, t, name) { const f = Math.round(clamp(t * FPS, 0, NF - 1)), k = AN[name]; return project(c, [ANCH[f * 9 + k * 3], ANCH[f * 9 + k * 3 + 1], ANCH[f * 9 + k * 3 + 2]]); }
const worldPx = (c, sm, depth, lo = 36, hi = 230) => clamp(sm * (c.lens / M.sensor * OW) / Math.max(depth, .2), lo, hi);
const GLY = { '…': 'g_dots', '!': 'g_bang', '?': 'g_q' };
function symbols(c, t) {
  for (const s of S.syms) {
    if (s.only || t < s.t0 || t >= s.t1) continue;
    const p = anchor(c, t, s.an); if (!p) continue;
    const h = worldPx(c, s.sm, p[2], 46, 210), pop = backOut((t - s.t0) / .18);
    paste(GLY[s.g], p[0] + s.dx * h, p[1] + s.dy * h, h * pop * (s.g === '…' ? .45 : 1), env(t, s.t0, s.t1, .05, .12));
  }
  if (t >= 75.7 && t < 77.3) { const p = anchor(c, t, 'chef_head'); if (p) { const h = worldPx(c, .16, p[2], 40, 130);
    [-.6, 0, .6].forEach((o, i) => { const u = t - 75.75 - .18 * i; if (u > 0) paste('g_q', p[0] + o * h, p[1] - (.7 + .15 * Math.abs(o)) * h + .07 * h * Math.sin(9 * u), h * backOut(u / .18), env(t, t - u, 77.3, .05, .2), -12 * o); }); } }
  const sw = SWEAT[Math.round(clamp(t * FPS, 0, NF - 1))];
  if (sw > .02) { const p = anchor(c, t, 'chef_head'); if (p) { const h = worldPx(c, .13, p[2], 28, 120); paste('sweat', p[0] + .9 * h, p[1] + .5 * h, h, sw); } }
  for (const h of S.hits) { const p = anchor(c, t, 'bun_top'), u = (t - h) / (S.hold + .1);
    if (p && u >= 0 && u < 1) paste('sparkle', p[0], p[1] + 30, 150 * Math.sin(Math.PI * Math.min(1, u * 1.6)), 1 - u, 30 * u); }
  [64.75, 64.95, 65.15].forEach((t0, i) => { const p = anchor(c, t, 'bun_top'), u = (t - t0) / .5;
    if (p && u > 0 && u < 1) paste('sparkle', p[0] + [-1.2, 1.3, .2][i] * 60, p[1] + [10, -20, -70][i], 90 * Math.sin(Math.PI * u), 1, 40 * u); });
  if (t > 68.95 && t < 72.95) { const p = anchor(c, t, 'bun_top'); if (p) { const k = lerp(2, 4.5, (t - 68.9) / 4), s = Math.max(0, Math.sin(2 * Math.PI * k * (t - 68.9))) * lerp(1, .35, (t - 68.9) / 4);
    paste('sparkle', p[0], p[1], 130 * s, .9 * s, 0, false); } }
  for (const [t0, an, side] of S.hearts) { const u = (t - t0); const p = anchor(c, t, an);
    if (p && u >= 0 && u < 1) paste('heart', p[0] + side * (.5 + .8 * u) * 54, p[1] - (.4 + 1.6 * u) * 54, 54 * backOut(u / .25), env(u, 0, 1, .1, .35), -10 * side); }
}
function prompts(t) {
  S.prompts.forEach(p => { if (t < p.t0 || t >= p.t1) return;
    const s = .25 + .75 * backOut((t - p.t0) / .3), [x, y] = { 55.6: [.5, OH - 150], 69.1: [.24, OH - 150] }[p.t0] || [.24, 165];
    paste('prompt' + p.i, OW * x, y, IMG['prompt' + p.i].height * s, env(t, p.t0, p.t1, .06, .3)); });
}
function textAt(k, cx, cy, a) { const im = IMG[k]; if (!im.complete || a <= .01) return; ox.globalAlpha = a; ox.drawImage(im, cx - im.width / 2, cy - im.height / 2); ox.globalAlpha = 1; }
function endCard(t) {
  ox.fillStyle = `rgb(${S.paper})`; ox.fillRect(0, 0, OW, OH);
  const d = S.clang; let sh = 0;
  if (t > d) sh = 26 * Math.exp(-(t - d) / .16) * Math.sin(2 * Math.PI * 13 * (t - d));
  for (let k = 0; k < 9; k++) { const t0 = 88 + .1 * k; if (t > t0) { const x = 520 + 160 * k, y = 742 + (k % 2 ? 18 : -18);
    ox.beginPath(); ox.ellipse(x, y, 25, 14, 0, 0, 7); ox.fillStyle = 'rgb(255,253,247)'; ox.fill(); ox.lineWidth = 2; ox.strokeStyle = 'rgb(214,200,176)'; ox.stroke(); } }
  const im = IMG.title; if (im.complete) { ox.globalAlpha = smooth((t - TITLE) / .35); ox.drawImage(im, (OW - im.width) / 2, OH * .42 - im.height / 2 + sh); ox.globalAlpha = 1; }
  if (t > d) { const u = t - d; let seed = 3; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
    ox.save(); ox.filter = 'blur(5px)';
    for (let i = 0; i < 60; i++) { const a = 2.2 + 2 * rnd(), v = 150 + 750 * rnd(), q = 20 + 55 * rnd(), e = (1 - Math.exp(-5 * u)) * v;
      ox.beginPath(); ox.arc(OW + 30 + e * Math.cos(a), 760 + .7 * e * Math.sin(a), q, 0, 7); ox.fillStyle = `rgba(255,254,250,${.92 * clamp(1.5 - 1.1 * u)})`; ox.fill(); }
    ox.restore(); }
}
function overlay(t, c) {
  ox.clearRect(0, 0, OW, OH);
  if (t >= TITLE) { endCard(t); return; }
  const v = fly ? 'free' : view;
  if (v === 'chef' && chefBlank(t)) {
    ox.fillStyle = DARK; ox.fillRect(0, 0, OW, OH);
    const a = env(t, 56.1, 72.9, .5, .3); textAt('chef1', OW / 2, OH * .45 - 20, a); textAt('chef2', OW / 2, OH * .55 - 14, a * .8);
    return;
  }
  if (v === 'film' || v === 'bun' || v === 'chef') {
    let k = win(t, S.burst + .12, v === 'film' ? 32.35 : 33.0, .12, 1.3);
    if (v === 'bun') k = Math.max(k, win(t, S.burst, 34.2, .05, .5));
    if (k > .003) { ox.fillStyle = `rgba(250,247,240,${clamp(k)})`; ox.fillRect(0, 0, OW, OH); }
  }
  if (v === 'film' && t >= 44.2 && t < 47) maskDraw(darkFn(0));
  if ((v === 'film' || v === 'bun') && t >= 47 && t < 50 || v === 'bun' && t >= 52.6 && t < 53.3) maskDraw(slitFn(t < 50 ? Math.min(1, .35 + (t - 47) * 1.2) : 1));
  else if (v === 'bun') {
    if (t >= 43.7 && t < 47) flat(lerp(1, .12, smooth((t - 43.65) / .15)));
    else if (t >= 50 && t < 53.8) flat(.14);
    else if (t >= S.impact && t < 78.5) flat(.1 + .9 * smooth((t - 78.15) / .35));
  }
  if (v === 'chef') {
    let b = 0; for (const q of [33.95, 34.25, 35.15, 35.75, 73.05]) b = Math.max(b, win(t, q, q + .06, .05));
    b = Math.max(b, t < 60 ? smooth((t - 55.7) / .15) : 0);
    if (b > .01) maskDraw(slitFn(3.6 * (1 - b) + .001));
  }
  if (c && (v === 'film' || v === 'free')) symbols(c, t);
  if (v !== 'chef') prompts(t);
  if (v === 'film') { const a = env(t, .4, 4.2, .4, .5); if (a && IMG.opening.complete) { ox.globalAlpha = a; ox.drawImage(IMG.opening, 96, OH - 110 - IMG.opening.height + 14); ox.globalAlpha = 1; } }
  if (v === 'bun') textAt('dots', OW / 2, OH * .52 - 40, env(t, 44.4, 46.8, .4, .4));
}

// ------------------------------------------------------------------ hands
document.querySelectorAll('#bar button').forEach(b => b.onclick = () => setView(b.dataset.v));
$('pp').onclick = () => playing ? pause() : play();
$('go').onclick = () => play();
$('seek').oninput = e => seekTo(+e.target.value);
addEventListener('keydown', e => {
  const i = '1234'.indexOf(e.key); if (i >= 0 && e.key) setView(VIEWS[i]);
  if (e.code === 'Space' && e.target.tagName !== 'BUTTON') { e.preventDefault(); playing ? pause() : play(); }
  if (e.key === 'ArrowLeft') seekTo(now() - 5); if (e.key === 'ArrowRight') seekTo(now() + 5);
});
let drag = null;
stage.addEventListener('pointerdown', e => {
  if (e.target.closest('.cover')) return;
  const t = now(), c = lastCam || camOf('film', t);
  if (view !== 'free' || !free.user) {               // take the eye you are looking through, and make it yours
    const b = bunAt(t), d = sub(c.pos, b);
    free.user = true; free.follow = true; free.pan = [0, 0, 0]; tgtSmooth = b;
    free.dist = clamp(Math.hypot(...d), .5, 12); free.yaw = Math.atan2(d[1], d[0]); free.pitch = Math.asin(clamp(d[2] / free.dist, -.99, .99));
    if (view !== 'free') setView('free');
  }
  drag = { x: e.clientX, y: e.clientY, btn: e.button }; stage.setPointerCapture(e.pointerId); stage.classList.add('drag');
});
stage.addEventListener('pointermove', e => {
  if (!drag) return;
  const dx = e.clientX - drag.x, dy = e.clientY - drag.y; drag.x = e.clientX; drag.y = e.clientY;
  if (drag.btn === 2 || e.shiftKey) {
    const c = lastCam, f = norm(sub(c.aim, c.pos)), r = norm(cross(f, [0, 0, 1])), s = free.dist * .0015;
    free.pan = add(free.pan, add(mul(r, -dx * s), [0, 0, dy * s]));
  } else { free.yaw -= dx * .006; free.pitch = clamp(free.pitch + dy * .005, -.35, 1.45); }
});
stage.addEventListener('pointerup', () => { drag = null; stage.classList.remove('drag'); });
stage.addEventListener('contextmenu', e => e.preventDefault());
stage.addEventListener('wheel', e => { if (view !== 'free') return; e.preventDefault(); if (!free.user) return; free.dist = clamp(free.dist * Math.exp(e.deltaY * .0012), .25, 14); }, { passive: false });
stage.addEventListener('dblclick', () => { if (view === 'free') { if (lastCam) fly = { from: lastCam, t0: performance.now() }; free.user = false; } });

$('load').hidden = true; $('go').hidden = false;
{ const h = new URLSearchParams(location.hash.slice(1));      // for checking: #t=55&v=film[&yaw=..&pitch=..&dist=..]
  if (h.has('t')) { seekTo(+h.get('t')); $('go').hidden = true; }
  if (h.has('v')) setView(h.get('v'), false);
  if (h.has('dist')) { free.user = true; free.yaw = +h.get('yaw'); free.pitch = +h.get('pitch'); free.dist = +h.get('dist'); setView('free', false); }
  if (h.has('stats')) $('stats').style.opacity = 1; }
window.GSP = { recFrame, setView, play, pause, now, free, stats: () => ({ drawCount, sorting }), get view() { return view; } };
render();
