# Render front door (`ekota-api.onrender.com`)

Applink calls fixed HTTPS URLs on Render; Render forwards them to the API on the Team Lead's laptop
through a tunnel. Outbound Applink calls come from the laptop's allow-listed IP.

Render service `ekota-api` (Free, Singapore) → Settings:

- Image: `docker.io/library/caddy:2`
- Docker Command: `caddy reverse-proxy --from :10000 --to https://<tunnel-host> --change-host-header`

Tunnel on the laptop (pick one):

- ngrok with the free static domain: `ngrok http --url=<your-static-domain> --inspect=false 5080` (URL never
  changes). Keep `--inspect=false`: ngrok's inspector on localhost:4040 otherwise stores every request, bodies and
  the callback key included.
- Cloudflare quick tunnel: `cloudflared tunnel --url http://localhost:5080` (URL changes each restart → update the Docker Command)

Free Render services sleep after 15 minutes idle: open https://ekota-api.onrender.com/health two minutes before any live test.

## What the public URL exposes

- Applink callbacks (`/sms/receive`, `/sms/report`, `/ussd/receive`, `/subscription/notify`), the dashboard and its
  read-only API, and the SignalR hub.
- **Not** `/api/demo/*` or `/api/sim/*`: the API answers those only to requests made on the laptop itself
  (no proxy headers, localhost Host). Callbacks from simulator addresses (`tel:sim-*`) are likewise ignored
  unless they come from the laptop. Set `EKOTA_PUBLIC_SIM=1` to let judges use the phone simulator from the
  public URL; the reset never opens.

## Callback key (recommended before going live)

Applink does not sign callbacks, so anyone who finds `/sms/receive` could post forged reports. Generate a random
value, put it in `.env` as `APPLINK_CALLBACK_KEY`, and change the receive URLs in the Applink portal to
`https://ekota-api.onrender.com/sms/receive?key=<value>`, and the same for `/ussd/receive` and
`/subscription/notify`: once the key is set, a USSD URL without it is ignored too. Callbacks without the key are
still acknowledged with S1000 but ignored. Replies to inbound SMS are also capped (5 per sender per 10 minutes,
120 per minute overall; over the cap the report is still sealed, only the reply is skipped) so forged callbacks
cannot turn the app into an SMS cannon.

## Before every live session

Run `.\scripts\golive-check.ps1`: it checks `.env`, that the laptop's public IP is still the allow-listed
one (`APPLINK_ALLOWED_IP` in `.env`), that the API and custodian answer, that the Render URL reaches the laptop, and that the
laptop-only endpoints are refused from outside (it probes the harmless `/api/demo/ping`, never the reset).

