// NetWasm.IMGUI self-contained WebGPU renderer, embedded WGSL uber-shader, DPR glyph atlas, and input/IME bridge.

const IMGUI_WGSL = /* wgsl */ `
struct FrameUniforms {
  viewport: vec2<f32>,
  dpr: f32,
  pad0: f32,
};

struct DrawPrimitive {
  bounds: vec4<f32>,   // x, y, w, h (for Line: x0, y0, x1, y1)
  uv: vec4<f32>,       // u0, v0, u1, v1
  packed: vec4<u32>,   // fill, border, radii, flagsAndClip
  params: vec4<f32>,   // borderWidth, blurRadius, param0, param1
};

struct GpuClipRect {
  rect: vec4<f32>,     // minX, minY, maxX, maxY
};

@group(0) @binding(0) var<uniform> uniforms: FrameUniforms;
@group(0) @binding(1) var<storage, read> primitives: array<DrawPrimitive>;
@group(0) @binding(2) var<storage, read> clipRects: array<GpuClipRect>;
@group(0) @binding(3) var atlasTex: texture_2d<f32>;
@group(0) @binding(4) var atlasSampler: sampler;

@group(1) @binding(0) var imageTex: texture_2d<f32>;
@group(1) @binding(1) var imageSampler: sampler;

struct VsOut {
  @builtin(position) pos: vec4<f32>,
  @location(0) logicalPos: vec2<f32>,
  @location(1) uv: vec2<f32>,
  @location(2) @interpolate(flat) instanceIdx: u32,
};

const QUAD_CORNERS = array<vec2<f32>, 6>(
  vec2<f32>(0.0, 0.0),
  vec2<f32>(1.0, 0.0),
  vec2<f32>(0.0, 1.0),
  vec2<f32>(1.0, 0.0),
  vec2<f32>(1.0, 1.0),
  vec2<f32>(0.0, 1.0)
);

@vertex
fn vs_main(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> VsOut {
  let p = primitives[iid];
  let primType = (p.packed.w >> 16u) & 0xFFu;

  var boxMin = p.bounds.xy;
  var boxMax = p.bounds.xy + p.bounds.zw;

  if (primType == 3u) {
    // DropShadow: expand quad outward so Gaussian blur never clips
    let pad = ceil(p.params.y * 3.0) + 1.0;
    boxMin = boxMin - vec2<f32>(pad, pad);
    boxMax = boxMax + vec2<f32>(pad, pad);
  } else if (primType == 4u) {
    // Line: compute AABB of both endpoints and pad by half-thickness + AA margin
    let p0 = p.bounds.xy;
    let p1 = p.bounds.zw;
    let pad = p.params.z * 0.5 + 1.5;
    boxMin = min(p0, p1) - vec2<f32>(pad, pad);
    boxMax = max(p0, p1) + vec2<f32>(pad, pad);
  } else {
    // 1px AA margin around rects, circles, glyphs, images
    boxMin = boxMin - vec2<f32>(1.0, 1.0);
    boxMax = boxMax + vec2<f32>(1.0, 1.0);
  }

  let corner = QUAD_CORNERS[vid];
  let logicalPos = mix(boxMin, boxMax, corner);

  let ndcX = (logicalPos.x / uniforms.viewport.x) * 2.0 - 1.0;
  let ndcY = 1.0 - (logicalPos.y / uniforms.viewport.y) * 2.0;

  var out: VsOut;
  out.pos = vec4<f32>(ndcX, ndcY, 0.0, 1.0);
  out.logicalPos = logicalPos;
  let size = max(p.bounds.zw, vec2<f32>(0.0001, 0.0001));
  let uvT = (logicalPos - p.bounds.xy) / size;
  out.uv = mix(p.uv.xy, p.uv.zw, uvT);
  out.instanceIdx = iid;
  return out;
}

fn sdRoundedBox(pos: vec2<f32>, halfSize: vec2<f32>, radii: vec4<f32>) -> f32 {
  // radii: x=TL, y=TR, z=BR, w=BL
  let rx = select(radii.xz, radii.yw, pos.x > 0.0);
  let r = select(rx.x, rx.y, pos.y > 0.0);
  let clampedR = min(r, min(halfSize.x, halfSize.y));
  let q = abs(pos) - halfSize + vec2<f32>(clampedR, clampedR);
  return min(max(q.x, q.y), 0.0) + length(max(q, vec2<f32>(0.0, 0.0))) - clampedR;
}

fn sdSegment(p: vec2<f32>, a: vec2<f32>, b: vec2<f32>) -> f32 {
  let pa = p - a;
  let ba = b - a;
  let denom = dot(ba, ba);
  let h = select(clamp(dot(pa, ba) / denom, 0.0, 1.0), 0.0, denom < 0.00001);
  return length(pa - ba * h);
}

fn erfApprox(x: f32) -> f32 {
  let s = sign(x);
  let a = abs(x);
  let t = 1.0 + (0.278393 + (0.230389 + (0.000972 + 0.078108 * a) * a) * a) * a;
  let t2 = t * t;
  return s * (1.0 - 1.0 / (t2 * t2));
}

fn shadowBoxIntegral(x: f32, halfExtent: f32, sigma: f32) -> f32 {
  let inv = 1.0 / (sqrt(2.0) * max(sigma, 0.5));
  return 0.5 * (erfApprox((halfExtent - x) * inv) + erfApprox((halfExtent + x) * inv));
}

fn unpackRadii(packed: u32) -> vec4<f32> {
  return vec4<f32>(
    f32(packed & 0xFFu),
    f32((packed >> 8u) & 0xFFu),
    f32((packed >> 16u) & 0xFFu),
    f32((packed >> 24u) & 0xFFu)
  );
}

@fragment
fn fs_main(in: VsOut) -> @location(0) vec4<f32> {
  let p = primitives[in.instanceIdx];
  let clipIdx = p.packed.w & 0xFFFFu;
  let clip = clipRects[clipIdx].rect;

  if (in.logicalPos.x < clip.x || in.logicalPos.y < clip.y ||
      in.logicalPos.x >= clip.z || in.logicalPos.y >= clip.w) {
    discard;
  }

  let primType = (p.packed.w >> 16u) & 0xFFu;
  let fill = unpack4x8unorm(p.packed.x);
  let border = unpack4x8unorm(p.packed.y);
  let radii = unpackRadii(p.packed.z);
  let borderW = p.params.x;
  let aa = 1.0 / max(uniforms.dpr, 1.0);

  if (primType == 0u) {
    // RoundedRect with optional inset border
    let halfSize = p.bounds.zw * 0.5;
    let center = p.bounds.xy + halfSize;
    let d = sdRoundedBox(in.logicalPos - center, halfSize, radii);
    let outerCov = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, d);

    if (outerCov <= 0.0001) {
      discard;
    }

    var rgb = fill.rgb;
    var alpha = fill.a;

    if (borderW > 0.0 && border.a > 0.0) {
      let innerCov = 1.0 - smoothstep(-borderW - aa * 0.5, -borderW + aa * 0.5, d);
      // Composite straight border over straight fill inside outer edge
      let borderWeight = clamp(1.0 - innerCov, 0.0, 1.0);
      let outA = border.a * borderWeight + fill.a * (1.0 - borderWeight);
      if (outA > 0.0001) {
        rgb = (border.rgb * (border.a * borderWeight) + fill.rgb * (fill.a * (1.0 - borderWeight))) / outA;
      }
      alpha = outA;
    }

    let finalA = alpha * outerCov;
    return vec4<f32>(rgb * finalA, finalA);
  }

  if (primType == 1u) {
    // Glyph (r8unorm atlas)
    if (in.logicalPos.x < p.bounds.x || in.logicalPos.y < p.bounds.y ||
        in.logicalPos.x > p.bounds.x + p.bounds.z || in.logicalPos.y > p.bounds.y + p.bounds.w) {
      discard;
    }
    let glyphAlpha = textureSampleLevel(atlasTex, atlasSampler, in.uv, 0.0).r;
    let finalA = fill.a * glyphAlpha;
    if (finalA <= 0.0001) {
      discard;
    }
    return vec4<f32>(fill.rgb * finalA, finalA);
  }

  if (primType == 2u) {
    // Image (rgba8unorm texture) optionally masked by CornerRadii
    let halfSize = p.bounds.zw * 0.5;
    let center = p.bounds.xy + halfSize;
    let d = sdRoundedBox(in.logicalPos - center, halfSize, radii);
    let outerCov = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, d);
    if (outerCov <= 0.0001) {
      discard;
    }
    let texel = textureSampleLevel(imageTex, imageSampler, clamp(in.uv, p.uv.xy, p.uv.zw), 0.0);
    let color = texel * fill;
    let finalA = color.a * outerCov;
    return vec4<f32>(color.rgb * finalA, finalA);
  }

  if (primType == 3u) {
    // DropShadow: analytical Gaussian approximation over rounded box
    let halfSize = p.bounds.zw * 0.5;
    let center = p.bounds.xy + halfSize;
    let local = in.logicalPos - center;
    let sigma = max(p.params.y * 0.5, 0.5);
    let avgR = (radii.x + radii.y + radii.z + radii.w) * 0.25;
    let effHalf = max(halfSize - vec2<f32>(avgR * 0.35, avgR * 0.35), vec2<f32>(0.5, 0.5));
    let gx = shadowBoxIntegral(local.x, effHalf.x, sigma);
    let gy = shadowBoxIntegral(local.y, effHalf.y, sigma);
    let finalA = fill.a * clamp(gx * gy, 0.0, 1.0);
    if (finalA <= 0.0001) {
      discard;
    }
    return vec4<f32>(fill.rgb * finalA, finalA);
  }

  if (primType == 4u) {
    // Line capsule
    let halfThick = p.params.z * 0.5;
    let d = sdSegment(in.logicalPos, p.bounds.xy, p.bounds.zw) - halfThick;
    let cov = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, d);
    let finalA = fill.a * cov;
    if (finalA <= 0.0001) {
      discard;
    }
    return vec4<f32>(fill.rgb * finalA, finalA);
  }

  // primType == 5u: Circle / Ring
  let halfSize = p.bounds.zw * 0.5;
  let center = p.bounds.xy + halfSize;
  let radius = min(halfSize.x, halfSize.y);
  let distCenter = length(in.logicalPos - center);
  let dOuter = distCenter - radius;
  let outerCov = 1.0 - smoothstep(-aa * 0.5, aa * 0.5, dOuter);

  let innerR = p.params.z;
  var innerCut = 1.0;
  if (innerR > 0.0) {
    innerCut = smoothstep(innerR - aa * 0.5, innerR + aa * 0.5, distCenter);
  }

  let shapeCov = outerCov * innerCut;
  if (shapeCov <= 0.0001) {
    discard;
  }

  var rgb = fill.rgb;
  var alpha = fill.a;
  if (borderW > 0.0 && border.a > 0.0) {
    let innerCov = 1.0 - smoothstep(-borderW - aa * 0.5, -borderW + aa * 0.5, dOuter);
    let borderWeight = clamp(1.0 - innerCov, 0.0, 1.0);
    let outA = border.a * borderWeight + fill.a * (1.0 - borderWeight);
    if (outA > 0.0001) {
      rgb = (border.rgb * (border.a * borderWeight) + fill.rgb * (fill.a * (1.0 - borderWeight))) / outA;
    }
    alpha = outA;
  }

  let finalA = alpha * shapeCov;
  return vec4<f32>(rgb * finalA, finalA);
}
`;

