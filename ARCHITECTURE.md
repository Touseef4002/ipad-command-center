# Architecture

The scope is one signed-in Windows 11 x64 user and one paired tablet. The iPad controls an allowlist of actions. Windows owns settings, checks permissions and reports outcomes. The PC must remain usable with the iPad disconnected.

## Decision record

- Keep the browser UI and service on the same private origin to simplify deployment and restrict cross-origin requests.
- Ship one Windows process. Background services in a different logon session cannot safely substitute for the interactive desktop.
- Keep local state, credentials, signing keys and diagnostic captures out of the public repository.

## M0 · Host and trust boundary

The .NET 10 WinForms application context and NotifyIcon run on the STA thread. A session-local mutex prevents duplicate hosts. WinForms replaces the proposed WPF layer because its tray API and native dialogs meet the desktop needs. Kestrel runs in the same process with workstation GC. It binds only IPv4 loopback, ignores URL configuration, serves a fixed web root, and validates the configured authority and exact origin on commands and socket upgrades. A trusted reverse proxy terminates private HTTPS. Local HTTP is for loopback preview only. The server cannot prove an external proxy is private. Audit tailnet access and never expose it publicly.

A pending 90-second code also has a random 256-bit browser challenge. PC approval and a matching claim issue a random HttpOnly SameSite=Strict credential, Secure on the HTTPS origin. The host persists only its SHA-256 digest. Changing origin or revoking drops the session. A second approved browser replaces the first. Input desktop checks, Windows session events and explicit pause guard commands and delivery.

Native WebSocket and browser modules replace SignalR and React to avoid browser libraries, a Node build and additional transports. One current connection, monotonic IDs scoped to that socket, bounded frames (16 KiB), an ordered 32-message outbox and a heartbeat replace replay queues. Each reconnect starts fresh. Visibility loss clears the dashboard. A silent link is disabled after 4.5 seconds on the client and expired after six seconds on the host. Network loss cannot be known instantly.

Use one atomic settings file in the user's LocalApplicationData/iPadCommandCenter directory. One writer and one paired controller make a database unnecessary. Write a sibling temporary file before replacement. Keep live state out of the file. Startup fails closed for malformed JSON. Use SQLite if concurrent writers or queryable histories become necessary.
