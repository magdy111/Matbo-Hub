// Runs the Worker's public-report path against an in-memory KV: limits, dedup, owner read.
// node tests/worker-limits/run.js
const fs = require("fs");
const path = require("path");
const os = require("os");
const { pathToFileURL } = require("url");

let failed = 0;
const check = (name, ok) => { console.log((ok ? "ok   " : "FAIL ") + name); if (!ok) failed++; };

class KV {
  constructor() { this.m = new Map(); }
  async get(k) { return this.m.has(k) ? this.m.get(k) : null; }
  async put(k, v) { this.m.set(k, v); }
  async list({ prefix, limit }) {
    const keys = [...this.m.keys()].filter((k) => k.startsWith(prefix)).sort().slice(0, limit).map((name) => ({ name }));
    return { keys, list_complete: true };
  }
}

(async () => {
  const src = fs.readFileSync(path.join(__dirname, "../../worker/matbo-hub-logs-worker.js"), "utf8");
  const tmp = path.join(os.tmpdir(), "matbo-hub-worker-test.mjs");
  fs.writeFileSync(tmp, src);
  const worker = (await import(pathToFileURL(tmp).href)).default;

  const post = (env, body, device, ip) => worker.fetch(new Request("https://w.test/", {
    method: "POST",
    headers: { "x-report-key": "k", "x-report-channel": "public", "x-device-id": device, "cf-connecting-ip": ip, "content-type": "application/json" },
    body: JSON.stringify(body),
  }), env);
  const mk = (n) => ({ app: "matbo-hub", appVersion: "0.1.30", hubVersion: "0.1.30", os: "Win", kind: "install", summary: "problem number " + n });

  let env = { SHARED_KEY: "k", OWNER_KEY: "owner", REPORTS: new KV(), PER_DEVICE_PER_DAY: "3", PER_IP_PER_DAY: "5" };
  let codes = [];
  for (let i = 0; i < 5; i++) codes.push((await post(env, mk(i), "devA", "1.1.1.1")).status);
  check("device limit of 3 enforced: " + codes.join(","), codes.join() === "200,200,200,429,429");

  const dup = await (await post(env, mk(0), "devA", "1.1.1.1")).json();
  check("same problem from the same device is stored once", dup.duplicate === true);

  codes = [];
  for (let i = 0; i < 4; i++) codes.push((await post(env, mk(100 + i), "dev" + i, "2.2.2.2")).status);
  check("ip limit of 5 enforced across devices: " + codes.join(","), codes.join() === "200,200,200,200");
  codes = [];
  for (let i = 0; i < 3; i++) codes.push((await post(env, mk(200 + i), "devx" + i, "2.2.2.2")).status);
  check("ip limit stops the 6th: " + codes.join(","), codes.join() === "200,429,429");

  // limits are config, not code
  env.PER_DEVICE_PER_DAY = "50"; env.PER_IP_PER_DAY = "500";
  check("raising the variable lifts the limit", (await post(env, mk(300), "devA", "1.1.1.1")).status === 200);

  const noKey = await worker.fetch(new Request("https://w.test/reports"), env);
  check("read without the owner key is refused", noKey.status === 401);
  const wrong = await worker.fetch(new Request("https://w.test/reports", { headers: { authorization: "Bearer k" } }), env);
  check("the app's key does not read reports", wrong.status === 401);
  const good = await (await worker.fetch(new Request("https://w.test/reports?limit=100", { headers: { authorization: "Bearer owner" } }), env)).json();
  check("owner key reads the stored reports (" + good.count + ")", good.ok && good.count >= 8);
  check("newest first", good.reports[0].summary === "problem number 300");

  const leak = await post(env, { app: "a", appVersion: "1", kind: "x", summary: "C:\\Users\\magdy\\x mail me at a@b.com" }, "devL", "3.3.3.3");
  const after = await (await worker.fetch(new Request("https://w.test/reports?limit=1", { headers: { authorization: "Bearer owner" } }), env)).json();
  check("stored text is cleaned", !/magdy|a@b\.com/.test(after.reports[0].summary));

  const legacy = await worker.fetch(new Request("https://w.test/", { method: "POST", headers: { "x-report-key": "k" }, body: "{}" }), env);
  check("the private channel still needs GITHUB_TOKEN (unchanged path)", legacy.status === 503);

  const noKv = await post({ SHARED_KEY: "k" }, mk(1), "d", "9.9.9.9");
  check("public without KV binding answers 503", noKv.status === 503);

  process.exit(failed ? 1 : 0);
})();
