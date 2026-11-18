# Security Policy

## Security Model

GameServer Blocker follows a least-privilege split-process architecture:

- **`GameServerBlocker.exe`** runs strictly unelevated (`asInvoker`) for UI rendering, settings persistence, game discovery, and reading public HTTPS server IP range feeds in memory.
- **`GameServerBlocker.Elevated.exe`** runs on demand with administrator privileges (`requireAdministrator`) over an ACL-restricted Named Pipe IPC channel (`GSB_Elevated_Pipe_V1`) to create, enable, and remove Windows Firewall rules.
- All `ApplyProfile` requests are validated by the elevated worker against an allowlist of supported game executable filenames, fully qualified paths, and valid IP/CIDR specifications.
- Public server IP range feeds are parsed and bounded strictly in memory with redirects disabled (`AllowAutoRedirect = false`).

## Supported Versions

| Version | Supported |
| --- | --- |
| 1.0.x | Yes |

## Reporting a Vulnerability

If you discover a security issue (such as an elevation/IPC bypass, firewall rule injection, or feed validation issue), please report it responsibly through GitHub:

- Open a private security advisory on [https://github.com/TALALxA/GameServerBlocker/security/advisories](https://github.com/TALALxA/GameServerBlocker/security/advisories), or
- If private advisories are unavailable, open an issue at [https://github.com/TALALxA/GameServerBlocker/issues](https://github.com/TALALxA/GameServerBlocker/issues) without including weaponized exploit steps.
