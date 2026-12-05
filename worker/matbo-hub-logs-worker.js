/**
 * Matbo's Hub log intake.
 *
 * One file. Cloudflare Workers module syntax. No dependencies. The owner's own build posts to
 * GitHub issues as before. The public build (header x-report-channel: public) is stored in KV
 * (binding REPORTS) and read back with GET /reports using the OWNER_KEY secret. See deploy-public.md.
 *
 *   POST /  (JSON)  ->  one issue in magdy111/appshub-logs
 *
 * Two secrets are read from the environment (Settings -> Variables and Secrets, type Secret):
 *
 *   GITHUB_TOKEN  Fine-grained token. Repository access: only magdy111/appshub-logs.
 *                 Permissions: Issues = Read and write. Nothing else.
 *   SHARED_KEY    The same string the app sends in the x-report-key header.
 *                 It only keeps scanners and stray POSTs out. It is compiled into the
 *                 app, so treat it as a filter, never as a real secret.
 *
 * If either secret is missing the Worker answers 503 not_configured and creates nothing.
 */

const OWNER = "magdy111";
const REPO = "appshub-logs";

// Hard caps. Anything larger is refused before it reaches GitHub.
const MAX_BODY_BYTES = 64 * 1024; // the whole POST, 64 KB
const MAX_TITLE = 120;
const MAX_SUMMARY = 2000;
const MAX_LOG = 24000;
const MAX_FIELD = 200;

// Abuse limits. Best effort, per Cloudflare datacenter: enough to stop a script,
// not a promise of a global quota.
const PER_IP_10_MIN = 3;
const PER_IP_DAY = 12;
const GLOBAL_DAY = 60;

