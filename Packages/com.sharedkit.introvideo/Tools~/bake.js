// Bakes an HTML animation to frames and a video: opens the page in headless Chrome, holds it at each frame's time,
// captures the frame, then has ffmpeg join the frames, and the sound if given, into an MP4.
// Talks to Chrome over its DevTools protocol with Node's own WebSocket and fetch, so it needs no packages.
//
//   node bake.js PAGE.html --out DIR [--name NAME] [--sound FILE.wav] [--fps 60] [--size 1080x1920]
//   node bake.js PAGE.html --out DIR --mux [--name NAME] [--sound FILE.wav] [--fps 60]   # the frames baked already
//
// Writes DIR/frames/0000.png... and DIR/NAME.mp4 (NAME defaults to the page's file name). The page opens from disk,
// so everything it draws must load from there (or be packed into it). It defines:
//
//   window.bake = {
//     prepare(width, height),   // readies the page for baking at that size (hides its controls, say); returns the
//                               // animation's length in ms, or a promise of it
//     at(ms),                   // draws the animation as it is ms in; may return a promise, awaited before the capture
//   };
//
// Every <img> and SVG <image> is decoded before the first frame, so none is caught half drawn.
// CHROME overrides where Chrome is; FFMPEG where ffmpeg is.
const { spawn, execFileSync } = require("child_process");
const fs = require("fs");
const os = require("os");
const path = require("path");
const { pathToFileURL } = require("url");

const CHROME = process.env.CHROME || "C:/Program Files/Google/Chrome/Application/chrome.exe";
const FFMPEG = process.env.FFMPEG || "ffmpeg";
const USAGE = "usage: node bake.js PAGE.html --out DIR [--name NAME] [--sound FILE.wav] [--fps 60] [--size 1080x1920] [--crf 14] [--mux]";

const sleep = ms => new Promise(r => setTimeout(r, ms));

function options(argv) {
  const named = {};
  const loose = [];
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === "--mux") {
      named.mux = true;
    } else if (argv[i].startsWith("--")) {
      if (i + 1 >= argv.length) {
        throw new Error(`${argv[i]} needs a value\n${USAGE}`);
      }
      named[argv[i].slice(2)] = argv[++i];
    } else {
      loose.push(argv[i]);
    }
  }

  if (loose.length !== 1 || !named.out) {
    throw new Error(USAGE);
  }

  const [width, height] = (named.size || "1080x1920").split("x").map(Number);
  const fps = Number(named.fps || 60);
  const crf = Number(named.crf ?? 14);
  if (!(width > 0 && height > 0 && fps > 0)) {
    throw new Error(`a size like 1080x1920 and a positive fps\n${USAGE}`);
  }
  if (!Number.isFinite(crf) || crf < 0 || crf > 51) {
    throw new Error(`CRF must be between 0 and 51\n${USAGE}`);
  }

  const page = path.resolve(loose[0]);
  const out = path.resolve(named.out);
  return {
    page,
    out,
    frames: path.join(out, "frames"),
    video: path.join(out, (named.name || path.basename(page, path.extname(page))) + ".mp4"),
    sound: named.sound ? path.resolve(named.sound) : null,
    fps,
    crf,
    width,
    height,
    mux: !!named.mux,
  };
}

async function devtools(profile, chrome) {
  for (let i = 0; i < 100; i++) {
    if (chrome.exitCode !== null || !chrome.pid) throw new Error("Check the CHROME executable path");
    try {
      const port = Number(fs.readFileSync(path.join(profile, "DevToolsActivePort"), "utf8").split("\n")[0]);
      const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
      const page = targets.find(t => t.type === "page");
      if (page) {
        return page.webSocketDebuggerUrl;
      }
    } catch {
      // Chrome is still starting.
    }
    await sleep(100);
  }
  throw new Error("Chrome did not open its DevTools port");
}

function session(url) {
  const ws = new WebSocket(url);
  const waiting = new Map();
  ws.onclose = () => {
    for (const { reject } of waiting.values()) reject(new Error("Chrome closed during capture"));
    waiting.clear();
  };
  let next = 1;
  ws.onmessage = e => {
    const msg = JSON.parse(e.data);
    if (msg.id && waiting.has(msg.id)) {
      const { resolve, reject } = waiting.get(msg.id);
      waiting.delete(msg.id);
      if (msg.error) {
        reject(new Error(msg.error.message));
      } else {
        resolve(msg.result);
      }
    }
  };
  const send = (method, params = {}) => new Promise((resolve, reject) => {
    const id = next++;
    waiting.set(id, { resolve, reject });
    ws.send(JSON.stringify({ id, method, params }));
  });
  const opened = new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
  return { opened, send, close: () => ws.close() };
}

