// Builds the two files the installer uses from docs/INSTRUCTIONS.md and refuses to go on if the
// document is not right. Arabic section first, English after, both present, both long enough.
//   installer/instructions.rtf  the page shown before install (Arabic paragraphs right-to-left)
//   installer/instructions.txt  plain copy installed into the app folder (UTF-8 with BOM)
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "../..");
const fail = (m) => { console.error("instructions: " + m); process.exit(1); };

const src = path.join(root, "docs/INSTRUCTIONS.md");
if (!fs.existsSync(src)) fail("docs/INSTRUCTIONS.md is missing");
const md = fs.readFileSync(src, "utf8").replace(/\r\n/g, "\n");

const ai = md.indexOf("## العربية");
const ei = md.indexOf("## English");
if (ai < 0 || ei < 0) fail("both a '## العربية' and a '## English' section are needed");
if (ai > ei) fail("the Arabic section must come before the English one");
const arText = md.slice(ai, ei);
const enText = md.slice(ei);
if (/[\u0600-\u06FF]/.test(enText)) fail("the English section contains Arabic letters");
if (arText.length < 400 || enText.length < 400) fail("a section is under 400 characters");

function esc(text) {
  let out = "";
  for (const ch of text) {
    const c = ch.codePointAt(0);
    if (ch === "\\" || ch === "{" || ch === "}") out += "\\" + ch;
    else if (c < 128) out += ch;
    else if (c > 0xffff) {
      const v = c - 0x10000;
      for (const u of [0xd800 + (v >> 10), 0xdc00 + (v & 0x3ff)]) out += "\\u" + (u - 65536) + "?";
    } else out += "\\u" + (c > 32767 ? c - 65536 : c) + "?";
  }
  return out;
}

function section(block, rtl) {
  const par = rtl ? "\\pard\\rtlpar\\qr\\sa120" : "\\pard\\ltrpar\\ql\\sa120";
  const run = rtl ? "\\rtlch" : "\\ltrch";
  const lines = block.split("\n").slice(1);
  let out = "";
  for (const raw of lines) {
    const line = raw.trimEnd();
    if (!line.trim()) continue;
    let m;
    if ((m = line.match(/^###\s+(.*)$/))) {
      out += `${par}\\sb200 ${run}\\b\\fs28 ${esc(m[1])}\\b0\\fs22\\par\n`;
    } else if ((m = line.match(/^-\s+(.*)$/))) {
      out += `${par} ${run} ${esc("\u2022 " + m[1])}\\par\n`;
    } else {
      out += `${par} ${run} ${esc(line)}\\par\n`;
    }
  }
  return out;
}

const arRtf = section(arText, true);
const enRtf = section(enText, false);
const title = `\\pard\\rtlpar\\qr\\sa200 \\rtlch\\b\\fs36 ${esc("Matbo's Hub: التعليمات")}\\b0\\fs22\\par\n`;
const divider = `\\pard\\ltrpar\\ql\\sb300\\sa200 \\ltrch\\b\\fs36 English\\b0\\fs22\\par\n`;
const rtf = "{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1{\\fonttbl{\\f0\\fnil\\fcharset0 Segoe UI;}}\\fs22\n" +
  title + arRtf + divider + enRtf + "}";

if (!rtf.includes("\\rtlpar")) fail("the Arabic block lacks \\rtlpar");
const rtfAr = rtf.indexOf("\\rtlpar");
const rtfEn = rtf.indexOf("\\ltrpar");
if (rtfAr < 0 || rtfEn < 0 || rtfAr > rtfEn) fail("in the RTF the Arabic block must come before the English one");
const arBlock = rtf.slice(rtfAr, rtfEn);
const enBlock = rtf.slice(rtfEn);
if (arBlock.length < 400 || enBlock.length < 400) fail("an RTF block is under 400 characters");
if (/\\ltrpar/.test(arBlock) || /\\rtlpar/.test(enBlock)) fail("paragraph directions are mixed inside a block");

const out = path.join(root, "installer");
fs.mkdirSync(out, { recursive: true });
fs.writeFileSync(path.join(out, "instructions.rtf"), rtf, "ascii");
fs.writeFileSync(path.join(out, "instructions.txt"), "\uFEFF" + md.replace(/\n/g, "\r\n"), "utf8");
console.log(`instructions: rtf ${rtf.length} bytes, txt written, Arabic ${arText.length} chars, English ${enText.length} chars`);
