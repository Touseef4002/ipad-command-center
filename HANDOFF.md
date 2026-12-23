# Handoff

## Current state · M7 GPU monitoring, pre-release

Baseline 2e7d31d includes the original PRD and both plan formats. M0 a20ba13 introduced the host and pairing. M1 ec8e325 added audio, metrics and notifications. M2 31008be added profiles, approved desktop actions and bounded routines. M3 adds app sessions and pins, startup, activity history and Windows packaging. See git log for the latest build. No public release or installation has been performed.

## Local environment

Windows 11 x64, .NET 10.0.405 SDK under the ignored .local/dotnet directory, Node 22 and Edge. To use that SDK from the repository root:

```powershell
$env:DOTNET_ROOT=(Resolve-Path .local/dotnet).Path
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
$env:DOTNET_CLI_HOME=(Resolve-Path .local).Path
$env:NUGET_PACKAGES="$env:DOTNET_CLI_HOME\packages"
```

Fresh clones can use a normal .NET 10 SDK. Follow README for run, build and test commands. Keep preview on loopback until private HTTPS is configured. The tray is the only approval surface.

## Verified

- Release build, Windows input-desktop, audio, media and permission probes, tray start and stop, pairing expiration, approval, socket authorization, revocation, duplicate and stale revision rejection, profile validation, macro bounds and cancellation.
- A silent WASAPI session belonging to Checks.exe was detected, set to 35%, read back, pinned in memory and restored. No master volume or other user app volumes changed.
- Edge with the actual host and an isolated test approval exercised pairing, inbox, mixer, profile save, wait routine cancellation, reconnect and layout widths 320-1180. The test never approves a real user's device.
- A 31-second loopback sample of the combined test client and server saw 0.247% average total CPU and 92.7 MiB peak overall working set, about 64 incoming payload bytes/s and 0.34 ms p95 for 100 close-inbox acknowledgements. Short local measurements cannot stand in for the PRD’s 15-minute private-working-set or Wi-Fi gates.
- Unsigned MSIX validated by MakeAppx. No current-user code-signing certificate available. NuGet reported no known vulnerable dependencies at check time.

## M4 · Desktop integrations

M3 was pushed as 7bb73a5. M4 adds a lazy Wallpaper & keyboard panel on System and as an optional tile. See README for PC setup. The local Aftertone and TUF Ambient projects were inspected without modification. Tests passed with an isolated named pipe, hidden WinForms controls, disabled grants, replacement pairing and Edge. Real companion apps, applied wallpaper, keyboard hardware and cross-process UI automation remain unverified. Do not enable either integration silently. No real desktop or keyboard state was changed.

Keep an existing preview running during development by using `dotnet build tests -c Release -p:BaseOutputPath="$PWD/.local/checkbin/"` and assigning CHECKS_DLL to the resulting Checks.dll before running tests/browser.cjs. Run Checks.exe --desktop --probe for the isolated tests.

## M5 · Automatic profiles and widget layouts

M4 was pushed as b810873. M5 adds private app mappings, delayed profile suggestions, pinning, tile spans and two-widget stacks. Mappings are cleared when approving a new browser. The host and Edge checks cover exact path matching, private payloads, deletion, rejected layouts, socket events, pinning, pointer and routine deferral, undo, reload and grid bounds. Live rapid app switching and iPad rotation still need a paired device. Check both mapped and unmapped windows, including when a modal is open.

## M6 · Timers and Windows preview

M5 was pushed as 33cecf4. M6 adds System and tile timer controls, persisted countdown and Pomodoro phases, and a session-only music pause. The checks cover wake boundaries, restored settings, invalid durations, stale players, late deadlines, reload, stop and a real one-minute countdown in Edge. No music was paused during testing. Test a real player, app switching, PC sleep and stale connectivity before release.

The Release build passed with no warnings. A new 31-second loopback sample on this PC averaged 0.295% total CPU, peaked at 93.2 MiB combined working set, received 64 payload bytes/s and reached 0.47 ms p95 across 100 close-inbox commands. The six JS and CSS files total 47,282 bytes raw and 16,808 bytes when individually gzipped in Node. Compression is a size estimate. These measurements do not establish iPad performance.

