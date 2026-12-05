// Rebuilds catalog.json from the releases that exist, so the catalog can only move forward.
//   node tools/catalog/rebuild.mjs --repo owner/name --existing catalog.json --out catalog.json
//   (tests: --releases file.json instead of asking GitHub, --nofetch to skip checksum downloads)
//
// Rules
//   - Nothing already in the catalog is dropped.
//   - A release adds an app that is missing, or replaces an entry only when its version is newer.
//   - Same version: the existing entry is kept and only its empty fields are filled.
//   - An app id is the tag without its "-v<version>" tail; a plain "v<version>" tag is the Hub.
import fs from "node:fs";
import { execFileSync } from "node:child_process";

const args = Object.fromEntries(process.argv.slice(2).reduce((a, x, i, all) => {
  if (x.startsWith("--")) a.push([x.slice(2), all[i + 1] && !all[i + 1].startsWith("--") ? all[i + 1] : true]);
  return a;
}, []));

export function cmp(a, b) {
  const pa = String(a).split(/[-+]/)[0].split(".").map((n) => parseInt(n, 10) || 0);
  const pb = String(b).split(/[-+]/)[0].split(".").map((n) => parseInt(n, 10) || 0);
  for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
    const d = (pa[i] || 0) - (pb[i] || 0);
    if (d) return d < 0 ? -1 : 1;
  }
  const ra = String(a).includes("-"), rb = String(b).includes("-");
  return ra === rb ? 0 : ra ? -1 : 1;
}

export function parseTag(tag) {
  let m = tag.match(/^v(\d[^\s]*)$/);
  if (m) return { id: "appshub", version: m[1] };
  m = tag.match(/^(.+)-v(\d[^\s]*)$/);
  if (m) return { id: m[1], version: m[2] };
  return null;
}

export function splitNotes(body) {
  let text = String(body || "").replace(/\r\n/g, "\n");
  const cut = text.indexOf("\n---\n");
  if (cut >= 0) text = text.slice(0, cut);
  const parts = text.split(/^##\s*العربية\s*$/m);
  const en = parts[0].replace(/^##\s*English\s*$/m, "").replace(/^#\s.*$/m, "").trim();
  const ar = parts.length > 1 ? parts.slice(1).join("\n").trim() : "";
  return { notes: en, notesAr: ar };
}

export function entryFromRelease(rel, repo, sums) {
  const info = parseTag(rel.tag_name || "");
  if (!info || rel.draft) return null;
  const zip = (rel.assets || []).find((a) => /\.zip$/i.test(a.name) && /win-x64/i.test(a.name) && !/public/i.test(a.name));
  if (!zip) return null;
  const url = (n) => `https://github.com/${repo}/releases/download/${rel.tag_name}/${n}`;
  let sha = String(zip.digest || "").replace(/^sha256:/, "").toLowerCase();
  if (!sha && sums) {
    const line = sums.split("\n").find((l) => l.includes(zip.name));
    if (line) sha = line.trim().split(/\s+/)[0].toLowerCase();
  }
  const icon = (rel.assets || []).find((a) => /-icon-256\.png$/i.test(a.name));
  const shots = (rel.assets || []).filter((a) => new RegExp("^" + info.id + "-.*\\.(png|jpg)$", "i").test(a.name) && !/icon/i.test(a.name)).map((a) => url(a.name));
  const { notes, notesAr } = splitNotes(rel.body);
  return {
    id: info.id, version: info.version, tag: rel.tag_name, asset: zip.name, size: zip.size || 0, sha256: sha,
    prerelease: !!rel.prerelease || info.version.includes("-"), published: rel.published_at || "",
    notes: notes || `${info.id} ${info.version}`, notesAr, screenshots: shots, icon: icon ? url(icon.name) : "",
    // The top-level asset/size/sha256 stay: an installed 0.1.31 reads only those.
    platforms: ["windows-x64"],
    downloads: { "windows-x64": { asset: zip.name, size: zip.size || 0, sha256: sha } },
  };
}

export function merge(existing, rebuilt) {
  const byId = new Map();
  for (const e of existing) byId.set(e.id, e);
  for (const r of rebuilt) {
    const have = byId.get(r.id);
    if (!have) { byId.set(r.id, r); continue; }
    const c = cmp(r.version, have.version);
    if (c > 0) { byId.set(r.id, Object.assign({}, r)); continue; }
    if (c === 0) for (const k of Object.keys(r)) {
      const v = have[k];
      if (v === undefined || v === "" || v === 0 || (Array.isArray(v) && v.length === 0)) have[k] = r[k];
    }
  }
  return [...byId.values()].sort((a, b) => a.id.localeCompare(b.id));
}

async function main() {
  const repo = args.repo || process.env.GITHUB_REPOSITORY;
  const existingPath = args.existing || "catalog.json";
  const out = args.out || existingPath;
  let existing = [];
  if (fs.existsSync(existingPath)) {
    try { existing = JSON.parse(fs.readFileSync(existingPath, "utf8").replace(/^\uFEFF/, "")).apps || []; } catch (_) { existing = []; }
  }

  let releases;
  if (args.releases) releases = JSON.parse(fs.readFileSync(args.releases, "utf8"));
  else releases = JSON.parse(execFileSync("gh", ["api", `repos/${repo}/releases?per_page=100`, "--paginate", "--slurp"], { encoding: "utf8", maxBuffer: 1 << 26 })).flat();

  // Newest release of each app is enough: older ones are never offered.
  const newest = new Map();
  for (const rel of releases) {
    const info = parseTag(rel.tag_name || "");
    if (!info || rel.draft) continue;
    const cur = newest.get(info.id);
    if (!cur || cmp(info.version, cur.version) > 0) newest.set(info.id, { version: info.version, rel });
  }

  const rebuilt = [];
  for (const { rel } of newest.values()) {
    let sums = "";
    const zip = (rel.assets || []).find((a) => /\.zip$/i.test(a.name) && /win-x64/i.test(a.name) && !/public/i.test(a.name));
    if (zip && !zip.digest && !args.nofetch) {
      const s = (rel.assets || []).find((a) => a.name === "SHA256SUMS.txt");
      if (s) { try { sums = await (await fetch(s.browser_download_url)).text(); } catch (_) { /* leave empty */ } }
    }
    const e = entryFromRelease(rel, repo, sums);
    if (e && e.sha256) rebuilt.push(e);
    else if (e) console.log(`catalog: ${e.id} ${e.version} skipped, no checksum found`);
  }

  const apps = merge(existing, rebuilt);
  if (apps.length < existing.length) { console.error("catalog: would lose entries, refusing"); process.exit(1); }
  fs.writeFileSync(out, JSON.stringify({ generated: new Date().toISOString(), apps }, null, 2) + "\n", "utf8");
  console.log(`catalog: ${existing.length} existing, ${rebuilt.length} from releases, ${apps.length} written: ` + apps.map((a) => `${a.id} ${a.version}`).join(", "));
}

// Compared by file name: on Windows argv[1] is a drive path, never equal to a file:// URL.
if (/rebuild\.mjs$/.test(process.argv[1] || "")) await main();
