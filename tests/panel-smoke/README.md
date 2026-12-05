# Panel smoke test

Runs the real panel (`src/MatboHub/Panel`) in Chrome against a fake Premiere
(`fake-host.js`) and checks what the panel actually did: the import call, the insert
action, the undo transaction, the outbox it writes for the Hub, and the Arabic messages
when there is no project or no sequence open.

    npm i puppeteer-core
    node tests/panel-smoke/run.js --shot /tmp/panel.png

Needs a Chrome at `/usr/bin/google-chrome` (or change the path in `run.js`).
This is a dev tool: nothing in this folder ships with the Hub.

It cannot replace a real run. It proves the panel's own code paths, not that Premiere
loads the folder or that the host API behaves as documented.