// NAME\\user, after the app has swapped the machine name for <pc>, or an upper-case domain.
// Registry hives (HKCU\\...) are left alone. The app has the same rule.
const ACCOUNT_PATTERN =
  /(?:<pc>|(?<![\w\\])(?!HK(?:CU|LM|CR|U|CC)\\)[A-Z][A-Z0-9-]{2,14})\\(?:<user>|[^\s\\"'<>|:*?\/\])]{1,64})/g;

const memoryCounters = new Map();

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname;

    // The owner's read side. A GET with the owner key, never the key the app carries.
    if (request.method === "GET" && (path === "/reports" || path === "/stats")) {
      return ownerRead(request, env, url);
    }

    if (request.method !== "POST") {
      return reply(405, { ok: false, code: "method_not_allowed" }, { allow: "POST" });
    }

    if (path !== "/" && path !== "/report") {
      return reply(404, { ok: false, code: "not_found" });
    }

    const isPublic = request.headers.get("x-report-channel") === "public";

    if (!env.SHARED_KEY || (!isPublic && !env.GITHUB_TOKEN)) {
      console.error("missing secret: SHARED_KEY or GITHUB_TOKEN is not set");
      return reply(503, { ok: false, code: "not_configured" });
    }

    if (!sameKey(request.headers.get("x-report-key"), env.SHARED_KEY)) {
      return reply(401, { ok: false, code: "bad_key" });
    }

    const declared = Number(request.headers.get("content-length") || "0");
    if (declared > MAX_BODY_BYTES) {
      return reply(413, { ok: false, code: "too_large", maxBytes: MAX_BODY_BYTES });
    }

    let raw;
    try {
      raw = await request.text();
    } catch (_) {
      return reply(400, { ok: false, code: "unreadable" });
    }
    if (raw.length > MAX_BODY_BYTES) {
      return reply(413, { ok: false, code: "too_large", maxBytes: MAX_BODY_BYTES });
    }

    let input;
    try {
      input = JSON.parse(raw);
    } catch (_) {
      return reply(400, { ok: false, code: "bad_json" });
    }
    if (!input || typeof input !== "object") {
      return reply(400, { ok: false, code: "bad_json" });
    }

    const report = {
      app: clean(input.app, MAX_FIELD) || "unknown",
      appVersion: clean(input.appVersion, MAX_FIELD) || "unknown",
      hubVersion: clean(input.hubVersion, MAX_FIELD) || "unknown",
      os: clean(input.os, MAX_FIELD) || "unknown",
      kind: clean(input.kind, MAX_FIELD) || "log",
      summary: clean(input.summary, MAX_SUMMARY),
      log: clean(input.log, MAX_LOG),
    };

    if (!report.summary && !report.log) {
      return reply(400, { ok: false, code: "empty" });
    }

    const ip = request.headers.get("cf-connecting-ip") || "unknown";

    if (isPublic) {
      return storePublic(request, env, report, ip);
    }

    const ipTag = hash(ip + "|" + (env.SHARED_KEY || ""));

    if ((await bump("ip10:" + ipTag, 600)) > PER_IP_10_MIN) {
      return reply(429, { ok: false, code: "slow_down", retryAfterSeconds: 600 }, { "retry-after": "600" });
    }
    if ((await bump("ipday:" + ipTag, 86400)) > PER_IP_DAY) {
      return reply(429, { ok: false, code: "daily_limit", retryAfterSeconds: 3600 }, { "retry-after": "3600" });
    }
    if ((await bump("global:" + OWNER + "/" + REPO, 86400)) > GLOBAL_DAY) {
      return reply(429, { ok: false, code: "closed_for_today", retryAfterSeconds: 3600 }, { "retry-after": "3600" });
    }

    const title = buildTitle(report);
    const body = buildBody(report);

    let upstream;
    try {
      upstream = await fetch("https://api.github.com/repos/" + OWNER + "/" + REPO + "/issues", {
        method: "POST",
        headers: {
          authorization: "Bearer " + env.GITHUB_TOKEN,
          accept: "application/vnd.github+json",
          "content-type": "application/json",
          "user-agent": "matbo-hub-logs-worker",
          "x-github-api-version": "2022-11-28",
        },
        body: JSON.stringify({ title: title, body: body }),
      });
    } catch (error) {
      console.error("github unreachable: " + (error && error.message));
      return reply(502, { ok: false, code: "github_unreachable" });
    }

    if (upstream.status === 201) {
      let created = {};
      try {
        created = await upstream.json();
      } catch (_) {
        // the issue exists even if the body did not parse
      }
      return reply(200, {
        ok: true,
        number: typeof created.number === "number" ? created.number : 0,
        url: typeof created.html_url === "string" ? created.html_url : "",
      });
    }

    const status = upstream.status;
    let code = "github_error";
    if (status === 401) code = "github_token_rejected";
    else if (status === 403) code = "github_forbidden";
    else if (status === 404) code = "github_repo_missing";
    else if (status === 422) code = "github_rejected";
    else if (status === 429) code = "github_busy";

    // The token never goes into the log; the status and GitHub's own code do.
    console.error("github " + status + " " + code);
    return reply(status === 429 ? 503 : 502, { ok: false, code: code });
  },
};

// ---- the public build's reports: stored here, never sent to GitHub ------------------------
//
// Needs one KV namespace bound as REPORTS. The limits are read from the Worker's variables on
// every request, so changing one in the dashboard takes effect with no release:
//   PER_DEVICE_PER_DAY  default 50
//   PER_IP_PER_DAY      default 500
//   KEEP_DAYS           default 90 (how long a stored report stays)
// The counters are read-then-write on KV, which is eventually consistent. Two requests in the
// same second can both pass, so a limit can be exceeded by a few. It cannot be exceeded by much.

function limit(env, name, fallback) {
  const n = parseInt(env[name], 10);
  return Number.isFinite(n) && n > 0 ? n : fallback;
}

async function sha256Hex(text) {
  const data = new TextEncoder().encode(text);
  const digest = await crypto.subtle.digest("SHA-256", data);
  return Array.from(new Uint8Array(digest)).map((b) => b.toString(16).padStart(2, "0")).join("");
}

async function countUp(kv, key, ttlSeconds) {
  const have = parseInt((await kv.get(key)) || "0", 10) || 0;
  await kv.put(key, String(have + 1), { expirationTtl: ttlSeconds });
  return have + 1;
}

