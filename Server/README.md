# Dedicated servers on EduCloud

How the dedicated servers for this game are set up on Fontys EduCloud (Apache CloudStack).
Branch: `dedicated-server`.

The VM runs **four lobbies at once**, each its own server process (systemd template `mpshooter@`):

| Lobby | Transport | Port | Players join with | Reachable |
|---|---|---|---|---|
| Lobby 1 | WebSocket | 8001 | `wss://play.gamedoc.tech/lobby1` | everyone (Cloudflare Tunnel) |
| Lobby 2 | WebSocket | 8002 | `wss://play.gamedoc.tech/lobby2` | everyone (Cloudflare Tunnel) |
| Lobby 3 | WebSocket | 8003 | `wss://play.gamedoc.tech/lobby3` | everyone (Cloudflare Tunnel) |
| Lobby 4 (VPN, UDP) | UDP | 7777 | `10.53.15.150:7777` | Fontys VPN only |

Lobby 1 also serves the **lobby list** on port 8000 (`GET /lobbies`), which the game's
*Play online* page shows. Every server writes its status to `~/server/lobbystatus/` and the
list reads all files in that folder.

```
player (internet) ──► Cloudflare ──► cloudflared on the VM ──► localhost:8000 (list)
   https://play.gamedoc.tech/...                                localhost:8001-8003 (lobby 1-3)

player (Fontys VPN) ──► 10.53.15.150 (EduCloud router, Source NAT)
                            │  port forwarding UDP 7777 / TCP 22 (/ TCP 8000 for testing)
                            ▼
                        10.1.1.45 (VM mpshooter-server)
```

The Cloudflare Tunnel part is set up separately (phase 4). Until then only Lobby 4 can be joined.

## 1. EduCloud

**Network:** Network → Guest Networks → Add Network → *Isolated*
- Name `mpshooter-net`, zone Eindhoven-Zone
- Offering: *Isolated Network Outgoing Traffic Default Allowed* (the VM can reach the internet for updates)

**VM:** Compute → Instances → Add Instance

| Setting | Value |
|---|---|
| Template | Ubuntu 24.04.4 LTS Cloud |
| Compute offering | Large Instance: 4 vCPU × 2.00 GHz, 16 GB RAM |
| Data disk | none (root disk is enough) |
| Network | `mpshooter-net` |
| SSH key | the laptop's `~/.ssh/id_ed25519.pub` |
| Name | `mpshooter-server` |

**Router:** Network → Public IP addresses → the *Source NAT* address of `mpshooter-net`

| Tab | Rule |
|---|---|
| Firewall | `0.0.0.0/0` TCP 22–22 |
| Firewall | `0.0.0.0/0` UDP 7777–7777 |
| Firewall (optional, testing) | `0.0.0.0/0` TCP 8000–8000 |
| Port forwarding | TCP 22 → `mpshooter-server` port 22 |
| Port forwarding | UDP 7777 → `mpshooter-server` port 7777 |
| Port forwarding (optional, testing) | TCP 8000 → `mpshooter-server` port 8000 |

The Source NAT address (10.53.x.x) is private: **without the tunnel the server is only reachable
over the Fontys VPN**, also from Fontys Wi-Fi. TCP 8000 only makes the lobby list reachable over
the VPN for testing; Cloudflare doesn't need it (the tunnel connects from the inside).

## 2. Build (Unity)

1. Unity Hub: add the module *Linux Dedicated Server Build Support*.
2. File → Build Profiles → *Linux Server* (already in `Assets/Settings/Build Profiles`) → Switch Profile.
3. Development Build off, scene list: only `Scenes/Arena`.
4. Build to `Builds/Server` with the name `server` (gives `server.x86_64`).
5. **Switch back to the Windows profile afterwards.** Otherwise the Multiplayer Play Mode
   clones start as a server build without graphics shaders and only show errors.

## 3. Deploy

All commands below are run by hand; nothing in the game touches the VM.

### Copy a build

With the VPN on, from the build folder on the laptop
(`server_BackUpThisFolder_ButDontShipItWithYourGame` is IL2CPP debug data and stays local):