const CURSOR_MAP = ["default", "pointer", "text", "ew-resize", "ns-resize", "grab", "grabbing", "not-allowed"];

const state = {
  canvas: null,
  context: null,
  adapter: null,
  device: null,
  format: "bgra8unorm",
  pipeline: null,
  uniformBuffer: null,
  primBuffer: null,
  primCap: 0,
  clipBuffer: null,
  clipCap: 0,
  group0: null,
  group0Layout: null,
  group1Layout: null,
  atlasTex: null,
  atlasSampler: null,
  imageSampler: null,
  defaultImageTex: null,
  defaultImageGroup: null,
  imageTextures: new Map(),
  viewportW: 800,
  viewportH: 600,
  dpr: 1,
  resizeObserver: null,
  dprMedia: null,
  disposed: false,
  lastCursor: -1,
  frameHandler: null,
  rafId: 0,
  rafScheduled: false,
  inputQueue: [],
  pendingTextPayloads: [],
  hiddenInput: null,
  isComposing: false,
  activePointerId: null,
  textInputRegions: [],
  lastKeyEmittedChar: false,
  lastKeyHandledEdit: false,
  atlasSize: 2048,
  atlasPenX: 2,
  atlasPenY: 2,
  atlasShelfH: 0,
  atlasCtx: null,
  atlasScratch: null,
  atlasResetPending: false,
  caretBlinkTimer: 0,
  backend: "none", // "webgpu" | "canvas2d" | "none"
  ctx2d: null,
  atlasCanvas2d: null,
  atlasCtx2d: null,
  glyphTintCanvas: null,
  glyphTintCtx: null,
  tintedGlyphCache: new Map(),
  imageCache: new Map(), // textureId -> { rgba, width, height, canvas2d, ctx2d, imageData }
  windowListenersAttached: false,
};

const EV_POINTER_MOVE = 1;
const EV_POINTER_DOWN = 2;
const EV_POINTER_UP = 3;
const EV_WHEEL = 4;
const EV_KEY_DOWN = 5;
const EV_KEY_UP = 6;
const EV_TEXT_CHAR = 7;
const EV_RESIZE = 8;
const EV_DPR_CHANGE = 9;
const EV_CLIPBOARD_PASTE = 10;
const EV_IME_COMMIT = 11;
const EV_FOCUS_LOST = 12;
const MOD_TOUCH = 32;
const INPUT_SENTINEL = "\u200B";

function getModifiers(e, isRepeat = false) {
  let m = 0;
  if (e.shiftKey) m |= 1;
  if (e.ctrlKey) m |= 2;
  if (e.altKey) m |= 4;
  if (e.metaKey) m |= 8;
  if (isRepeat) m |= 16;
  if (e.pointerType === "touch") m |= MOD_TOUCH;
  return m;
}

function mapKeyCode(e) {
  const k = e.keyCode || 0;
  if (k > 0 && k < 256) return k;
  return 0;
}

function pushEvent(type, modifiers, code, extra, x, y) {
  if (state.inputQueue.length >= 1024) {
    state.inputQueue.shift();
  }
  state.inputQueue.push({ type, modifiers, code, extra, x, y });
  wakeRenderer();
}

export function wakeRenderer() {
  if (state.disposed || !state.frameHandler || state.rafScheduled) return;
  state.rafScheduled = true;
  state.rafId = requestAnimationFrame(onAnimationFrame);
}

function onAnimationFrame(timeMs) {
  state.rafScheduled = false;
  state.rafId = 0;
  if (state.disposed || !state.frameHandler) return;
  let keepGoing = false;
  try {
    keepGoing = Boolean(state.frameHandler(timeMs));
  } catch (err) {
    console.error("NetWasm.IMGUI frame error:", err);
  }
  if (keepGoing || state.inputQueue.length > 0) {
    wakeRenderer();
  }
}

export function setFrameHandler(handler) {
  state.frameHandler = handler;
  wakeRenderer();
  return {
    dispose() {
      state.frameHandler = null;
      if (state.rafId) {
        cancelAnimationFrame(state.rafId);
        state.rafId = 0;
      }
      state.rafScheduled = false;
    },
  };
}

export function getViewportWidth() { return state.viewportW; }
export function getViewportHeight() { return state.viewportH; }
export function getDpr() { return state.dpr; }

function findHitTextInputRegion(x, y) {
  const list = state.textInputRegions;
  for (let i = list.length - 1; i >= 0; i--) {
    const r = list[i];
    if (x >= r.x && y >= r.y && x <= r.x + r.w && y <= r.y + r.h) {
      return r;
    }
  }
  return null;
}

function resetHiddenInputSentinel(el) {
  if (!el || state.isComposing) return;
  if (el.value !== INPUT_SENTINEL) {
    el.value = INPUT_SENTINEL;
  }
  try {
    el.setSelectionRange(1, 1);
  } catch {}
}

function focusHiddenInputAt(rect) {
  if (!state.canvas) return;
  const el = ensureHiddenInput();
  if (!el) return;
  const r = state.canvas.getBoundingClientRect();
  const clampedX = Math.max(0, Math.min(state.viewportW - 4, rect.x));
  const clampedY = Math.max(0, Math.min(state.viewportH - 24, rect.y));
  el.style.left = `${Math.round(r.left + clampedX)}px`;
  el.style.top = `${Math.round(r.top + clampedY)}px`;
  el.style.height = `${Math.max(20, Math.round(rect.h || 24))}px`;
  resetHiddenInputSentinel(el);
  if (document.activeElement !== el) {
    try {
      el.focus({ preventScroll: true });
    } catch {
      el.focus();
    }
  }
}

