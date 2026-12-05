# matbo-hub-logs Worker

Receives MatboHub error reports (POST, JSON {app, appVersion, hubVersion, os, kind, summary, log}).
Live at https://matbo-hub-logs.magdy-matbouly.workers.dev (workers.dev route only, no DNS).
Storage: SQLite Durable Object `Store` (tables reports, counters). Reports kept 90 days.
Limits are Worker variables DEVICE_DAILY (50) and IP_DAILY (500): change them in the dashboard, no release needed.
Deployed through the Cloudflare API with a Workers-scripts-only token; migrations: v1 create, v2 delete (wipe selftest data), v3 create.
`wrangler deploy` with this wrangler.toml would redeploy it; set the REPORT_KEY secret first.
