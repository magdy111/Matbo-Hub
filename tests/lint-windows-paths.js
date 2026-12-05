// Fails on code that only works with Linux-style paths, the bug that turned 0.1.31 red:
// a dynamic import() of a path that is not a file:// URL. Also flags comparing import.meta.url
// to a hand-built file:// string. node tests/lint-windows-paths.js
const fs = require("fs");
const path = require("path");

const root = path.resolve(__dirname, "..");
const skip = new Set(["node_modules", ".git", "dist", "publish", "bin", "obj"]);
const found = [];

function walk(dir) {
  for (const name of fs.readdirSync(dir)) {
    if (skip.has(name)) continue;
    const full = path.join(dir, name);
    const st = fs.statSync(full);
    if (st.isDirectory()) walk(full);
    else if (/\.(js|mjs|cjs)$/.test(name) && full !== __filename) found.push(full);
  }
}
walk(path.join(root, "tests"));
walk(path.join(root, "tools"));
walk(path.join(root, "worker"));

let bad = 0;
for (const file of found) {
  const lines = fs.readFileSync(file, "utf8").split("\n");
  lines.forEach((line, i) => {
    const code = line.replace(/\/\/.*$/, "");
    const m = code.match(/\bimport\(([^)]*)\)/);
    if (m && !/^\s*["'](node:|\.{1,2}\/|https?:)/.test(m[1]) && !/pathToFileURL/.test(m[1])) {
      console.log(`FAIL ${path.relative(root, file)}:${i + 1} import() of a path that is not a file:// URL: ${line.trim()}`);
      bad++;
    }
    if (/import\.meta\.url\s*===?\s*[`"']file:\/\//.test(code) || /file:\/\/\$\{/.test(code)) {
      console.log(`FAIL ${path.relative(root, file)}:${i + 1} file:// URL built by hand: ${line.trim()}`);
      bad++;
    }
  });
}
console.log(bad ? `${bad} problem(s)` : `ok   ${found.length} scripts, no Linux-only path imports`);
process.exit(bad ? 1 : 0);