function attachInputListeners(canvas) {
  if (!canvas.hasAttribute("tabindex")) {
    canvas.tabIndex = 0;
  }
  canvas.style.outline = "none";
  canvas.style.touchAction = "none";
  canvas.style.userSelect = "none";
  canvas.style.webkitUserSelect = "none";
  canvas.style.webkitTouchCallout = "none";

  const getLocalCoords = (clientX, clientY) => {
    const r = canvas.getBoundingClientRect();
    return [clientX - r.left, clientY - r.top];
  };

  canvas.addEventListener("pointermove", (e) => {
    if (state.activePointerId !== null && e.pointerId !== state.activePointerId) return;
    const [x, y] = getLocalCoords(e.clientX, e.clientY);
    const btn = e.pointerType === "touch" ? 0 : (e.button | 0);
    pushEvent(EV_POINTER_MOVE, getModifiers(e), btn, e.pointerId | 0, x, y);
  });

  canvas.addEventListener("pointerdown", (e) => {
    if (state.activePointerId !== null && e.pointerId !== state.activePointerId) return;
    state.activePointerId = e.pointerId;
    const [x, y] = getLocalCoords(e.clientX, e.clientY);
    const isTouch = e.pointerType === "touch";
    const btn = isTouch ? 0 : (e.button | 0);
    try { canvas.setPointerCapture(e.pointerId); } catch {}

    // Synchronously focus/blur hiddenInput inside the user gesture so mobile soft keyboards open reliably
    const hitTextRegion = findHitTextInputRegion(x, y);
    if (hitTextRegion) {
      focusHiddenInputAt(hitTextRegion);
    } else if (state.hiddenInput && document.activeElement === state.hiddenInput) {
      state.hiddenInput.blur();
      if (!isTouch) {
        canvas.focus({ preventScroll: true });
      }
    } else if (!isTouch) {
      canvas.focus({ preventScroll: true });
    }

    pushEvent(EV_POINTER_DOWN, getModifiers(e), btn, e.pointerId | 0, x, y);
  });

  canvas.addEventListener("pointerup", (e) => {
    if (state.activePointerId !== null && e.pointerId !== state.activePointerId) return;
    state.activePointerId = null;
    const [x, y] = getLocalCoords(e.clientX, e.clientY);
    const isTouch = e.pointerType === "touch";
    const btn = isTouch ? 0 : (e.button | 0);
    try {
      if (canvas.hasPointerCapture(e.pointerId)) {
        canvas.releasePointerCapture(e.pointerId);
      }
    } catch {}
    if (isTouch) {
      const hitTextRegion = findHitTextInputRegion(x, y);
      if (hitTextRegion) {
        focusHiddenInputAt(hitTextRegion);
      }
    }
    pushEvent(EV_POINTER_UP, getModifiers(e), btn, e.pointerId | 0, x, y);
  });

  canvas.addEventListener("pointercancel", (e) => {
    if (state.activePointerId !== null && e.pointerId !== state.activePointerId) return;
    state.activePointerId = null;
    const [x, y] = getLocalCoords(e.clientX, e.clientY);
    const btn = e.pointerType === "touch" ? 0 : (e.button | 0);
    pushEvent(EV_POINTER_UP, getModifiers(e), btn, e.pointerId | 0, x, y);
  });

  // Prevent browser pan/zoom/pull-to-refresh during touch drags while preserving tap focus on touchend
  canvas.addEventListener("touchmove", (e) => {
    if (e.cancelable) e.preventDefault();
  }, { passive: false });

  canvas.addEventListener("touchend", (e) => {
    const touch = e.changedTouches && e.changedTouches[0];
    if (!touch) return;
    const [x, y] = getLocalCoords(touch.clientX, touch.clientY);
    const hitTextRegion = findHitTextInputRegion(x, y);
    if (hitTextRegion) {
      focusHiddenInputAt(hitTextRegion);
    }
  });

  canvas.addEventListener("contextmenu", (e) => e.preventDefault());

  canvas.addEventListener("wheel", (e) => {
    e.preventDefault();
    pushEvent(EV_WHEEL, getModifiers(e), 0, 0, e.deltaX, e.deltaY);
  }, { passive: false });

  const handleKeyDown = (e) => {
    state.lastKeyEmittedChar = false;
    state.lastKeyHandledEdit = false;
    if (state.isComposing) return;
    const code = mapKeyCode(e);
    // Android virtual keyboards emit keyCode=229 / key="Unidentified"; let input/composition events handle them
    if (code === 229 || e.key === "Unidentified") return;
    const mod = getModifiers(e, e.repeat);
    const ctrlOrMeta = e.ctrlKey || e.metaKey;
    const isShortcut = ctrlOrMeta && (code === 65 || code === 67 || code === 86 || code === 88 || code === 83 || code === 70 || code === 90 || code === 89);
    const isNav = code === 9 || code === 8 || code === 13 || code === 27 || (code >= 33 && code <= 40) || code === 46 || code === 112 || code === 116 || code === 120;
    if (code === 8 || code === 13 || code === 46) {
      state.lastKeyHandledEdit = true;
    }
    if (isShortcut || isNav || (e.target === state.canvas && e.key === " ")) {
      // Allow browser paste event to fire when Ctrl+V is pressed inside hiddenInput
      if (!(ctrlOrMeta && code === 86 && e.target === state.hiddenInput)) {
        e.preventDefault();
      }
    }
    pushEvent(EV_KEY_DOWN, mod, code, 0, 0, 0);
    if (!ctrlOrMeta && !e.altKey && e.key && [...e.key].length === 1) {
      const cp = e.key.codePointAt(0);
      if (cp >= 32) {
        state.lastKeyEmittedChar = true;
        pushEvent(EV_TEXT_CHAR, mod, cp, 0, 0, 0);
      }
    }
  };

  const handleKeyUp = (e) => {
    const code = mapKeyCode(e);
    if (code === 229 || e.key === "Unidentified") return;
    pushEvent(EV_KEY_UP, getModifiers(e), code, 0, 0, 0);
  };

  if (!state.windowListenersAttached) {
    state.windowListenersAttached = true;

    window.addEventListener("keydown", (e) => {
      if (e.target === state.canvas || e.target === document.body || e.target === state.hiddenInput) {
        handleKeyDown(e);
      }
    });

    window.addEventListener("keyup", (e) => {
      if (e.target === state.canvas || e.target === document.body || e.target === state.hiddenInput) {
        handleKeyUp(e);
      }
    });

    window.addEventListener("blur", () => {
      state.activePointerId = null;
      pushEvent(EV_FOCUS_LOST, 0, 0, 0, 0, 0);
    });

    if (typeof window.visualViewport !== "undefined" && window.visualViewport) {
      window.visualViewport.addEventListener("resize", () => {
        syncCanvasSize();
        pushEvent(EV_RESIZE, 0, 0, 0, state.viewportW, state.viewportH);
      });
    }

    const watchDpr = () => {
      if (state.dprMedia) {
        state.dprMedia.removeEventListener("change", onDprChange);
      }
      state.dprMedia = window.matchMedia(`(resolution: ${window.devicePixelRatio}dppx)`);
      state.dprMedia.addEventListener("change", onDprChange, { once: true });
    };
    const onDprChange = () => {
      syncCanvasSize();
      resetGlyphAtlas();
      pushEvent(EV_DPR_CHANGE, 0, 0, 0, state.dpr, 0);
      pushEvent(EV_RESIZE, 0, 0, 0, state.viewportW, state.viewportH);
      watchDpr();
    };
    watchDpr();
  }
}

