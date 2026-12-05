# The log Worker: what to click

> **Done, 5 December 2026.** The Worker is live at
> https://matbo-hub-logs.magdy-matbouly.workers.dev, both secrets are set, and the
> app's report button points at it. This page stays as the record of how it was
> set up and as the manual path if it ever has to be rebuilt. For a redeploy from
> a machine with curl, `worker/deploy-api.sh` does the whole thing in one command.

Two parts: a token on GitHub, then one Worker on Cloudflare. No command line anywhere.
About ten minutes.

The repository `magdy111/appshub-logs` already exists (private, Issues on). Nothing to make there.

The token you make in part 1 is pasted into Cloudflare in part 2 and nowhere else.
Do not put it in a chat message, a file in the repository, or an app setting.

---

## Part 1 - GitHub: the token

1. Open <https://github.com/settings/personal-access-tokens/new>.
2. Fill in:
   - **Token name**: `matbo-hub-logs-worker`
   - **Expiration**: 1 year
   - **Repository access**: *Only select repositories* -> `magdy111/appshub-logs`
   - **Permissions** -> *Repository permissions* -> **Issues: Read and write**.
     Nothing else. Leave every other permission on *No access*.
3. Click **Generate token** and copy it. It starts with `github_pat_` and GitHub shows it once.

---

## Part 2 - Cloudflare: the Worker

4. Sign in at <https://dash.cloudflare.com>.
5. In the left sidebar open **Compute (Workers)** -> **Workers & Pages** -> **Create** ->
   **Start with Hello World!** -> name it `matbo-hub-logs` -> **Deploy**.
   If Cloudflare asks for a `workers.dev` subdomain at this point, pick one (for example
   `magdy111`); it becomes part of the address in step 8.
6. On the Worker's page click **Edit code** (top right).
7. In the editor press `Ctrl+A` then `Delete`, so the hello-world code is gone, and paste the
   whole contents of `worker/matbo-hub-logs-worker.js`. Click **Deploy** (top right) and wait for
   "Deployed".
8. Back on the Worker's page open the **Settings** tab -> **Variables and Secrets** -> **Add**:
   - Type: **Secret**, Name: `SHARED_KEY`, Value: the key that is also in
     `src/MatboHub.Windows/Services/LogReport.cs`.
   - **Add** again: Type: **Secret**, Name: `GITHUB_TOKEN`, Value: the token from step 3.
   Cloudflare asks you to deploy once more after adding secrets. Accept it.
9. Copy the address shown at the top of the Worker's page, for example
   `https://matbo-hub-logs.magdy111.workers.dev`. That address goes into the app.

## Checking it is alive

Open that address in a browser. You should see this, which is the Worker answering and refusing
a plain page load:

```
{"ok":false,"code":"method_not_allowed"}
```

Anything else - a Cloudflare error page, a 404, or nothing - means the code or the deploy did not
land. The **Logs** tab on the Worker's page shows what it answered.

## If a report comes back as a failure

| What comes back | What it means |
|---|---|
| `github_repo_missing` | The token cannot see `magdy111/appshub-logs`, or it was scoped to different repositories. |
| `github_token_rejected` | The token was revoked, expired, or pasted with a space in it. Make a new one. |
| `github_forbidden` | The token lacks **Issues: Read and write** on that repository. |
| `not_configured` | `SHARED_KEY` or `GITHUB_TOKEN` is missing from Settings -> Variables and Secrets. |
| `bad_key` | `SHARED_KEY` does not match the key in the app. Paste it again, exactly. |
| `slow_down` / `daily_limit` | The rate limits did. Nothing to fix; it clears itself. |
