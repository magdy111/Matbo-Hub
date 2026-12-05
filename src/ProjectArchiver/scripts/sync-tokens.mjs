// Copies the shared Hub design tokens into ui/tokens.css, so this app reads the
// same tokens as every other app instead of keeping its own copy.
//   node scripts/sync-tokens.mjs <path to the Hub tokens file>
// The app's token names are asserted by test/tokens.js, so a swap that drops or
// renames a token fails npm test instead of shipping a half-styled screen.
import fs from 'node:fs';
import path from 'node:path';
import url from 'node:url';

const here = path.dirname(url.fileURLToPath(import.meta.url));
const target = path.join(here, '..', 'ui', 'tokens.css');
const src = process.argv[2];

if (!src) {
  console.log('usage: node scripts/sync-tokens.mjs <path to the Hub tokens file>');
  console.log('current ui/tokens.css is the local copy; nothing was written.');
  process.exit(0);
}
const text = fs.readFileSync(path.resolve(src), 'utf8');
if (!text.includes('--gutter') || !text.includes('--type-body-size')) {
  console.error('that file does not look like the shared tokens (no --gutter / --type-body-size)');
  process.exit(1);
}
fs.writeFileSync(target, text);
console.log('ui/tokens.css replaced from ' + src);
console.log('now run: npm test');