function createFallbackNotice(canvas, code, message) {
  if (!canvas || !canvas.parentElement) return;
  const notice = document.createElement("div");
  notice.style.cssText = "position:fixed;inset:0;display:flex;align-items:center;justify-content:center;background:#12141a;color:#e6e9ef;font:15px/1.5 system-ui,sans-serif;padding:24px;text-align:center;z-index:9999;";
  const box = document.createElement("div");
  box.style.cssText = "max-width:520px;background:#1a1d26;border:1px solid #2d3343;border-radius:10px;padding:24px;box-shadow:0 16px 40px rgba(0,0,0,0.5);";
  box.innerHTML =
    `<h2 style="margin:0 0 8px;color:#f87171;font-size:18px">WebGPU Unavailable (${code})</h2>` +
    `<p style="margin:0 0 12px;color:#cbd5e1">${message}</p>` +
    `<p style="margin:0 0 18px;color:#94a3b8;font-size:13px">Tip: Check <code>edge://gpu</code> or <code>chrome://gpu</code>, ensure Hardware Acceleration is enabled, or switch to the built-in software Canvas2D renderer below.</p>`;

  const btn = document.createElement("button");
  btn.textContent = "Continue with Software Canvas2D Fallback";
  btn.style.cssText = "background:#3b82f6;color:#fff;border:0;border-radius:6px;padding:10px 16px;font:600 14px system-ui,sans-serif;cursor:pointer;";
  btn.onclick = () => {
    notice.remove();
    activateCanvas2dFallback();
  };
  box.appendChild(btn);
  notice.appendChild(box);
  canvas.parentElement.appendChild(notice);
}

function createCanvas2dFromRgba(rgba, width, height) {
  const c = document.createElement("canvas");
  c.width = width;
  c.height = height;
  const cctx = c.getContext("2d");
  const imgData = new ImageData(new Uint8ClampedArray(rgba), width, height);
  cctx.putImageData(imgData, 0, 0);
  return c;
}

function activateCanvas2dFallback() {
  const oldCanvas = state.canvas;
  if (!oldCanvas || !oldCanvas.parentElement) return;

  // Replace the canvas element because a canvas bound to "webgpu" cannot switch to "2d"
  const fresh = document.createElement("canvas");
  if (oldCanvas.id) fresh.id = oldCanvas.id;
  if (oldCanvas.className) fresh.className = oldCanvas.className;
  fresh.style.cssText = oldCanvas.style.cssText;
  oldCanvas.parentElement.replaceChild(fresh, oldCanvas);

  const ctx2d = fresh.getContext("2d");
  if (!ctx2d) return;

  if (state.resizeObserver) {
    try { state.resizeObserver.disconnect(); } catch {}
  }

  state.canvas = fresh;
  state.context = null;
  state.device = null;
  state.adapter = null;
  state.ctx2d = ctx2d;
  state.backend = "canvas2d";
  syncCanvasSize();

  if (typeof ResizeObserver !== "undefined") {
    state.resizeObserver = new ResizeObserver(() => {
      syncCanvasSize();
      pushEvent(EV_RESIZE, 0, 0, 0, state.viewportW, state.viewportH);
    });
    state.resizeObserver.observe(fresh);
  }

  attachInputListeners(fresh);

  // Prepare Canvas2D glyph atlas & materialize any cached images
  state.atlasSize = 2048;
  state.atlasPenX = 2;
  state.atlasPenY = 2;
  state.atlasShelfH = 0;
  state.atlasCanvas2d = document.createElement("canvas");
  state.atlasCanvas2d.width = state.atlasSize;
  state.atlasCanvas2d.height = state.atlasSize;
  state.atlasCtx2d = state.atlasCanvas2d.getContext("2d");

  state.glyphTintCanvas = document.createElement("canvas");
  state.glyphTintCanvas.width = 128;
  state.glyphTintCanvas.height = 128;
  state.glyphTintCtx = state.glyphTintCanvas.getContext("2d");

  for (const entry of state.imageCache.values()) {
    if (!entry.canvas2d) {
      entry.canvas2d = createCanvas2dFromRgba(entry.rgba, entry.width, entry.height);
    }
  }

  pushEvent(EV_DPR_CHANGE, 0, 0, 0, state.dpr, 0);
  pushEvent(EV_RESIZE, 0, 0, 0, state.viewportW, state.viewportH);
  wakeRenderer();
}

function createGpuResources() {
  const device = state.device;
  const shaderModule = device.createShaderModule({ code: IMGUI_WGSL });

  state.group0Layout = device.createBindGroupLayout({
    entries: [
      { binding: 0, visibility: GPUShaderStage.VERTEX | GPUShaderStage.FRAGMENT, buffer: { type: "uniform" } },
      { binding: 1, visibility: GPUShaderStage.VERTEX | GPUShaderStage.FRAGMENT, buffer: { type: "read-only-storage" } },
      { binding: 2, visibility: GPUShaderStage.FRAGMENT, buffer: { type: "read-only-storage" } },
      { binding: 3, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "float" } },
      { binding: 4, visibility: GPUShaderStage.FRAGMENT, sampler: { type: "filtering" } },
    ],
  });

  state.group1Layout = device.createBindGroupLayout({
    entries: [
      { binding: 0, visibility: GPUShaderStage.FRAGMENT, texture: { sampleType: "float" } },
      { binding: 1, visibility: GPUShaderStage.FRAGMENT, sampler: { type: "filtering" } },
    ],
  });

  state.pipeline = device.createRenderPipeline({
    layout: device.createPipelineLayout({ bindGroupLayouts: [state.group0Layout, state.group1Layout] }),
    vertex: { module: shaderModule, entryPoint: "vs_main" },
    fragment: {
      module: shaderModule,
      entryPoint: "fs_main",
      targets: [{
        format: state.format,
        blend: {
          color: { srcFactor: "one", dstFactor: "one-minus-src-alpha", operation: "add" },
          alpha: { srcFactor: "one", dstFactor: "one-minus-src-alpha", operation: "add" },
        },
      }],
    },
    primitive: { topology: "triangle-list" },
  });

  state.uniformBuffer = device.createBuffer({
    size: 16,
    usage: GPUBufferUsage.UNIFORM | GPUBufferUsage.COPY_DST,
  });

  state.primCap = 1024;
  state.primBuffer = device.createBuffer({
    size: state.primCap * 64,
    usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST,
  });

  state.clipCap = 64;
  state.clipBuffer = device.createBuffer({
    size: state.clipCap * 16,
    usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST,
  });

  state.atlasSampler = device.createSampler({ magFilter: "linear", minFilter: "linear" });
  state.imageSampler = device.createSampler({ magFilter: "linear", minFilter: "linear" });

  state.atlasSize = 2048;
  state.atlasPenX = 2;
  state.atlasPenY = 2;
  state.atlasShelfH = 0;
  state.atlasTex = device.createTexture({
    size: [state.atlasSize, state.atlasSize, 1],
    format: "r8unorm",
    usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST,
  });

  state.defaultImageTex = device.createTexture({
    size: [1, 1, 1],
    format: "rgba8unorm",
    usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST,
  });
  device.queue.writeTexture(
    { texture: state.defaultImageTex },
    new Uint8Array([255, 255, 255, 255]),
    { bytesPerRow: 4 },
    [1, 1, 1]
  );

  state.defaultImageGroup = device.createBindGroup({
    layout: state.group1Layout,
    entries: [
      { binding: 0, resource: state.defaultImageTex.createView() },
      { binding: 1, resource: state.imageSampler },
    ],
  });

  rebuildGroup0();
}

function rebuildGroup0() {
  state.group0 = state.device.createBindGroup({
    layout: state.group0Layout,
    entries: [
      { binding: 0, resource: { buffer: state.uniformBuffer } },
      { binding: 1, resource: { buffer: state.primBuffer } },
      { binding: 2, resource: { buffer: state.clipBuffer } },
      { binding: 3, resource: state.atlasTex.createView() },
      { binding: 4, resource: state.atlasSampler },
    ],
  });
}

function syncCanvasSize() {
  if (!state.canvas) return;
  const dpr = window.devicePixelRatio || 1;
  const rect = state.canvas.getBoundingClientRect();
  const logicalW = Math.max(1, rect.width || window.innerWidth || 800);
  const logicalH = Math.max(1, rect.height || window.innerHeight || 600);
  const physW = Math.max(1, Math.round(logicalW * dpr));
  const physH = Math.max(1, Math.round(logicalH * dpr));
  if (state.canvas.width !== physW || state.canvas.height !== physH) {
    state.canvas.width = physW;
    state.canvas.height = physH;
  }
  state.viewportW = logicalW;
  state.viewportH = logicalH;
  state.dpr = dpr;
}