async function storePublic(request, env, report, ip) {
  if (!env.REPORTS) {
    console.error("missing binding: REPORTS (KV) is not set");
    return reply(503, { ok: false, code: "not_configured" });
  }

  const day = new Date().toISOString().slice(0, 10);
  const deviceRaw = (request.headers.get("x-device-id") || "").replace(/[^A-Za-z0-9-]/g, "").slice(0, 64);
  const device = deviceRaw ? await sha256Hex("d|" + deviceRaw) : "";
  const ipTag = await sha256Hex("i|" + ip + "|" + env.SHARED_KEY);
  const short = (h) => h.slice(0, 24);

  const sig = await sha256Hex(
    ["s", short(device || ipTag), report.app, report.kind, (report.summary.split("\n")[0] || "").slice(0, 160)].join("|")
  );
  const dedupKey = "d:" + short(sig);
  if (await env.REPORTS.get(dedupKey)) {
    return reply(200, { ok: true, duplicate: true });
  }

  const ipCount = await countUp(env.REPORTS, "c:ip:" + day + ":" + short(ipTag), 2 * 86400);
  if (ipCount > limit(env, "PER_IP_PER_DAY", 500)) {
    return reply(429, { ok: false, code: "daily_limit", retryAfterSeconds: 3600 }, { "retry-after": "3600" });
  }
  if (device) {
    const devCount = await countUp(env.REPORTS, "c:dev:" + day + ":" + short(device), 2 * 86400);
    if (devCount > limit(env, "PER_DEVICE_PER_DAY", 50)) {
      return reply(429, { ok: false, code: "daily_limit", retryAfterSeconds: 3600 }, { "retry-after": "3600" });
    }
  }

  const ttl = limit(env, "KEEP_DAYS", 90) * 86400;
  const now = Date.now();
  const id = short(sig).slice(0, 8);
  const key = "r:" + String(9999999999999 - now).padStart(13, "0") + ":" + id;
  const record = Object.assign({ received: new Date(now).toISOString(), device: short(device || ipTag).slice(0, 8) }, report);

  await env.REPORTS.put(key, JSON.stringify(record), { expirationTtl: ttl });
  await env.REPORTS.put(dedupKey, "1", { expirationTtl: ttl });
  return reply(200, { ok: true });
}

async function ownerRead(request, env, url) {
  if (!env.OWNER_KEY || !env.REPORTS) {
    return reply(503, { ok: false, code: "not_configured" });
  }
  const given = (request.headers.get("authorization") || "").replace(/^Bearer\s+/i, "") || url.searchParams.get("key");
  if (!sameKey(given, env.OWNER_KEY)) {
    return reply(401, { ok: false, code: "bad_key" });
  }

  if (url.pathname === "/stats") {
    const day = new Date().toISOString().slice(0, 10);
    const list = await env.REPORTS.list({ prefix: "r:", limit: 1000 });
    return reply(200, {
      ok: true,
      stored: list.keys.length,
      more: !list.list_complete,
      today: day,
      limits: {
        perDevicePerDay: limit(env, "PER_DEVICE_PER_DAY", 50),
        perIpPerDay: limit(env, "PER_IP_PER_DAY", 500),
        keepDays: limit(env, "KEEP_DAYS", 90),
      },
    });
  }

  const wanted = Math.min(Math.max(parseInt(url.searchParams.get("limit") || "20", 10) || 20, 1), 100);
  const list = await env.REPORTS.list({ prefix: "r:", limit: wanted });
  const items = [];
  for (const k of list.keys) {
    const raw = await env.REPORTS.get(k.name);
    if (raw) {
      try { items.push(JSON.parse(raw)); } catch (_) { /* skip a broken record */ }
    }
  }

  if (url.searchParams.get("format") === "text") {
    const text = items.map((r) =>
      [r.received + "  " + r.app + " " + r.appVersion + "  hub " + r.hubVersion + "  " + r.os + "  [" + r.kind + "]  device " + r.device,
       r.summary, r.log ? "---\n" + r.log : "", "=========="].join("\n")
    ).join("\n");
    return new Response(text || "no reports", {
      headers: { "content-type": "text/plain; charset=utf-8", "cache-control": "no-store" },
    });
  }
  return reply(200, { ok: true, count: items.length, more: !list.list_complete, reports: items });
}

function reply(status, payload, headers) {
  return new Response(JSON.stringify(payload), {
    status: status,
    headers: Object.assign(
      {
        "content-type": "application/json; charset=utf-8",
        "cache-control": "no-store",
        "x-content-type-options": "nosniff",
      },
      headers || {}
    ),
  });
}

