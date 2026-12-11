# Render front door (`ekota-api.onrender.com`)

Applink calls fixed HTTPS URLs on Render; Render forwards them to the API on the Team Lead's laptop
through a tunnel. Outbound Applink calls come from the laptop's allow-listed IP.

Render service `ekota-api` (Free, Singapore) → Settings:

- Image: `docker.io/library/caddy:2`
- Docker Command: `caddy reverse-proxy --from :10000 --to https://<tunnel-host> --change-host-header`

Tunnel on the laptop (pick one):

- ngrok with the free static domain: `ngrok http --url=<your-static-domain> 5080` (URL never changes)
- Cloudflare quick tunnel: `cloudflared tunnel --url http://localhost:5080` (URL changes each restart → update the Docker Command)

Free Render services sleep after 15 minutes idle: open https://ekota-api.onrender.com/health two minutes before any live test.