async function acquireDevice() {
  const attempts = [
    { powerPreference: "high-performance" },
    undefined,
    { powerPreference: "low-power" },
    { forceFallbackAdapter: true },
  ];

  let adapter = null;
  let device = null;
  for (const opts of attempts) {
    try {
      const candidate = await navigator.gpu.requestAdapter(opts);
      if (!candidate) continue;
      const dev = await candidate.requestDevice();
      if (dev) {
        adapter = candidate;
        device = dev;
        break;
      }
    } catch {
      // Try next adapter preference
    }
  }

  if (!adapter || !device) {
    return {
      ok: false,
      code: "NO_ADAPTER",
      message: "No WebGPU hardware or software fallback adapter could be acquired.",
    };
  }

  state.adapter = adapter;
  state.device = device;
  state.backend = "webgpu";
  state.format = navigator.gpu.getPreferredCanvasFormat();
  state.context.configure({
    device,
    format: state.format,
    alphaMode: "premultiplied",
  });
  createGpuResources();

  device.lost.then(async (info) => {
    if (state.disposed || state.backend !== "webgpu") return;
    console.warn("NetWasm.IMGUI WebGPU device lost:", info.reason, info.message);
    state.imageTextures.clear();
    const reacquired = await acquireDevice();
    if (reacquired.ok) {
      state.atlasResetPending = true;
      pushEvent(EV_DPR_CHANGE, 0, 0, 0, state.dpr, 0);
    }
  });

  return { ok: true };
}

export async function initWebGpu(canvasSelector) {
  if (typeof navigator === "undefined" || !navigator.gpu) {
    const canvas = typeof document !== "undefined" ? document.querySelector(canvasSelector) : null;
    createFallbackNotice(canvas, "NO_WEBGPU", "Your browser does not support WebGPU (navigator.gpu is unavailable).");
    return JSON.stringify({ code: "NO_WEBGPU", message: "WebGPU is not supported in this browser." });
  }

  const canvas = document.querySelector(canvasSelector);
  if (!canvas) {
    return JSON.stringify({ code: "NO_CANVAS", message: `Canvas not found: ${canvasSelector}` });
  }

  state.canvas = canvas;
  syncCanvasSize();

  if (typeof ResizeObserver !== "undefined") {
    state.resizeObserver = new ResizeObserver(() => {
      syncCanvasSize();
      pushEvent(EV_RESIZE, 0, 0, 0, state.viewportW, state.viewportH);
    });
    state.resizeObserver.observe(canvas);
  }

  attachInputListeners(canvas);

  const ctx = canvas.getContext("webgpu");
  if (!ctx) {
    createFallbackNotice(canvas, "NO_CONTEXT", "Failed to acquire a WebGPU canvas context.");
    return JSON.stringify({ code: "NO_CONTEXT", message: "Failed to acquire a WebGPU canvas context." });
  }

  state.context = ctx;
  const res = await acquireDevice();
  if (!res.ok) {
    createFallbackNotice(canvas, res.code, res.message);
    return JSON.stringify({ code: res.code, message: res.message });
  }

  return JSON.stringify({
    code: "OK",
    width: state.viewportW,
    height: state.viewportH,
    dpr: state.dpr,
    format: state.format,
  });
}

const uniformScratch = new Float32Array(4);

function rgbaCss(u) {
  const r = u & 0xFF;
  const g = (u >>> 8) & 0xFF;
  const b = (u >>> 16) & 0xFF;
  const a = ((u >>> 24) & 0xFF) / 255;
  return `rgba(${r},${g},${b},${a})`;
}

function flushFrameCanvas2d(primitives, primCount, clipRects, clipCount, batches, batchCount, vw, vh, dpr, cursorStyle, clearColor) {
  const ctx = state.ctx2d;
  if (!ctx || !state.canvas) return;

  if (cursorStyle !== state.lastCursor) {
    state.lastCursor = cursorStyle;
    state.canvas.style.cursor = CURSOR_MAP[cursorStyle] || "default";
  }

  const physW = state.canvas.width;
  const physH = state.canvas.height;
  ctx.setTransform(1, 0, 0, 1, 0, 0);
  if (((clearColor >>> 24) & 0xFF) < 255) {
    ctx.clearRect(0, 0, physW, physH);
  }
  ctx.fillStyle = rgbaCss(clearColor);
  ctx.fillRect(0, 0, physW, physH);

  if (primCount <= 0 || batchCount <= 0) return;

  const scaleX = physW / Math.max(1, vw);
  const scaleY = physH / Math.max(1, vh);
  ctx.setTransform(scaleX, 0, 0, scaleY, 0, 0);

  const pdv = new DataView(primitives.buffer, primitives.byteOffset, primCount * 64);
  const cdv = clipCount > 0 ? new DataView(clipRects.buffer, clipRects.byteOffset, clipCount * 16) : null;
  const bdv = new DataView(batches.buffer, batches.byteOffset, batchCount * 16);

  let activeClipIdx = 0;
  let clipped = false;

  const applyClip = (idx) => {
    if (idx === activeClipIdx) return;
    if (clipped) {
      ctx.restore();
      clipped = false;
    }
    activeClipIdx = idx;
    if (idx > 0 && cdv && idx < clipCount) {
      const coff = idx * 16;
      const minX = cdv.getFloat32(coff + 0, true);
      const minY = cdv.getFloat32(coff + 4, true);
      const maxX = cdv.getFloat32(coff + 8, true);
      const maxY = cdv.getFloat32(coff + 12, true);
      ctx.save();
      ctx.beginPath();
      ctx.rect(minX, minY, Math.max(0, maxX - minX), Math.max(0, maxY - minY));
      ctx.clip();
      clipped = true;
    }
  };

  const traceRoundRect = (x, y, w, h, radiiPacked) => {
    const r0 = Math.min(radiiPacked & 0xFF, w * 0.5, h * 0.5);
    const r1 = Math.min((radiiPacked >>> 8) & 0xFF, w * 0.5, h * 0.5);
    const r2 = Math.min((radiiPacked >>> 16) & 0xFF, w * 0.5, h * 0.5);
    const r3 = Math.min((radiiPacked >>> 24) & 0xFF, w * 0.5, h * 0.5);
    ctx.beginPath();
    if (ctx.roundRect) {
      ctx.roundRect(x, y, w, h, [r0, r1, r2, r3]);
    } else {
      ctx.rect(x, y, w, h);
    }
  };

  for (let b = 0; b < batchCount; b++) {
    const boff = b * 16;
    const startInstance = bdv.getUint32(boff, true);
    const instanceCount = bdv.getUint32(boff + 4, true);
    const textureId = bdv.getUint32(boff + 8, true);
    const end = Math.min(primCount, startInstance + instanceCount);

    for (let i = startInstance; i < end; i++) {
      const off = i * 64;
      const x = pdv.getFloat32(off + 0, true);
      const y = pdv.getFloat32(off + 4, true);
      const w = pdv.getFloat32(off + 8, true);
      const h = pdv.getFloat32(off + 12, true);
      const u0 = pdv.getFloat32(off + 16, true);
      const v0 = pdv.getFloat32(off + 20, true);
      const u1 = pdv.getFloat32(off + 24, true);
      const v1 = pdv.getFloat32(off + 28, true);
      const fill = pdv.getUint32(off + 32, true);
      const border = pdv.getUint32(off + 36, true);
      const radii = pdv.getUint32(off + 40, true);
      const flagsAndClip = pdv.getUint32(off + 44, true);
      const borderW = pdv.getFloat32(off + 48, true);
      const blurR = pdv.getFloat32(off + 52, true);
      const param0 = pdv.getFloat32(off + 56, true);

      const clipIdx = flagsAndClip & 0xFFFF;
      const primType = (flagsAndClip >>> 16) & 0xFF;
      applyClip(clipIdx);

      if (primType === 0) {
        traceRoundRect(x, y, w, h, radii);
        if ((fill >>> 24) > 0) {
          ctx.fillStyle = rgbaCss(fill);
          ctx.fill();
        }
        if (borderW > 0 && (border >>> 24) > 0) {
          const inset = borderW * 0.5;
          traceRoundRect(x + inset, y + inset, Math.max(0, w - borderW), Math.max(0, h - borderW), radii);
          ctx.strokeStyle = rgbaCss(border);
          ctx.lineWidth = borderW;
          ctx.stroke();
        }
      } else if (primType === 1) {
        if (state.atlasCanvas2d && (fill >>> 24) > 0) {
          const sx = Math.floor(u0 * state.atlasSize);
          const sy = Math.floor(v0 * state.atlasSize);
          const sw = Math.max(1, Math.round((u1 - u0) * state.atlasSize));
          const sh = Math.max(1, Math.round((v1 - v0) * state.atlasSize));
          const key = `${fill}|${sx}|${sy}|${sw}|${sh}`;
          let cachedGlyph = state.tintedGlyphCache.get(key);
          if (!cachedGlyph) {
            if (state.tintedGlyphCache.size >= 1024) {
              state.tintedGlyphCache.clear();
            }
            cachedGlyph = document.createElement("canvas");
            cachedGlyph.width = sw;
            cachedGlyph.height = sh;
            const gctx = cachedGlyph.getContext("2d");
            gctx.drawImage(state.atlasCanvas2d, sx, sy, sw, sh, 0, 0, sw, sh);
            gctx.globalCompositeOperation = "source-in";
            gctx.fillStyle = rgbaCss(fill);
            gctx.fillRect(0, 0, sw, sh);
            state.tintedGlyphCache.set(key, cachedGlyph);
          }
          ctx.drawImage(cachedGlyph, 0, 0, sw, sh, x, y, w, h);
        }
      } else if (primType === 2) {
        const imgEntry = textureId > 0 ? state.imageCache.get(textureId) : null;
        if (imgEntry && imgEntry.canvas2d) {
          const sx = u0 * imgEntry.width;
          const sy = v0 * imgEntry.height;
          const sw = (u1 - u0) * imgEntry.width;
          const sh = (v1 - v0) * imgEntry.height;
          const alphaByte = (fill >>> 24) & 0xFF;
          const prevSmooth = ctx.imageSmoothingEnabled;
          ctx.imageSmoothingEnabled = false;
          if (radii === 0 && alphaByte === 255) {
            ctx.drawImage(imgEntry.canvas2d, sx, sy, sw, sh, x, y, w, h);
          } else {
            ctx.save();
            if (radii !== 0) {
              traceRoundRect(x, y, w, h, radii);
              ctx.clip();
            }
            ctx.globalAlpha = alphaByte / 255;
            ctx.drawImage(imgEntry.canvas2d, sx, sy, sw, sh, x, y, w, h);
            ctx.restore();
          }
          ctx.imageSmoothingEnabled = prevSmooth;
        }
      } else if (primType === 3) {
        if ((fill >>> 24) > 0 && blurR > 0) {
          ctx.save();
          ctx.shadowColor = rgbaCss(fill);
          ctx.shadowBlur = blurR;
          ctx.shadowOffsetX = 0;
          ctx.shadowOffsetY = 0;
          traceRoundRect(x, y, w, h, radii);
          ctx.fillStyle = rgbaCss(fill);
          ctx.fill();
          ctx.restore();
        }
      } else if (primType === 4) {
        if ((fill >>> 24) > 0 && param0 > 0) {
          ctx.beginPath();
          ctx.moveTo(x, y);
          ctx.lineTo(w, h);
          ctx.strokeStyle = rgbaCss(fill);
          ctx.lineWidth = param0;
          ctx.lineCap = "round";
          ctx.stroke();
        }
      } else if (primType === 5) {
        const r = Math.min(w, h) * 0.5;
        const cx = x + w * 0.5;
        const cy = y + h * 0.5;
        if ((fill >>> 24) > 0 && r > 0) {
          ctx.beginPath();
          ctx.arc(cx, cy, r, 0, Math.PI * 2);
          if (param0 > 0 && param0 < r) {
            ctx.arc(cx, cy, param0, 0, Math.PI * 2, true);
          }
          ctx.fillStyle = rgbaCss(fill);
          ctx.fill();
        }
        if (borderW > 0 && (border >>> 24) > 0 && r > borderW * 0.5) {
          ctx.beginPath();
          ctx.arc(cx, cy, r - borderW * 0.5, 0, Math.PI * 2);
          ctx.strokeStyle = rgbaCss(border);
          ctx.lineWidth = borderW;
          ctx.stroke();
        }
      }
    }
  }

  if (clipped) {
    ctx.restore();
  }
}

