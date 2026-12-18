# Architecture

The scope is one signed-in Windows 11 x64 user and one paired tablet. The iPad controls an allowlist of actions. Windows owns settings, checks permissions and reports outcomes. The PC must remain usable with the iPad disconnected.

## Decision record

- Keep the browser UI and service on the same private origin to simplify deployment and restrict cross-origin requests.
- Ship one Windows process. Background services in a different logon session cannot safely substitute for the interactive desktop.
- Keep local state, credentials, signing keys and diagnostic captures out of the public repository.
