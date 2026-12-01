const SAVE_KEY = "doomsharp-imgui-save";

let audio = null;
let audioReady = false;
const voices = new Set();
let musicBuffer = null;
let musicName = null;
let musicVoice = null;
let pendingMusicBytes = null;
let pendingMusicSampleRate = 0;

let canvasSelector = "#canvas";
let vpX = 0, vpY = 0, vpW = 0, vpH = 0;
let listenersAttached = false;
let awaitingMouse = true;
let mouseDeltaX = 0;
let mouseFireDown = false;

function getCanvas() {
  return typeof document !== "undefined" ? document.querySelector(canvasSelector) : null;
}

export async function fetchWad(url) {
  const response = await fetch(url);
  if (!response.ok) {
    throw new Error(`HTTP ${response.status} fetching ${url}`);
  }
  return new Uint8Array(await response.arrayBuffer());
}

export function pickWadFile() {
  return new Promise((resolve) => {
    const input = document.createElement("input");
    input.type = "file";
    input.accept = ".wad";
    input.onchange = async () => {
      const file = input.files && input.files[0];
      if (!file) {
        resolve(new Uint8Array(0));
        return;
      }
      if (file.size > 64 * 1024 * 1024) {
        resolve(new Uint8Array(0));
        return;
      }
      resolve(new Uint8Array(await file.arrayBuffer()));
    };
    input.oncancel = () => resolve(new Uint8Array(0));
    input.click();
  });
}

export function saveGame(json) {
  try {
    localStorage.setItem(SAVE_KEY, json);
  } catch {}
}

export function loadGame() {
  try {
    return localStorage.getItem(SAVE_KEY);
  } catch {
    return null;
  }
}

export function configureViewportInput(selector, x, y, w, h) {
  canvasSelector = selector || "#canvas";
  vpX = x;
  vpY = y;
  vpW = w;
  vpH = h;

  if (listenersAttached || typeof document === "undefined") return;
  listenersAttached = true;

  document.addEventListener("click", (e) => {
    const c = getCanvas();
    if (!c || e.target !== c) return;
    if (vpW <= 0 || vpH <= 0) return;

    const r = c.getBoundingClientRect();
    const lx = e.clientX - r.left;
    const ly = e.clientY - r.top;
    if (lx < vpX || ly < vpY || lx > vpX + vpW || ly > vpY + vpH) return;

    try {
      audio ??= new AudioContext();
      if (audio.state !== "running") {
        audio.resume().then(() => {
          audioReady = true;
          startMusicVoice();
        }).catch(() => {});
      } else {
        audioReady = true;
        if (!musicVoice) startMusicVoice();
      }
    } catch {}

    if (document.pointerLockElement !== c && c.requestPointerLock) {
      awaitingMouse = true;
      try {
        const res = c.requestPointerLock();
        if (res && typeof res.catch === "function") res.catch(() => {});
      } catch {}
    }
  });

  document.addEventListener("mousemove", (e) => {
    const c = getCanvas();
    if (c && document.pointerLockElement === c && (e.movementX || e.movementY)) {
      if (awaitingMouse) {
        awaitingMouse = false;
        return;
      }
      mouseDeltaX += e.movementX;
    }
  });

  document.addEventListener("mousedown", (e) => {
    const c = getCanvas();
    if (e.button === 0 && c && document.pointerLockElement === c) {
      mouseFireDown = true;
    }
  });

  window.addEventListener("mouseup", (e) => {
    if (e.button === 0) {
      mouseFireDown = false;
    }
  });

  document.addEventListener("pointerlockchange", () => {
    const c = getCanvas();
    if (!c || document.pointerLockElement !== c) {
      mouseDeltaX = 0;
      mouseFireDown = false;
      awaitingMouse = true;
    }
  });
}

export function isPointerLocked() {
  const c = getCanvas();
  return !!(c && document.pointerLockElement === c);
}

export function exitPointerLock() {
  if (typeof document !== "undefined" && document.pointerLockElement) {
    try { document.exitPointerLock(); } catch {}
  }
  mouseDeltaX = 0;
  mouseFireDown = false;
  awaitingMouse = true;
}

export function consumeMouseDeltaX() {
  const d = mouseDeltaX;
  mouseDeltaX = 0;
  return d;
}

export function isMouseFireDown() {
  return mouseFireDown;
}

export function playSound(pcmBytes, sampleRate) {
  if (!audio || !audioReady || audio.state !== "running" || pcmBytes.length < 2) return;
  const sampleCount = (pcmBytes.length / 2) | 0;
  const buffer = audio.createBuffer(1, sampleCount, sampleRate);
  const samples = buffer.getChannelData(0);
  const view = new DataView(pcmBytes.buffer, pcmBytes.byteOffset, pcmBytes.byteLength);
  for (let i = 0; i < sampleCount; i++) {
    samples[i] = view.getInt16(i * 2, true) / 32768;
  }
  const voice = audio.createBufferSource();
  voice.buffer = buffer;
  voice.connect(audio.destination);
  if (voices.size >= 16) {
    const first = voices.values().next().value;
    try { first.stop(); } catch {}
    voices.delete(first);
  }
  voices.add(voice);
  voice.onended = () => {
    voices.delete(voice);
    voice.disconnect();
  };
  voice.start();
}

function decodePendingMusic() {
  if (!audio || !audioReady || !pendingMusicBytes) return;
  const bytes = pendingMusicBytes;
  const sampleRate = pendingMusicSampleRate;
  pendingMusicBytes = null;
  const sampleCount = (bytes.length / 2) | 0;
  musicBuffer = audio.createBuffer(1, sampleCount, sampleRate);
  const samples = musicBuffer.getChannelData(0);
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  for (let i = 0; i < sampleCount; i++) {
    samples[i] = view.getInt16(i * 2, true) / 32768;
  }
}

function startMusicVoice() {
  decodePendingMusic();
  if (!musicBuffer || !audio || !audioReady || audio.state !== "running") return;
  if (musicVoice) {
    try { musicVoice.stop(); } catch {}
    musicVoice.disconnect();
  }
  const voice = audio.createBufferSource();
  voice.buffer = musicBuffer;
  voice.loop = true;
  voice.connect(audio.destination);
  voice.start();
  musicVoice = voice;
}

export function playMusic(name, pcmBytes, sampleRate) {
  if (name === musicName && musicVoice) return;
  musicName = name;
  if (musicVoice) {
    try { musicVoice.stop(); } catch {}
    musicVoice.disconnect();
    musicVoice = null;
  }
  musicBuffer = null;
  pendingMusicBytes = null;
  if (!pcmBytes || pcmBytes.length < 2) return;
  pendingMusicBytes = new Uint8Array(pcmBytes);
  pendingMusicSampleRate = sampleRate;
  if (!audio || !audioReady) return;
  startMusicVoice();
}

export function stopMusic() {
  musicName = null;
  musicBuffer = null;
  pendingMusicBytes = null;
  if (musicVoice) {
    try { musicVoice.stop(); } catch {}
    musicVoice.disconnect();
    musicVoice = null;
  }
  for (const v of voices) {
    try { v.stop(); } catch {}
  }
  voices.clear();
}