export function flushFrame(primitives, primCount, clipRects, clipCount, batches, batchCount, vw, vh, dpr, cursorStyle, clearColor) {
  if (state.backend === "canvas2d") {
    flushFrameCanvas2d(primitives, primCount, clipRects, clipCount, batches, batchCount, vw, vh, dpr, cursorStyle, clearColor);
    return;
  }
  if (!state.device || !state.context || !state.pipeline) return;

  if (cursorStyle !== state.lastCursor && state.canvas) {
    state.lastCursor = cursorStyle;
    state.canvas.style.cursor = CURSOR_MAP[cursorStyle] || "default";
  }

  let needRebind = false;
  if (primCount > state.primCap) {
    while (state.primCap < primCount) state.primCap *= 2;
    state.primBuffer.destroy();
    state.primBuffer = state.device.createBuffer({
      size: state.primCap * 64,
      usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST,
    });
    needRebind = true;
  }

  if (clipCount > state.clipCap) {
    while (state.clipCap < clipCount) state.clipCap *= 2;
    state.clipBuffer.destroy();
    state.clipBuffer = state.device.createBuffer({
      size: state.clipCap * 16,
      usage: GPUBufferUsage.STORAGE | GPUBufferUsage.COPY_DST,
    });
    needRebind = true;
  }

  if (needRebind) {
    rebuildGroup0();
  }

  uniformScratch[0] = vw;
  uniformScratch[1] = vh;
  uniformScratch[2] = dpr;
  uniformScratch[3] = 0;
  state.device.queue.writeBuffer(state.uniformBuffer, 0, uniformScratch);

  if (primCount > 0) {
    state.device.queue.writeBuffer(state.primBuffer, 0, primitives.buffer, primitives.byteOffset, primCount * 64);
  }
  if (clipCount > 0) {
    state.device.queue.writeBuffer(state.clipBuffer, 0, clipRects.buffer, clipRects.byteOffset, clipCount * 16);
  }

  const r = ((clearColor & 0xFF) / 255);
  const g = (((clearColor >> 8) & 0xFF) / 255);
  const b = (((clearColor >> 16) & 0xFF) / 255);
  const a = (((clearColor >> 24) & 0xFF) / 255);

  const textureView = state.context.getCurrentTexture().createView();
  const encoder = state.device.createCommandEncoder();
  const pass = encoder.beginRenderPass({
    colorAttachments: [{
      view: textureView,
      clearValue: { r: r * a, g: g * a, b: b * a, a },
      loadOp: "clear",
      storeOp: "store",
    }],
  });

  if (batchCount > 0 && primCount > 0) {
    pass.setPipeline(state.pipeline);
    pass.setBindGroup(0, state.group0);

    const dv = new DataView(batches.buffer, batches.byteOffset, batchCount * 16);
    let boundTexId = -1;

    for (let i = 0; i < batchCount; i++) {
      const off = i * 16;
      const startInstance = dv.getUint32(off, true);
      const instanceCount = dv.getUint32(off + 4, true);
      const textureId = dv.getUint32(off + 8, true);

      if (instanceCount === 0) continue;

      if (textureId !== boundTexId) {
        boundTexId = textureId;
        const entry = textureId === 0 ? null : state.imageTextures.get(textureId);
        pass.setBindGroup(1, entry ? entry.bindGroup : state.defaultImageGroup);
      }

      pass.draw(6, instanceCount, 0, startInstance);
    }
  }

  pass.end();
  state.device.queue.submit([encoder.finish()]);
}

