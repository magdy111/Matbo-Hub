# Public reports: what to click

The Worker you already deployed (`matbo-hub-logs`) now also takes reports on the public channel and
keeps them in Cloudflare. Reports on the private channel still become GitHub issues, as before.
About five minutes, no command line.

Replace the Worker's code first, then add the store, the secret and the three numbers.

## 1. The code

1. <https://dash.cloudflare.com> -> **Workers & Pages** -> `matbo-hub-logs` -> **Edit code**.
2. `Ctrl+A`, `Delete`, paste the whole of `worker/matbo-hub-logs-worker.js` from this payload.
3. **Deploy**.

## 2. The store (KV)

4. Left sidebar: **Storage & Databases** -> **KV** -> **Create** -> name it `matbo-hub-reports` -> **Add**.
5. Back on the Worker: **Settings** -> **Bindings** -> **Add** -> **KV namespace**.
   - Variable name: `REPORTS` (exactly, capitals)
   - KV namespace: `matbo-hub-reports`
   - **Deploy**.

## 3. The secret only you hold

6. **Settings** -> **Variables and Secrets** -> **Add**:
   - Type **Secret**, Name `OWNER_KEY`, Value: a long random string you make up (30 or more
     characters). Keep it in your password manager. Do not send it in a chat.

## 4. The limits (change any time, no release needed)

7. Same page, **Add** three times, Type **Text**:
   - `PER_DEVICE_PER_DAY` = `50`
   - `PER_IP_PER_DAY` = `500`
   - `KEEP_DAYS` = `90`
   **Deploy**. To change a limit later, edit the value here and deploy. If a variable is missing
   the Worker uses the same numbers shown above.

Each distinct problem from one device is stored once; sending it again changes nothing.

## 5. Read the reports

In a browser (replace `YOUR_KEY`):

- Newest 20, readable: `https://matbo-hub-logs.magdy-matbouly.workers.dev/reports?format=text&limit=20&key=YOUR_KEY`
- As JSON: `.../reports?limit=50&key=YOUR_KEY`
- Counts and the limits now in force: `.../stats?key=YOUR_KEY`

Or with curl, which keeps the key out of the address bar and the browser history:

    curl -H "Authorization: Bearer YOUR_KEY" "https://matbo-hub-logs.magdy-matbouly.workers.dev/reports?format=text"

The app's own key cannot read anything. Without `OWNER_KEY` set, reading answers 503.

## Notes

- Counters are best effort. KV is not instant everywhere, so two reports in the same second can
  both pass a limit. It is off by a few, never by a lot.
- Reports carry no account name, PC name or e-mail (the app and the Worker both clean them) and a
  random device number made on the PC, not a hardware id.
