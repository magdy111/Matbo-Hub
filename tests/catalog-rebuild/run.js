// The catalog may only move forward. node tests/catalog-rebuild/run.js
const fs = require("fs"), os = require("os"), path = require("path");
const { execFileSync } = require("child_process");
let failed = 0;
const check = (n, ok) => { console.log((ok ? "ok   " : "FAIL ") + n); if (!ok) failed++; };
const d = fs.mkdtempSync(path.join(os.tmpdir(), "cat-"));
const rel = (tag, name, extra = {}) => Object.assign({ tag_name: tag, draft: false, prerelease: false, published_at: "2026-12-05T00:00:00Z", body: "# x\n\n## English\n\n- Hello\n\n## العربية\n\n- مرحبا\n\n---\n\n# instructions",
  assets: [{ name, size: 100, digest: "sha256:" + "ab".repeat(32) }] }, extra);
const releases = [
  rel("v0.1.31", "appshub-win-x64-0.1.31.zip"),
  rel("v0.1.30", "appshub-win-x64-0.1.30.zip"),
  rel("video-assets-v0.1.0", "videoassets-win-x64-0.1.0.zip"),
  rel("project-archiver-v0.2.2", "projectarchiver-win-x64-0.2.2.zip"),
  rel("v0.1.99", "appshub-win-x64-0.1.99.zip", { draft: true }),
];
fs.writeFileSync(path.join(d, "r.json"), JSON.stringify(releases));
// a stale catalog: old hub, only video assets, with a field the rebuild must keep
fs.writeFileSync(path.join(d, "c.json"), JSON.stringify({ apps: [
  { id: "appshub", version: "0.1.22", tag: "v0.1.22", asset: "a.zip", size: 1, sha256: "cd".repeat(32), publicAsset: "p.zip" },
  { id: "video-assets", version: "0.1.0", tag: "video-assets-v0.1.0", asset: "videoassets-win-x64-0.1.0.zip", size: 5, sha256: "ef".repeat(32), notes: "kept", icon: "u" },
  { id: "keepme", version: "9.9.9", tag: "keepme-v9.9.9", asset: "k.zip", size: 1, sha256: "11".repeat(32) } ] }));
execFileSync("node", [path.join(__dirname, "../../tools/catalog/rebuild.mjs"), "--repo", "o/r", "--existing", path.join(d, "c.json"), "--releases", path.join(d, "r.json"), "--out", path.join(d, "o.json"), "--nofetch"]);
const out = JSON.parse(fs.readFileSync(path.join(d, "o.json"), "utf8")).apps;
const by = Object.fromEntries(out.map((a) => [a.id, a]));
check("the archiver, missing from the stale file, is added", by["project-archiver"] && by["project-archiver"].version === "0.2.2");
check("the hub moves forward to the newest non-draft release", by.appshub.version === "0.1.31");
check("a draft is never used", by.appshub.version !== "0.1.99");
check("an app with no release is kept", by.keepme && by.keepme.version === "9.9.9");
check("same version keeps the existing entry's data", by["video-assets"].notes === "kept" && by["video-assets"].size === 5);
check("same version fills an empty field", by["video-assets"].notesAr === "- مرحبا");
check("notes are cut before the instructions", !by.appshub.notes.includes("instructions"));
check("no entry is ever lost", out.length === 4);
// run it again on its own output: stable
execFileSync("node", [path.join(__dirname, "../../tools/catalog/rebuild.mjs"), "--repo", "o/r", "--existing", path.join(d, "o.json"), "--releases", path.join(d, "r.json"), "--out", path.join(d, "o2.json"), "--nofetch"]);
const again = JSON.parse(fs.readFileSync(path.join(d, "o2.json"), "utf8")).apps;
check("running it twice changes nothing", JSON.stringify(again) === JSON.stringify(out));
const { pathToFileURL } = require("node:url");
(async () => {
  const mod = await import(pathToFileURL(path.join(__dirname, "../../tools/catalog/rebuild.mjs")).href);
  const t = mod.parseTag("matbo-hub-v0.1.32");
  check("matbo-hub-v tag is the matbo-hub app", t && t.id === "matbo-hub" && t.version === "0.1.32");
  check("a plain v tag is still the frozen legacy entry", mod.parseTag("v0.1.31").id === "appshub");
  const e = mod.entryFromRelease({ tag_name: "matbo-hub-v0.1.32", assets: [{ name: "matbo-hub-win-x64-0.1.32.zip", size: 7, digest: "sha256:" + "ab".repeat(32) }] }, "o/r", "");
  check("rebuilt entry keeps top-level fields", e.asset === "matbo-hub-win-x64-0.1.32.zip" && e.size === 7);
  check("rebuilt entry carries the windows-x64 download", e.downloads["windows-x64"].asset === e.asset && e.platforms[0] === "windows-x64");
  process.exit(failed ? 1 : 0);
})();