export function uploadImageTexture(textureId, rgba, width, height) {
  if (textureId <= 0 || width <= 0 || height <= 0) return;

  const copyBytes = new Uint8Array(rgba.buffer, rgba.byteOffset, width * height * 4);

  if (state.backend === "canvas2d") {
    let cached = state.imageCache.get(textureId);
    if (cached && cached.canvas2d && cached.width === width && cached.height === height) {
      if (!cached.ctx2d) cached.ctx2d = cached.canvas2d.getContext("2d");
      if (!cached.imageData) cached.imageData = cached.ctx2d.createImageData(width, height);
      cached.imageData.data.set(copyBytes);
      cached.ctx2d.putImageData(cached.imageData, 0, 0);
      return;
    }
    const c = createCanvas2dFromRgba(copyBytes, width, height);
    const cctx = c.getContext("2d");
    const imgData = cctx.createImageData(width, height);
    imgData.data.set(copyBytes);
    cctx.putImageData(imgData, 0, 0);
    state.imageCache.set(textureId, { rgba: null, width, height, canvas2d: c, ctx2d: cctx, imageData: imgData });
    return;
  }

  if (state.backend === "none" || !state.device) {
    const ownedCopy = new Uint8Array(copyBytes);
    state.imageCache.set(textureId, { rgba: ownedCopy, width, height, canvas2d: null, ctx2d: null, imageData: null });
    return;
  }

  const existing = state.imageTextures.get(textureId);
  if (existing && existing.width === width && existing.height === height) {
    state.device.queue.writeTexture(
      { texture: existing.texture },
      copyBytes,
      { bytesPerRow: width * 4 },
      [width, height, 1]
    );
    return;
  }

  if (existing) {
    existing.texture.destroy();
  }

  const texture = state.device.createTexture({
    size: [width, height, 1],
    format: "rgba8unorm",
    usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST,
  });

  state.device.queue.writeTexture(
    { texture },
    copyBytes,
    { bytesPerRow: width * 4 },
    [width, height, 1]
  );

  const bindGroup = state.device.createBindGroup({
    layout: state.group1Layout,
    entries: [
      { binding: 0, resource: texture.createView() },
      { binding: 1, resource: state.imageSampler },
    ],
  });

  state.imageTextures.set(textureId, { texture, bindGroup, width, height });
}

export function destroyImageTexture(textureId) {
  state.imageCache.delete(textureId);
  const existing = state.imageTextures.get(textureId);
  if (existing) {
    existing.texture.destroy();
    state.imageTextures.delete(textureId);
  }
}

export function drainInputEvents(outEvents, maxEvents) {
  const count = Math.min(maxEvents, state.inputQueue.length);
  if (count <= 0) return 0;
  const dv = new DataView(outEvents.buffer, outEvents.byteOffset, outEvents.byteLength);
  for (let i = 0; i < count; i++) {
    const ev = state.inputQueue[i];
    const off = i * 24;
    dv.setUint32(off + 0, ev.type >>> 0, true);
    dv.setUint32(off + 4, ev.modifiers >>> 0, true);
    dv.setUint32(off + 8, ev.code >>> 0, true);
    dv.setUint32(off + 12, ev.extra >>> 0, true);
    dv.setFloat32(off + 16, ev.x, true);
    dv.setFloat32(off + 20, ev.y, true);
  }
  state.inputQueue.splice(0, count);
  return count;
}

export function syncTextInputRegions(rects, count) {
  state.textInputRegions.length = 0;
  if (count <= 0 || !rects) return;
  const dv = new DataView(rects.buffer, rects.byteOffset, Math.min(rects.byteLength, count * 16));
  const n = Math.min(count, Math.floor(dv.byteLength / 16));
  for (let i = 0; i < n; i++) {
    const off = i * 16;
    state.textInputRegions.push({
      x: dv.getFloat32(off + 0, true),
      y: dv.getFloat32(off + 4, true),
      w: dv.getFloat32(off + 8, true),
      h: dv.getFloat32(off + 12, true),
    });
  }
}

function ensureHiddenInput() {
  if (state.hiddenInput || typeof document === "undefined") return state.hiddenInput;
  const el = document.createElement("textarea");
  el.setAttribute("aria-hidden", "true");
  el.setAttribute("autocapitalize", "off");
  el.setAttribute("autocomplete", "off");
  el.setAttribute("autocorrect", "off");
  el.setAttribute("spellcheck", "false");
  el.setAttribute("enterkeyhint", "done");
  el.setAttribute("inputmode", "text");
  // font-size:16px prevents iOS Safari auto-zoom; opacity:0.001 keeps element focusable on iOS/Android
  el.style.cssText = "position:fixed;left:0;top:0;width:2px;height:24px;font-size:16px;line-height:20px;opacity:0.001;color:transparent;background:transparent;caret-color:transparent;pointer-events:none;border:0;padding:0;margin:0;resize:none;overflow:hidden;z-index:-1;";
  document.body.appendChild(el);
  resetHiddenInputSentinel(el);

  el.addEventListener("compositionstart", () => {
    state.isComposing = true;
  });

  el.addEventListener("compositionend", (e) => {
    state.isComposing = false;
    const raw = e.data || el.value || "";
    const committed = raw.replace(/\u200B/g, "");
    resetHiddenInputSentinel(el);
    if (committed) {
      state.pendingTextPayloads.push(committed);
      pushEvent(EV_IME_COMMIT, 0, 0, committed.length, 0, 0);
    }
  });

  el.addEventListener("paste", (e) => {
    e.preventDefault();
    const text = e.clipboardData ? e.clipboardData.getData("text/plain") : "";
    resetHiddenInputSentinel(el);
    if (text) {
      state.pendingTextPayloads.push(text);
      pushEvent(EV_CLIPBOARD_PASTE, 0, 0, text.length, 0, 0);
    }
  });

  el.addEventListener("input", (e) => {
    if (state.isComposing) return;
    const inputType = e.inputType || "";
    if (inputType === "insertFromPaste") {
      resetHiddenInputSentinel(el);
      return;
    }

    if (inputType === "deleteContentBackward" || (inputType === "" && el.value === "")) {
      if (!state.lastKeyHandledEdit) {
        pushEvent(EV_KEY_DOWN, 0, 8, 0, 0, 0);
        pushEvent(EV_KEY_UP, 0, 8, 0, 0, 0);
      }
      state.lastKeyHandledEdit = false;
      resetHiddenInputSentinel(el);
      return;
    }

    if (inputType === "deleteWordBackward") {
      if (!state.lastKeyHandledEdit) {
        pushEvent(EV_KEY_DOWN, 2, 8, 0, 0, 0);
        pushEvent(EV_KEY_UP, 0, 8, 0, 0, 0);
      }
      state.lastKeyHandledEdit = false;
      resetHiddenInputSentinel(el);
      return;
    }

    if (inputType === "deleteContentForward") {
      if (!state.lastKeyHandledEdit) {
        pushEvent(EV_KEY_DOWN, 0, 46, 0, 0, 0);
        pushEvent(EV_KEY_UP, 0, 46, 0, 0, 0);
      }
      state.lastKeyHandledEdit = false;
      resetHiddenInputSentinel(el);
      return;
    }

    if (inputType === "insertLineBreak" || inputType === "insertParagraph") {
      if (!state.lastKeyHandledEdit) {
        pushEvent(EV_KEY_DOWN, 0, 13, 0, 0, 0);
        pushEvent(EV_KEY_UP, 0, 13, 0, 0, 0);
      }
      state.lastKeyHandledEdit = false;
      resetHiddenInputSentinel(el);
      return;
    }

    const cleaned = (el.value || "").replace(/\u200B/g, "");
    resetHiddenInputSentinel(el);
    if (!cleaned) return;

    if (state.lastKeyEmittedChar && cleaned.length === 1) {
      state.lastKeyEmittedChar = false;
      return;
    }
    state.lastKeyEmittedChar = false;

    if (cleaned === "\n" || cleaned === "\r\n") {
      if (!state.lastKeyHandledEdit) {
        pushEvent(EV_KEY_DOWN, 0, 13, 0, 0, 0);
        pushEvent(EV_KEY_UP, 0, 13, 0, 0, 0);
      }
      state.lastKeyHandledEdit = false;
      return;
    }

    state.pendingTextPayloads.push(cleaned);
    pushEvent(EV_IME_COMMIT, 0, 0, cleaned.length, 0, 0);
  });

  state.hiddenInput = el;
  return el;
}

