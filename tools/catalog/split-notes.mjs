#!/usr/bin/env node
// Splits a release-notes file into the two fields the Hub reads: notes (English) and
// notesAr (Arabic). The Hub shows one or the other, so a single blob with both languages
// in it makes an Arabic-reading user scroll past English and an English-reading user land
// in Arabic.
//
// The split is driven by two markers in the notes file, invisible on the release page:
//
//   <!-- catalog:notes-ar -->
//   ...Arabic notes...
//   <!-- catalog:notes-en -->
//   ...English notes...
//
// A file with no markers is treated as English only, which is what the older notes files are.
//
// Usage:
//   node tools/catalog/split-notes.mjs --in notes.md --out-en notes-en.md --out-ar notes-ar.md [--version 1.0.2]

import fs from 'node:fs';

const MARK_AR = '<!-- catalog:notes-ar -->';
const MARK_EN = '<!-- catalog:notes-en -->';

function arg(name, def = null) {
  const i = process.argv.indexOf('--' + name);
  return i > 0 && process.argv[i + 1] ? process.argv[i + 1] : def;
}

export function splitNotes(raw) {
  const text = String(raw || '').replace(/\r\n/g, '\n');
  const iAr = text.indexOf(MARK_AR);
  const iEn = text.indexOf(MARK_EN);
  if (iAr >= 0 && iEn > iAr) {
    return {
      en: text.slice(iEn + MARK_EN.length).trim(),
      ar: text.slice(iAr + MARK_AR.length, iEn).trim(),
      split: true
    };
  }
  if (iEn >= 0 && iAr < 0) {
    return { en: text.slice(iEn + MARK_EN.length).trim(), ar: '', split: true };
  }
  return { en: text.trim(), ar: '', split: false };
}

function main() {
  const inPath = arg('in');
  const outEn = arg('out-en');
  const outAr = arg('out-ar');
  const version = arg('version');
  if (!inPath || !outEn || !outAr) {
    console.error('usage: node tools/catalog/split-notes.mjs --in notes.md --out-en notes-en.md --out-ar notes-ar.md [--version X]');
    process.exit(2);
  }
  const raw = fs.readFileSync(inPath, 'utf8');
  const { en, ar, split } = splitNotes(raw);
  if (!en) {
    console.error(`no English notes came out of ${inPath}`);
    process.exit(1);
  }
  if (version && !raw.includes(version)) {
    console.log(`warn: ${inPath} does not mention ${version}, so these notes may belong to another release`);
  }
  fs.writeFileSync(outEn, en + '\n');
  fs.writeFileSync(outAr, ar ? ar + '\n' : '');
  console.log(`${inPath}: notes ${en.length} chars, notesAr ${ar.length} chars${split ? '' : ' (no markers: English only)'}`);
}

main();
