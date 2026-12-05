// Guard: the Hub must never edit Adobe's shared UXP plugin cache (%APPDATA%\Adobe\UXP\PluginsInfo).
// Only UxpCache.cs may mention it, and that file may read it and move back OUR OWN backup, nothing else.
// Usage: node run.js [root]   (root defaults to the repo root; pass an old checkout to see it fail)
const fs = require('fs');
const path = require('path');

const root = path.resolve(process.argv[2] || path.join(__dirname, '..', '..'));
const src = path.join(root, 'src');
const problems = [];

function walk(dir, out) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (e.name === 'bin' || e.name === 'obj') continue;
    const p = path.join(dir, e.name);
    if (e.isDirectory()) walk(p, out);
    else if (e.name.endsWith('.cs')) out.push(p);
  }
  return out;
}

if (!fs.existsSync(src)) { console.error('no src folder under ' + root); process.exit(2); }

for (const f of walk(src, [])) {
  const text = fs.readFileSync(f, 'utf8');
  const rel = path.relative(root, f);
  const isCache = path.basename(f) === 'UxpCache.cs';
  if (!isCache) {
    // Code only: comments may explain why the cache is left alone.
    const code = text.split('\n').filter(l => !/^\s*\/\//.test(l)).join('\n');
    if (/PluginsInfo/.test(code)) problems.push(rel + ': refers to the PluginsInfo cache outside UxpCache.cs');
    if (/RepairCache|PruneBackups|CacheKnowsPanel/.test(code)) problems.push(rel + ': still has the cache repair code');
  } else {
    const code = text.split('\n').filter(l => !/^\s*\/\//.test(l)).join('\n');
    const moves = (code.match(/Directory\.Move\(/g) || []).length;
    if (moves !== 1) problems.push(rel + ': expected exactly one Directory.Move (restoring our own backup), found ' + moves);
    if (/\.Delete\(|WriteAll|File\.Copy|File\.Move|Directory\.CreateDirectory|SetAttributes/.test(code))
      problems.push(rel + ': deletes, writes or creates something; it may only read, and move our backup back');
    if (!/v1\.matbo-\*/.test(code)) problems.push(rel + ': the move is no longer limited to our own v1.matbo-* backup');
  }
}

if (problems.length) {
  console.error('FAIL\n  ' + problems.join('\n  '));
  process.exit(1);
}
console.log('ok: only UxpCache.cs touches the plugin cache, read-only except for putting our own backup back');
