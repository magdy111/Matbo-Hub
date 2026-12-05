// Builds licenses.json for the Hub's Licenses page from what the build actually references:
// every package listed in MatboHub.deps.json, read against its own nuspec in the NuGet cache.
//
//   node tools/licenses/build.mjs --deps publish/MatboHub.deps.json --out publish/licenses.json
//        [--packages <nuget packages folder>]
//
// Licence text comes from the package itself when it ships one (license file), otherwise from
// the standard text for its SPDX expression (MIT, BSD-3-Clause, Apache-2.0), with the
// package's own copyright line. A package whose licence cannot be resolved to text stops the
// build: the release must not go out with a package that has no licence shown.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));

function arg(name, fallback) {
  const i = process.argv.indexOf('--' + name);
  return i >= 0 ? process.argv[i + 1] : fallback;
}

function tag(xml, name) {
  const m = xml.match(new RegExp('<' + name + '(?:\\s[^>]*)?>([\\s\\S]*?)</' + name + '>'));
  return m ? decode(m[1].trim()) : '';
}

function decode(s) {
  return s.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'")
    .replace(/&#169;/g, '\u00a9').replace(/&amp;/g, '&');
}

export function readNuspec(xml) {
  const licenseTag = xml.match(/<license\s+type="(expression|file)"[^>]*>([\s\S]*?)<\/license>/);
  return {
    id: tag(xml, 'id'),
    version: tag(xml, 'version'),
    authors: tag(xml, 'authors'),
    copyright: tag(xml, 'copyright'),
    projectUrl: tag(xml, 'projectUrl'),
    licenseUrl: tag(xml, 'licenseUrl'),
    licenseType: licenseTag ? licenseTag[1] : '',
    license: licenseTag ? decode(licenseTag[2].trim()) : ''
  };
}

const KNOWN = ['MIT', 'BSD-3-Clause', 'Apache-2.0'];

export function resolve(pkgDir, spec, textsDir) {
  const holder = (spec.copyright || '').replace(/^\s*(copyright\s*)?(\(c\)|\u00a9)?\s*/i, '').trim()
    || spec.authors || spec.id;
  if (spec.licenseType === 'file') {
    const file = path.join(pkgDir, spec.license.replace(/\\/g, '/'));
    if (!fs.existsSync(file)) throw new Error(`${spec.id} ${spec.version}: license file ${spec.license} is not in the package`);
    return { expression: 'file: ' + spec.license, text: fs.readFileSync(file, 'utf8').trim() };
  }
  if (spec.licenseType === 'expression') {
    if (KNOWN.includes(spec.license)) {
      const base = fs.readFileSync(path.join(textsDir, spec.license + '.txt'), 'utf8').trim();
      return { expression: spec.license, text: base.replace('{COPYRIGHT}', holder) };
    }
    throw new Error(`${spec.id} ${spec.version}: licence expression "${spec.license}" has no text on file`);
  }
  throw new Error(`${spec.id} ${spec.version}: the nuspec names no licence (licenseUrl only: ${spec.licenseUrl || 'none'})`);
}

export function build(depsPath, packagesDir, textsDir) {
  const deps = JSON.parse(fs.readFileSync(depsPath, 'utf8'));
  const libs = Object.entries(deps.libraries || {}).filter(([, v]) => v.type === 'package');
  const out = [];
  const problems = [];
  for (const [key] of libs) {
    const slash = key.lastIndexOf('/');
    const id = key.slice(0, slash);
    const version = key.slice(slash + 1);
    const dir = path.join(packagesDir, id.toLowerCase(), version);
    try {
      const nuspecFile = path.join(dir, id.toLowerCase() + '.nuspec');
      if (!fs.existsSync(nuspecFile)) throw new Error(`${id} ${version}: no nuspec at ${nuspecFile}`);
      const spec = readNuspec(fs.readFileSync(nuspecFile, 'utf8'));
      const lic = resolve(dir, spec, textsDir);
      out.push({
        id, version,
        authors: spec.authors,
        copyright: spec.copyright,
        projectUrl: spec.projectUrl,
        license: lic.expression,
        text: lic.text
      });
    } catch (e) {
      problems.push(e.message);
    }
  }
  out.sort((a, b) => a.id.localeCompare(b.id));
  return { packages: out, problems };
}

const isMain = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isMain) {
  const depsPath = arg('deps');
  const outPath = arg('out');
  const packagesDir = arg('packages', process.env.NUGET_PACKAGES || path.join(os.homedir(), '.nuget', 'packages'));
  if (!depsPath || !outPath) { console.error('usage: build.mjs --deps FILE --out FILE [--packages DIR]'); process.exit(2); }
  const { packages, problems } = build(depsPath, packagesDir, path.join(here, 'texts'));
  if (problems.length) { console.error('FAIL\n  ' + problems.join('\n  ')); process.exit(1); }
  if (packages.length === 0) { console.error('FAIL\n  deps.json references no packages, so there is nothing to list'); process.exit(1); }
  fs.writeFileSync(outPath, JSON.stringify({ version: 1, packages }, null, 1), 'utf8');
  console.log(`licenses: ${packages.length} packages -> ${outPath}`);
  for (const p of packages) console.log(`  ${p.id} ${p.version}  ${p.license}  (${p.text.length} chars)`);
}
