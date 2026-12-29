// Inline the SVGs so Chrome can render the local animation, including its canvas lighting.
const fs = require("node:fs");
const path = require("node:path");
const [baker, out, fps = "60"] = process.argv.slice(2);
const svg = path.join(__dirname, "svg");
const pieces = {};
for (const file of fs.readdirSync(svg).sort()) {
  if (file.endsWith(".svg")) {
    pieces[file.slice(0, -4)] = "data:image/svg+xml;base64," + fs.readFileSync(path.join(svg, file)).toString("base64");
  }
}
const original = fs.readFileSync(path.join(__dirname, "logo.html"), "utf8");
const page = original.replace("const href = name => `svg/${name}.svg`;",
  `const embedded = ${JSON.stringify(pieces)};
   const href = name => {
     if (!embedded[name]) throw new Error("Missing studio SVG: " + name);
     return embedded[name];
   };`);
if (page === original) throw new Error("Could not embed the studio artwork.");
const input = path.join(out, "studio.html");
fs.writeFileSync(input, page);
require(baker)([input, "--out", out, "--size", "1920x1080",
   "--name", "Baiyuandian", "--fps", fps, "--crf", "20", "--sound", path.join(__dirname, "sound", "logo.wav")])
  .catch(error => { console.error(error.message); process.exit(1); });