MakeAppx validated unsigned version 0.2.0.0. The ignored artifacts/portable directory contains a framework-dependent build. This PC currently has ASP.NET Core 10 in the local SDK only. Exit any previous tray instance before running Start-Preview.cmd from the clone. Do not replace a live preview's binaries. The launcher was checked with an older tray instance already active. The browser tests run the new host code in isolation.

## M6.1 · Start and stop shortcuts

M6 was pushed as 65514dc. The user confirmed the iPad setup worked. Root Start-Command-Center.cmd and Stop-Command-Center.cmd call scripts/CommandCenter.ps1. Matching shortcuts on the user's Windows desktop point at the checkout. Keep artifacts/portable up to date. Republish after pulling the shutdown change on other PCs. The Windows host and the helper share a per-process exit event. Repeated Start and Stop are safe.

The Windows PowerShell fixture covers starting with a closed client, repeated use, conflicting HTTPS routes and Funnel. Release build, tray signal, desktop checks and Edge passed. The actual portable host started, passed the loopback hostname check and exited via the helper. Its settings hash stayed unchanged. Each wrapper passed its action from a path with spaces. Live Tailscale up, Serve and down were left for the user's next run to avoid changing network state. The service stays installed. The iPad VPN connection must still be managed on the iPad.

## M7 · Visible GPU monitoring

M6.1 was pushed as 499643b. M7 adds named GPU charts on System and a stackable GPU activity tile. Existing layouts are unchanged. The Windows desktop Start shortcut already targets the updated portable build. MakeAppx validated unsigned 0.3.0.0. Start and stop of the published host preserved the existing pairing. No live Tailscale changes were made.

- Release compiled with zero warnings. Native checks, the isolated tray and desktop tests, launcher fixtures and Edge passed. Edge exercised both detected cards, scrolling out of view, tile flips, modal suspension, stale messages, reconnects and the unavailable state. In the 1024 × 768 test both tool buttons fit below the graphs.
- DXCore returned 14 discrete and 13 integrated hardware engines on the test laptop. It also reported a software renderer that the host excluded. During one low-load comparison the discrete GPU differed from Windows GPU Engine counters by 0.21 percentage points on average across 18 nearest-time pairs. The integrated GPU remained idle. Compare both by name under sustained workloads with Task Manager and test a driver restart. Older Windows builds may lack the engine queries.
- Two 31-second loopback runs of the combined test host and client used 0.303% CPU with GPU hidden and 0.368% visible, 95.5 and 96.7 MiB peak working set, and 64 and 101 inbound payload bytes/s respectively. The longer release benchmark is still pending. Run the README measurement commands separately. Add `--trace-gpu` to the GPU run only for local diagnostics. All JavaScript and CSS total 17,996 bytes when individually gzipped.

## Next work in order

1. On the actual private HTTPS origin test QR pairing and revocation in iPad Safari and Home Screen mode. Prove Calculator, music and keyboard volume feedback. Test Wi-Fi loss, lock, wake, app focus and rapid commands. Verify no input reaches a wrong window. This is a release blocker.
2. With explicit local consent test notification filtering, removal, privacy and permission revocation, plus multiple media sessions and headset replacement mid-drag. Test sign-in toggle, backup, signed install, upgrade and uninstall on a clean account.
3. Measure the PRD timing, reliability, CPU and RAM gates with the actual iPad. Resolve failures before calling P0 released. Test the M7 System charts and a stacked GPU tile on the iPad. Continue P1 separately. M8 is audio presets and device switching, followed by coding activity and optional local macro drafts. See sections 11 and 12 of the plan.

## Resume here

Read [architecture](ARCHITECTURE.md), [requirements](docs/PRD.md) and [plan](docs/ipad-command-center-plan.md). Run the README checks. Continue in this clone on main. After every milestone update both root docs, commit, push and verify origin/main matches HEAD. Use git log for exact milestone SHAs. Keep keys, live examples and local paths private.