export function syncTextInputBridge(active, x, y, w, h) {
  if (!state.canvas) return;
  if (active) {
    const el = ensureHiddenInput();
    if (el) {
      const r = state.canvas.getBoundingClientRect();
      const clampedX = Math.max(0, Math.min(state.viewportW - 4, x));
      const clampedY = Math.max(0, Math.min(state.viewportH - 24, y));
      el.style.left = `${Math.round(r.left + clampedX)}px`;
      el.style.top = `${Math.round(r.top + clampedY)}px`;
      el.style.height = `${Math.max(20, Math.round(h))}px`;
      resetHiddenInputSentinel(el);
      if (document.activeElement !== el) {
        try {
          el.focus({ preventScroll: true });
        } catch {
          el.focus();
        }
      }
    }
    if (!state.caretBlinkTimer) {
      state.caretBlinkTimer = setInterval(() => {
        if (!state.disposed && state.frameHandler) wakeRenderer();
      }, 530);
    }
  } else {
    if (state.hiddenInput && document.activeElement === state.hiddenInput) {
      state.isComposing = false;
      resetHiddenInputSentinel(state.hiddenInput);
      state.hiddenInput.blur();
    }
    if (state.caretBlinkTimer) {
      clearInterval(state.caretBlinkTimer);
      state.caretBlinkTimer = 0;
    }
  }
}
export function drainTextPayload() { return state.pendingTextPayloads.length ? state.pendingTextPayloads.shift() : null; }
export function setClipboardText(text) {
  if (typeof navigator !== "undefined" && navigator.clipboard && navigator.clipboard.writeText) {
    navigator.clipboard.writeText(text).catch(() => {});
  }
}
export function downloadTextFile(filename, content) {
  const blob = new Blob([content], { type: "text/plain;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = filename || "document.txt";
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
export function openTextFile() {
  return new Promise((resolve) => {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = ".txt,.md,.cs,.json,.log,.csv,text/*";
    input.onchange = async () => {
      const file = input.files && input.files[0];
      if (!file) { resolve(null); return; }
      const text = await file.text();
      resolve(`${file.name}\0${text}`);
    };
    input.oncancel = () => resolve(null);
    input.click();
  });
}

function ensureAtlasContext(w, h) {
  if (!state.atlasCtx) {
    const c = typeof OffscreenCanvas !== "undefined" ? new OffscreenCanvas(Math.max(128, w), Math.max(128, h)) : document.createElement("canvas");
    c.width = Math.max(128, w);
    c.height = Math.max(128, h);
    state.atlasCtx = c.getContext("2d", { willReadFrequently: true });
  } else if (state.atlasCtx.canvas.width < w || state.atlasCtx.canvas.height < h) {
    state.atlasCtx.canvas.width = Math.max(state.atlasCtx.canvas.width, w);
    state.atlasCtx.canvas.height = Math.max(state.atlasCtx.canvas.height, h);
  }
  return state.atlasCtx;
}

function resetGlyphAtlas(grow = false) {
  state.tintedGlyphCache.clear();
  if (state.backend === "canvas2d" && state.atlasCanvas2d && state.atlasCtx2d) {
    if (grow && state.atlasSize < 4096) {
      state.atlasSize = 4096;
      state.atlasCanvas2d.width = state.atlasSize;
      state.atlasCanvas2d.height = state.atlasSize;
    } else {
      state.atlasCtx2d.clearRect(0, 0, state.atlasSize, state.atlasSize);
    }
    state.atlasPenX = 2;
    state.atlasPenY = 2;
    state.atlasShelfH = 0;
    return;
  }
  if (!state.device) return;
  if (grow && state.atlasSize < 4096) {
    state.atlasSize = 4096;
    state.atlasTex.destroy();
    state.atlasTex = state.device.createTexture({
      size: [state.atlasSize, state.atlasSize, 1],
      format: "r8unorm",
      usage: GPUTextureUsage.TEXTURE_BINDING | GPUTextureUsage.COPY_DST,
    });
    rebuildGroup0();
  }
  state.atlasPenX = 2;
  state.atlasPenY = 2;
  state.atlasShelfH = 0;
}

export function requestGlyphs(fontFamily, fontSize, dpr, codepoints, outMetrics) {
  const isCanvas2d = state.backend === "canvas2d" && state.atlasCtx2d;
  const isWebGpu = state.backend === "webgpu" && state.device && state.atlasTex;
  if (!isCanvas2d && !isWebGpu) return 0;
  const count = codepoints.length;
  if (count === 0) return 0;

  const scale = Math.max(0.5, dpr || state.dpr || 1);
  const physSize = Math.max(6, Math.round(fontSize * scale));
  const fontStack = fontFamily === 1
    ? "ui-monospace, 'Cascadia Mono', 'SFMono-Regular', Consolas, monospace"
    : "system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif";
  const fontCss = `${physSize}px ${fontStack}`;

  const ctx = ensureAtlasContext(Math.ceil(physSize * 3), Math.ceil(physSize * 2.5));
  ctx.font = fontCss;
  ctx.textBaseline = "alphabetic";
  ctx.fillStyle = "#ffffff";

  const dv = new DataView(outMetrics.buffer, outMetrics.byteOffset, outMetrics.byteLength);
  let written = 0;
  let resetHappened = false;

  for (let i = 0; i < count; i++) {
    const cp = codepoints[i];
    const ch = String.fromCodePoint(cp);
    ctx.font = fontCss;
    const tm = ctx.measureText(ch);
    const advPhys = tm.width;

    const leftB = Math.ceil(tm.actualBoundingBoxLeft || 0);
    const rightB = Math.ceil(tm.actualBoundingBoxRight || advPhys);
    const ascB = Math.ceil(tm.actualBoundingBoxAscent || physSize * 0.8);
    const descB = Math.ceil(tm.actualBoundingBoxDescent || physSize * 0.2);

    const glyphW = Math.max(0, leftB + rightB);
    const glyphH = Math.max(0, ascB + descB);

    let u0 = 0, v0 = 0, u1 = 0, v1 = 0;
    let outW = 0, outH = 0, bearingX = 0, bearingY = 0;

    if (glyphW > 0 && glyphH > 0 && ch !== " " && ch !== "\t") {
      const boxW = glyphW + 2;
      const boxH = glyphH + 2;

      if (state.atlasPenX + boxW + 2 > state.atlasSize) {
        state.atlasPenX = 2;
        state.atlasPenY += state.atlasShelfH + 2;
        state.atlasShelfH = 0;
      }
      if (state.atlasPenY + boxH + 2 > state.atlasSize) {
        resetGlyphAtlas(state.atlasSize < 4096);
        resetHappened = true;
      }

      const ax = state.atlasPenX;
      const ay = state.atlasPenY;
      state.atlasPenX += boxW + 2;
      if (boxH > state.atlasShelfH) state.atlasShelfH = boxH;

      ensureAtlasContext(boxW, boxH);
      ctx.font = fontCss;
      ctx.textBaseline = "alphabetic";
      ctx.fillStyle = "#ffffff";
      ctx.clearRect(0, 0, boxW, boxH);
      ctx.fillText(ch, 1 + leftB, 1 + ascB);

      if (isCanvas2d) {
        state.atlasCtx2d.clearRect(ax, ay, boxW, boxH);
        state.atlasCtx2d.drawImage(ctx.canvas, 0, 0, boxW, boxH, ax, ay, boxW, boxH);
      } else {
        const img = ctx.getImageData(0, 0, boxW, boxH).data;
        const needed = boxW * boxH;
        if (!state.atlasScratch || state.atlasScratch.length < needed) {
          state.atlasScratch = new Uint8Array(Math.max(4096, needed));
        }
        const alphaBuf = state.atlasScratch;
        for (let p = 0; p < needed; p++) {
          alphaBuf[p] = img[p * 4 + 3];
        }

        state.device.queue.writeTexture(
          { texture: state.atlasTex, origin: [ax, ay, 0] },
          alphaBuf.subarray(0, needed),
          { bytesPerRow: boxW },
          [boxW, boxH, 1]
        );
      }

      const invSize = 1.0 / state.atlasSize;
      u0 = (ax + 1) * invSize;
      v0 = (ay + 1) * invSize;
      u1 = (ax + 1 + glyphW) * invSize;
      v1 = (ay + 1 + glyphH) * invSize;
      outW = glyphW / scale;
      outH = glyphH / scale;
      bearingX = -leftB / scale;
      bearingY = ascB / scale;
    }

    const off = written * 40;
    if (off + 40 > outMetrics.byteLength) break;
    dv.setUint32(off + 0, cp >>> 0, true);
    dv.setFloat32(off + 4, u0, true);
    dv.setFloat32(off + 8, v0, true);
    dv.setFloat32(off + 12, u1, true);
    dv.setFloat32(off + 16, v1, true);
    dv.setFloat32(off + 20, advPhys / scale, true);
    dv.setFloat32(off + 24, bearingX, true);
    dv.setFloat32(off + 28, bearingY, true);
    dv.setFloat32(off + 32, outW, true);
    dv.setFloat32(off + 36, outH, true);
    written++;
  }

  return resetHappened ? -written : written;
}

export function pingSpan(input, output) {
  if (output.length >= input.length) {
    output.set(input);
    return input.length;
  }
  return -1;
}
