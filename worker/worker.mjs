// MatboHub error-report receiver. No dependencies. Storage: SQLite-backed Durable Object (class Store, binding STORE).
// Limits live in Worker variables (DEVICE_DAILY, IP_DAILY) so they change without a release.
// Secret/variable REPORT_KEY must equal the key compiled into the app.

const MAX_BODY = 262144;
const FIELD_MAX = { app: 64, appVersion: 64, hubVersion: 64, os: 200, kind: 32, summary: 8000, log: 200000 };
const REQUIRED = ["app", "appVersion", "hubVersion", "os", "kind", "summary", "log"];
const KEEP_DAYS = 90;

// Anything that still looks like a personal identifier means the app-side cleaning missed it.
const PII = [
  /[A-Za-z]:\\Users\\(?!Public\b|Default\b|All Users\b|%)[^\\\s"']+/i,
  /\/(?:Users|home)\/[^\/\s"']+/,
  /[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+/,
  /gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}/,
  /\b(?:machine name|user name|username|computer name)\s*[:=]\s*(?!<)[^\s<]+/i,
];

const json = (obj, status = 200, extra = {}) =>
  new Response(JSON.stringify(obj), { status, headers: { "content-type": "application/json", ...extra } });

async function sha(text) {
  const d = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text));
  return [...new Uint8Array(d)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

function same(a, b) {
  if (a.length !== b.length) return false;
  let r = 0;
  for (let i = 0; i < a.length; i++) r |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return r === 0;
}

function normal(text) {
  return String(text)
    .replace(/[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}/g, "<id>")
    .replace(/0x[0-9a-fA-F]+/g, "<code>")
    .replace(/\d+/g, "#")
    .replace(/\s+/g, " ").trim().toLowerCase().slice(0, 160);
}

async function bump(db, key, day) {
  const row = await db
    .prepare("INSERT INTO counters (k, day, n) VALUES (?1, ?2, 1) ON CONFLICT(k) DO UPDATE SET n = n + 1 RETURNING n")
    .bind(key, day).first();
  return row.n;
}

export default {
  async fetch(request, env) {
    if (request.method !== "POST") return json({ ok: false, error: "post only" }, 405, { allow: "POST" });

    const key = request.headers.get("x-report-key") || "";
    if (!env.REPORT_KEY || !same(key, env.REPORT_KEY)) return json({ ok: false, error: "no" }, 403);

    const len = Number(request.headers.get("content-length") || 0);
    if (len > MAX_BODY) return json({ ok: false, error: "too large" }, 413);
    const raw = await request.text();
    if (raw.length > MAX_BODY) return json({ ok: false, error: "too large" }, 413);

    let body;
    try { body = JSON.parse(raw); } catch { return json({ ok: false, error: "bad json" }, 400); }
    if (!body || typeof body !== "object" || Array.isArray(body)) return json({ ok: false, error: "bad shape" }, 400);
    for (const f of REQUIRED) {
      if (typeof body[f] !== "string") return json({ ok: false, error: "bad shape: " + f }, 400);
      if (body[f].length > FIELD_MAX[f]) return json({ ok: false, error: "too large: " + f }, 413);
    }
    for (const f of Object.keys(body)) if (!REQUIRED.includes(f)) return json({ ok: false, error: "bad shape: " + f }, 400);

    const channel = (request.headers.get("x-report-channel") || "").toLowerCase() === "public" ? "public" : "private";
    const device = (request.headers.get("x-device-id") || "").trim();
    if (channel === "public" && !/^[A-Za-z0-9-]{16,64}$/.test(device)) return json({ ok: false, error: "bad device" }, 400);

    for (const f of REQUIRED) {
      for (const p of PII) if (p.test(body[f])) return json({ ok: false, error: "personal identifier refused" }, 422);
    }

    const now = new Date();
    const day = now.toISOString().slice(0, 10);
    const retry = Math.max(3600, Math.ceil((Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate() + 1) - now.getTime()) / 1000));
    const ip = request.headers.get("cf-connecting-ip") || "unknown";
    const ipHash = await sha("ip|" + day + "|" + ip);
    const deviceHash = device ? await sha("dev|" + device) : ipHash;
    const basis = body.kind === "log" ? body.summary + "\n" + body.log : body.summary.split("\n")[0];
    const sig = (await sha([body.kind, body.app, body.kind === "log" ? basis : normal(basis)].join("|"))).slice(0, 32);

    const stub = env.STORE.get(env.STORE.idFromName("main"));
    const res = await stub.fetch("https://store/report", {
      method: "POST",
      body: JSON.stringify({
        body, channel, sig, ipHash, deviceHash, day, stamp: now.toISOString(),
        deviceMax: Number(env.DEVICE_DAILY || 50), ipMax: Number(env.IP_DAILY || 500),
      }),
    });
    const out = await res.json();
    if (out.limited) return json({ ok: false, error: "slow down" }, 429, { "retry-after": String(retry) });
    return json({ ok: true, number: out.id, url: "" });
  },
};

export class Store {
  constructor(state) {
    this.sql = state.storage.sql;
    this.sql.exec("CREATE TABLE IF NOT EXISTS reports (id INTEGER PRIMARY KEY AUTOINCREMENT, sig TEXT NOT NULL UNIQUE, channel TEXT, app TEXT, app_version TEXT, hub_version TEXT, os TEXT, kind TEXT, summary TEXT, log TEXT, device_hash TEXT, first_seen TEXT, last_seen TEXT, count INTEGER NOT NULL DEFAULT 1)");
    this.sql.exec("CREATE TABLE IF NOT EXISTS counters (k TEXT PRIMARY KEY, day TEXT NOT NULL, n INTEGER NOT NULL)");
  }

  bump(key, day) {
    return this.sql.exec("INSERT INTO counters (k, day, n) VALUES (?, ?, 1) ON CONFLICT(k) DO UPDATE SET n = n + 1 RETURNING n", key, day).one().n;
  }

  async fetch(request) {
    const r = await request.json();
    const { body } = r;
    if (this.bump("ip:" + r.ipHash, r.day) > r.ipMax) return Response.json({ limited: true });
    if (this.bump("dev:" + r.deviceHash + ":" + r.day, r.day) > r.deviceMax) return Response.json({ limited: true });

    const found = this.sql.exec("SELECT id FROM reports WHERE sig = ?", r.sig).toArray();
    let id;
    if (found.length) {
      id = found[0].id;
      this.sql.exec("UPDATE reports SET count = count + 1, last_seen = ? WHERE id = ?", r.stamp, id);
    } else {
      id = this.sql.exec(
        "INSERT INTO reports (sig, channel, app, app_version, hub_version, os, kind, summary, log, device_hash, first_seen, last_seen) VALUES (?,?,?,?,?,?,?,?,?,?,?,?) RETURNING id",
        r.sig, r.channel, body.app, body.appVersion, body.hubVersion, body.os, body.kind, body.summary, body.log, r.deviceHash, r.stamp, r.stamp
      ).one().id;
    }

    if (Math.random() < 0.02) {
      const old = new Date(Date.parse(r.stamp) - KEEP_DAYS * 86400000).toISOString();
      const oldDay = new Date(Date.parse(r.stamp) - 3 * 86400000).toISOString().slice(0, 10);
      this.sql.exec("DELETE FROM reports WHERE last_seen < ?", old);
      this.sql.exec("DELETE FROM counters WHERE day < ?", oldDay);
    }
    return Response.json({ id });
  }
}
