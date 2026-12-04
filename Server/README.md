# Dedicated server on EduCloud

How the dedicated server for this game is set up on Fontys EduCloud (Apache CloudStack).
Branch: `dedicated-server`.

```
player (Fontys VPN) ──► 10.53.15.150 (EduCloud router, Source NAT)
                            │  port forwarding UDP 7777 / TCP 22
                            ▼
                        10.1.1.45 (VM mpshooter-server, systemd service "mpshooter")
```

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
| Port forwarding | TCP 22 → `mpshooter-server` port 22 |
| Port forwarding | UDP 7777 → `mpshooter-server` port 7777 |

The Source NAT address (10.53.x.x) is private: **the server is only reachable over the Fontys VPN**, also from Fontys Wi-Fi.

## 2. Build (Unity)

1. Unity Hub: add the module *Linux Dedicated Server Build Support*.
2. File → Build Profiles → *Linux Server* (already in `Assets/Settings/Build Profiles`) → Switch Profile.
3. Development Build off, scene list: only `Scenes/Arena`.
4. Build to `Builds/Server` with the name `server` (gives `server.x86_64`).
5. Switch back to the Windows profile afterwards.

## 3. Deploy

With the VPN on, from the build folder on the laptop
(`server_BackUpThisFolder_ButDontShipItWithYourGame` is IL2CPP debug data and stays local):

```powershell
ssh ubuntu@10.53.15.150 "mkdir -p ~/server"
scp -r server.x86_64 UnityPlayer.so libdecor-0.so.0 libdecor-cairo.so server_Data ubuntu@10.53.15.150:~/server/
```

On the VM, first time only: install the service from this folder.

```bash
chmod +x ~/server/server.x86_64
sudo cp mpshooter.service /etc/systemd/system/mpshooter.service   # after copying it to the VM with scp
sudo systemctl daemon-reload
sudo systemctl enable --now mpshooter
```

New build later: `sudo systemctl stop mpshooter`, copy the files again with `scp`, `sudo systemctl start mpshooter`.

## 4. Running it

| What | Command (on the VM) |
|---|---|
| Status | `systemctl status mpshooter` |
| Live log | `journalctl -u mpshooter -f` |
| Last 50 log lines | `journalctl -u mpshooter -n 50` |
| Stop / start / restart | `sudo systemctl stop\|start\|restart mpshooter` |
| Simulate a crash | `sudo kill -9 $(systemctl show -p MainPID --value mpshooter)` |
| Measurements | `ls ~/server/stats/` (one CSV per server run) |

Players join with **Join game → `10.53.15.150`**.

### Command-line options

Set in `ExecStart` in `mpshooter.service` (see `Assets/Scripts/Network/ServerSettings.cs`):

| Option | Default | Meaning |
|---|---|---|
| `-port` | 7777 | UDP port |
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