async function evaluate(send, expression) {
  const r = await send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) {
    throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
  }
  return r.result.value;
}

async function bakeFrames(o) {
  if (!fs.existsSync(o.page)) {
    throw new Error(`no page at ${o.page}`);
  }
  fs.rmSync(o.frames, { recursive: true, force: true });
  fs.mkdirSync(o.frames, { recursive: true });

  const profile = fs.mkdtempSync(path.join(os.tmpdir(), "intro-bake-"));
  const chrome = spawn(CHROME, ["--headless=new", "--remote-debugging-port=0", `--user-data-dir=${profile}`,
    "--hide-scrollbars", "--force-device-scale-factor=1", "about:blank"], { stdio: "ignore" });
  chrome.on("error", error => console.error(error.message));
  const deadline = setTimeout(() => chrome.kill(), 15 * 60 * 1000);
  try {
    const { opened, send, close } = session(await devtools(profile, chrome));
    await opened;
    await send("Emulation.setDeviceMetricsOverride", { width: o.width, height: o.height, deviceScaleFactor: 1, mobile: false });
    await send("Page.enable");
    await send("Page.navigate", { url: pathToFileURL(o.page).href });
    await evaluate(send, `new Promise(r => document.readyState === "complete" ? r() : addEventListener("load", r))`);
    await evaluate(send, `Promise.all([...document.querySelectorAll("img, image")].map(i => new Promise(r => {
      const img = new Image(); img.onload = img.onerror = r; img.src = i.getAttribute("src") || i.getAttribute("href"); })))
      .then(() => new Promise(r => setTimeout(r, 500)))`);
    const length = await evaluate(send, `(async () => {
      if (!window.bake || typeof bake.prepare !== "function" || typeof bake.at !== "function") {
        throw new Error("the page defines no window.bake with prepare(width, height) and at(ms)");
      }
      return await bake.prepare(${o.width}, ${o.height}); })()`);
    if (!(length > 0)) {
      throw new Error(`bake.prepare gave no length in ms: ${length}`);
    }

    const count = Math.round(length / 1000 * o.fps) + 1;
    for (let i = 0; i < count; i++) {
      await evaluate(send, `Promise.resolve(bake.at(${i * 1000 / o.fps})).then(() => true)`);
      const shot = await send("Page.captureScreenshot",
        { format: "png", clip: { x: 0, y: 0, width: o.width, height: o.height, scale: 1 } });
      fs.writeFileSync(path.join(o.frames, `${String(i).padStart(4, "0")}.png`), Buffer.from(shot.data, "base64"));
      if (i % 30 === 0) {
        process.stdout.write(`frame ${i + 1}/${count}\r`);
      }
    }
    close();
    console.log(`${count} frames, ${o.width}×${o.height} at ${o.fps} fps`);
  } finally {
    clearTimeout(deadline);
    if (chrome.pid && chrome.exitCode === null && chrome.signalCode === null) {
      chrome.kill();
      await new Promise(resolve => chrome.once("exit", resolve));
    }
    fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5 });
  }
}

function mux(o) {
  const args = ["-y", "-loglevel", "error", "-framerate", String(o.fps), "-i", path.join(o.frames, "%04d.png")];
  if (o.sound) {
    if (!fs.existsSync(o.sound)) {
      throw new Error(`no sound at ${o.sound}`);
    }
    args.push("-i", o.sound, "-c:a", "aac", "-b:a", "192k", "-shortest");
  }
  // Keep the encoder's frame threading independent of the host CPU count.
  args.push("-c:v", "libx264", "-threads", "8", "-preset", "slow", "-crf", String(o.crf), "-pix_fmt", "yuv420p",
    "-movflags", "+faststart", o.video);
  execFileSync(FFMPEG, args, { stdio: "inherit", timeout: 240000 });
  console.log(o.video);
}

async function main(args) {
  const o = options(args);
  if (!o.mux) {
    await bakeFrames(o);
  }
  mux(o);
}

module.exports = main;
if (require.main === module) {
  main(process.argv.slice(2)).catch(e => { console.error(e.message); process.exit(1); });
}