```powershell
ssh ubuntu@10.53.15.150 "mkdir -p ~/server"
scp -r server.x86_64 UnityPlayer.so libdecor-0.so.0 libdecor-cairo.so server_Data ubuntu@10.53.15.150:~/server/
```

Stop the lobbies before copying over a running build, and start them again afterwards
(see the table in section 4).

### Install the lobbies (first time)

From the repository folder on the laptop:

```powershell
scp "Server/mpshooter@.service" ubuntu@10.53.15.150:~/
scp -r Server/lobbies ubuntu@10.53.15.150:~/server/
```

On the VM:

```bash
# The old single-server service (if it is still there) uses port 7777, like lobby 4
sudo systemctl disable --now mpshooter
sudo rm -f /etc/systemd/system/mpshooter.service

chmod +x ~/server/server.x86_64
mkdir -p ~/server/lobbystatus
sudo cp ~/mpshooter@.service /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl enable --now mpshooter@lobby1 mpshooter@lobby2 mpshooter@lobby3 mpshooter@lobby4
```

### Check

```bash
systemctl status 'mpshooter@*' --no-pager
curl -s localhost:8000/lobbies
```

`curl` should print four lobbies with `"players":0`. From the laptop (VPN on, TCP 8000 forwarded):
open `http://10.53.15.150:8000/lobbies` in a browser, or in the game set **Play online → Server list**
to that address. Lobby 4 can be joined straight away; lobbies 1–3 work once the tunnel is set up.

### Change a lobby

Edit `~/server/lobbies/lobbyN.env` on the VM (or in the repo and copy it again), then
`sudo systemctl restart mpshooter@lobbyN`. A new lobby: copy an `.env` file with a new name,
port and path, and `sudo systemctl enable --now mpshooter@lobby5`.

## 4. Running it

| What | Command (on the VM) |
|---|---|
| Status of all lobbies | `systemctl status 'mpshooter@*' --no-pager` |
| Live log of one lobby | `journalctl -u mpshooter@lobby1 -f` |
| Last 50 log lines | `journalctl -u mpshooter@lobby1 -n 50` |
| Stop / start / restart all | `sudo systemctl stop\|start\|restart 'mpshooter@*'` |
| One lobby | `sudo systemctl restart mpshooter@lobby2` |
| Lobby list as the game sees it | `curl -s localhost:8000/lobbies` |
| Simulate a crash | `sudo kill -9 $(systemctl show -p MainPID --value mpshooter@lobby2)` |
| Measurements | `ls ~/server/stats/lobby1/` (one CSV per server run) |

If lobby 1 restarts, the lobby list is gone for a few seconds as well (it lives in the same process).

### Command-line options

Set per lobby in `lobbies/*.env` (see `Assets/Scripts/Network/ServerSettings.cs`):

| Option | Default | Meaning |
|---|---|---|
| `-port` | 7777 | port to listen on |
| `-transport` | `udp` | `ws` = WebSockets (needed behind Cloudflare Tunnel) |
| `-path` | `/` | WebSocket path, so one hostname can serve several lobbies |
| `-name` | `Lobby <port>` | name in the lobby list |
| `-publicAddress` | `127.0.0.1:<port>` | what players join with, shown in the lobby list |
| `-maxPlayers` | 8 | a full lobby refuses new players |
| `-lobbyList` | off | also serve the lobby list over HTTP on this port |
| `-lobbyDir` | `<persistentDataPath>/lobbies` | shared folder for the lobby status files |
| `-killsToWin` | 15 | kills to win a match |
| `-matchLength` | 300 | match length in seconds |
| `-fps` | 60 | frame cap (without it a headless server uses a full CPU core) |
| `-statsDir` | `stats/` next to the executable | where the CSVs go |
| `-noLagComp` | off | turn lag compensation off |

## Findings (2026-12-04)

- Only reachable over the Fontys VPN; players without Fontys access can't join.
- Server load with 1 player: steady 60 fps, slowest frame ~17 ms.
- Ping laptop → VPN → EduCloud: mostly 26–33 ms, one spike to 127 ms.
- After a crash systemd has the server back in ~6 s; connected players are disconnected and the match starts over.