function sameKey(given, expected) {
  if (typeof given !== "string" || typeof expected !== "string") return false;
  if (expected.length === 0 || given.length !== expected.length) return false;
  let diff = 0;
  for (let i = 0; i < given.length; i++) diff |= given.charCodeAt(i) ^ expected.charCodeAt(i);
  return diff === 0;
}

function hash(text) {
  let h = 2166136261;
  for (let i = 0; i < text.length; i++) {
    h ^= text.charCodeAt(i);
    h = Math.imul(h, 16777619);
  }
  return (h >>> 0).toString(16);
}

/** Count one hit for this window. Cache API first (survives a little longer than memory), memory second. */
async function bump(scope, windowSeconds) {
  const bucket = Math.floor(Date.now() / (windowSeconds * 1000));
  const key = "https://counter.matbo-hub.invalid/" + scope + "/" + bucket;

  const mine = (memoryCounters.get(key) || 0) + 1;
  memoryCounters.set(key, mine);
  if (memoryCounters.size > 5000) memoryCounters.clear();

  try {
    const cache = caches.default;
    const hit = await cache.match(key);
    const shared = (hit ? parseInt(await hit.text(), 10) || 0 : 0) + 1;
    await cache.put(
      key,
      new Response(String(shared), { headers: { "cache-control": "max-age=" + windowSeconds } })
    );
    return Math.max(shared, mine);
  } catch (_) {
    return mine;
  }
}

/** Everything a person typed, or a program wrote, is untrusted text. Flatten and cut it. */
function clean(value, max) {
  if (typeof value !== "string") return "";
  let text = value.replace(/\u0000/g, "").replace(/\r\n/g, "\n").replace(/\r/g, "\n");
  text = text
    .replace(/gh[pousr]_[A-Za-z0-9]{20,}/g, "[redacted]")
    .replace(/github_pat_[A-Za-z0-9_]{20,}/g, "[redacted]")
    .replace(/(bearer|token|password|passwd|secret|api[_-]?key)\s*[:=]\s*\S+/gi, "$1: [redacted]")
    // second line of defence: the app already does this, in case an older build does not
    .replace(/([A-Za-z]:\\Users\\)[^\\\s]+/gi, "$1<user>")
    .replace(/(\/Users\/|\/home\/)[^\/\s]+/g, "$1<user>")
    // third line: a Windows account (<pc>\\name, DOMAIN\\name) and any e-mail address
    .replace(ACCOUNT_PATTERN, "<account>")
    .replace(/[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+/g, "<email>");
  if (text.length > max) text = text.slice(0, max) + "\n...(cut)";
  return text.trim();
}

function buildTitle(report) {
  const first = (report.summary.split("\n")[0] || "report").trim();
  const head = "[" + report.app + " " + report.appVersion + "] ";
  let title = head + first;
  if (title.length > MAX_TITLE) title = title.slice(0, MAX_TITLE - 1) + "…";
  return title;
}

function buildBody(report) {
  const lines = [];
  lines.push("### Matbo's Hub report");
  lines.push("");
  lines.push("| | |");
  lines.push("|---|---|");
  lines.push("| App | " + escapePipes(report.app) + " " + escapePipes(report.appVersion) + " |");
  lines.push("| Hub | " + escapePipes(report.hubVersion) + " |");
  lines.push("| Windows | " + escapePipes(report.os) + " |");
  lines.push("| Kind | " + escapePipes(report.kind) + " |");
  lines.push("| Received | " + new Date().toISOString() + " |");
  lines.push("");

  if (report.summary) {
    lines.push("### What happened");
    lines.push("");
    lines.push(report.summary);
    lines.push("");
  }

  if (report.log) {
    lines.push("<details><summary>Log</summary>");
    lines.push("");
    lines.push("```");
    lines.push(report.log);
    lines.push("```");
    lines.push("");
    lines.push("</details>");
    lines.push("");
  }

  lines.push("_Sent by the Matbo's Hub report button. The Windows account name, the machine name, e-mail addresses and tokens are removed before it is sent, and again here._");
  return lines.join("\n");
}

function escapePipes(text) {
  return String(text).replace(/\|/g, "\\|");
}
