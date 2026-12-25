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

## M1 · Live data

Each authorized connection owns its own Windows listeners. Telemetry uses GetSystemTimes deltas and GlobalMemoryStatusEx once per second. The client holds a timestamped 60-second window and leaves gaps for missed samples. A fresh connection starts empty. Only visible charts update. Audio uses NAudio.Wasapi for endpoint selection and callbacks. A device generation blocks stale slider writes. The browser sends at most 20 intermediate changes per second plus the release value.

Music observes Windows global media session and property events. Commands target the selected session and generation, with capability checks. Session loss disables a pinned target. The one-second loop coalesces media and notification changes. The notification listener checks permission, filters by Windows app ID and transmits only current allowed rows. Loading senders and approving previews happen on the PC. An open panel refreshes every five seconds to recover missed changes. Permission checks repeat even with the panel closed. Data stays in memory. No cloud service or push worker is used.

System fonts, inline SVG paths and CSS keep the dashboard dependency-free. It has no third-party scripts or external fonts. Authenticated state never enters browser storage. HTML and static modules are currently no-store to avoid mixed client versions on upgrades.

## M2 · Profiles, actions and cancellation

The client edits a structured clone. Save validates the full draft against the PC catalog and the current revision before atomic replacement. The transport bounds a draft to 16 KiB. Profile count is 1-12 and each has 1-16 tiles. Template labels carry no executable configuration. Catalog keys are generated on the PC. Removing an action invalidates its dependent tiles. Navigation, music details and metric tiles stay local. A run request specifies a revision and two indexes, never executable input.

Desktop approval permits local executables with an optional folder argument, HTTPS links, folders or foreground-bound key chords. The built-in Browser opens Bing. Shortcut dispatch checks the full foreground executable path, token elevation, held modifiers, input desktop and final window handle. Windows SendInput has an unavoidable check-to-send race. Treat any wrong-window result as a release blocker. Never use shortcuts to type secrets. Only process/window appearance or volume readback is reported as confirmed.

A session runs one sequence at a time under a linked 30-second cancellation source. The receive loop stays available for cancel and heartbeat messages. Every step checks authorization and revision again and stops on a rejected or unconfirmed prerequisite. Already-dispatched actions cannot be undone. The PC reports step progress and the final outcome. Approved metadata lives in settings. A configuration change restarts the connection so stale state is discarded.

## M3 · Application mixer and distribution

The Mixer view explicitly subscribes over the existing socket. Only while visible, discover active shared-mode sessions on the current multimedia endpoint once per second. Group by a SHA-256 digest of the executable path. Return display names, opaque IDs and current values. Protect app paths and omit system sounds and processes that cannot be identified. Keep no more than six persistent pins. Cap the visible list at 48 groups, pinned first. A moved executable needs a new pin.

Cache session controls between scans for fader writes. Never rescan the process list for each drag event. Compare groups before publishing changes. Release COM controls on navigation, endpoint replacement and disconnect. NAudio endpoint callbacks handle keyboard changes, while periodic app reconciliation handles session lifetime and lost app events. The server validates the current endpoint generation before applying changes. A multi-session write is best effort. Read back the group and report a mismatch rather than claiming success.

Keep a 100-entry in-memory activity queue with local time, action identifier, duration and outcome. The tray exposes clear and review operations. It intentionally resets on exit to avoid disk writes per fader change. Unpackaged sign-in launch uses the current user's Run entry. Packaged launch uses a disabled-by-default StartupTask. The package declares the notification listener, global media control and desktop full-trust capability. The desktop process stays in the interactive user context.

Use a framework-dependent x64 publish to share installed runtimes and avoid embedding a browser or .NET runtime. Build.ps1 stages a clean payload, validates the manifest with MakeAppx, and optionally signs and verifies it using a specified certificate. Signing keys stay outside Git. Portable and MSIX settings can have separate Windows storage scopes.

## Operational notes

- The live channel sends JSON. The host delivers hello and layout, audio, sample, music and inbox messages, then synced. Only then does the dashboard unlock. Requests include a monotonically increasing id. Replies carry reply plus result or error. Transport ordering and a fresh snapshot on every new socket replace sequence replay.
- The settings file contains local destinations, notification source IDs, approval digest, profiles, pins and origin. Back it up only on the PC with the app stopped. Do not attach it to issues. To reset after corruption, preserve the old file elsewhere and re-pair. Revoke devices after restoring a backup to invalidate older credentials.
- Windows controls and secrets stay in the desktop process. Project-level threat boundaries are a trusted Windows account and trusted private HTTPS proxy. Someone controlling that account, the proxy or the paired browser can operate approved actions. Never pair a shared browser or approve a privileged tool.

## M4 · Optional desktop integrations

The extension is developed against the local Aftertone 1.1 and TUF Ambient interfaces. Each grant is off by default and requires a local tray choice after pairing. Settings changes end the live session. A new pairing clears both grants together with notification sharing. No network listener or automatic process launch was added. The browser loads wallpaper.js on first open. Refresh and explicit actions drive the two independent status requests.

Aftertone exposes a per-user, per-session named pipe. The adapter requires the current user, bounds response bytes and time, and uses a fixed state, try, confirm and cancel vocabulary. The host maps 16 scene indices to known IDs. The tablet may send only bounded scene, rain and minute values plus clock mode. Rain maps to A on Monsoon Window only. Other settings come from the active PC preset. The host keeps the trial ticket in the current socket session and checks the saved state after confirmation. Aftertone owns the 45-second rollback. Closing the panel or losing the socket never confirms a trial.

TUF Ambient has no remote API. Select an exact executable in the Windows tray. The adapter requires a single matching running process, the TUF Ambient window and its two named WinForms buttons. It uses the [Windows accessibility default action](https://learn.microsoft.com/en-us/windows/win32/api/oleacc/nf-oleacc-iaccessible-accdodefaultaction) only for an explicit state change and checks both enabled states afterwards. A changed interface fails closed. The host never samples the screen or calls a keyboard driver. The companion owns ongoing screen sampling and persists independently of the controller.

## M5 · Automatic profiles and widget layouts

Profiles have stable GUIDs so reordering and renaming preserve PC mappings. Older layouts gain IDs on load. Saving mappings also persists the IDs. Duplicating creates a new ID, validation rejects duplicate or empty IDs, and layout saves prune orphaned rules in the same atomic update. Failed writes restore both collections. Replacing a paired browser resets the rules.

The tray registers a Windows foreground event hook only while mappings and a connected viewer exist. Each event restarts a 750 ms one-shot WinForms timer. Recheck the window before and after reading its process path and match only a full, case-insensitive executable path. The browser receives a changed profile ID or a cleared suggestion. It never receives paths or window titles. Unknown or protected apps leave the deck unchanged. Focus changes only select a profile. Pinning, active touches, editor dialogs and running routines defer suggestions.

Grid spans are an allowlist of four sizes across two or four columns. The editor and deck use the same CSS spans and preserve DOM order. A stack holds a second distinct dashboard widget. The host rejects action tiles on either side of a stack to keep the target unambiguous. The client mounts just the visible widget and keeps flips and one-step undo in memory. No new dependencies or polling loops are needed.

## M6 · Focus and media timers

One countdown or Pomodoro end time lives in the atomic PC settings file. Saving or stopping writes once, with rollback on failure. Compute the current work or break phase from UTC on the existing one-second session tick. This avoids cumulative drift, per-second writes and background tasks after disconnect. Expired records are inert and drop from memory on the next check. The browser uses host sample timestamps to display the time left. Only phase changes need an extra message.

A music sleep timer has a different lifetime because it can affect playback. Its monotonic deadline and selected media generation live only in the authenticated socket session. Refreshing the player list or selecting a player invalidates the generation. At the deadline require an enabled session, heartbeat at most three seconds old, at most 1.5 seconds of lateness and the same playing, pause-capable media session. Clear the pending action before dispatch. Use explicit pause with the existing generation check and a three-second acknowledgement timeout. Never toggle playback or retry an uncertain result. These conservative checks can skip a pause if another application joins the media list.

The published preview uses shared Windows Desktop and ASP.NET Core runtimes. The checkout launcher points the app host at the local x64 SDK when present. It changes no machine settings and the existing single-instance mutex still applies.

## M6.1 · Windows lifecycle

Two CMD entry points share a Windows PowerShell helper. A session mutex serializes overlapping clicks. No resident supervisor or scheduled task is needed. The helper resolves the portable host relative to the checkout, uses the project-local SDK when present and calls the Tailscale CLI from Program Files. It does not store credentials, rewrite pairing settings or change the system execution policy.

Start reconnects the Windows client and reads its DNS name. It refuses conflicting routes or public exposure on the HTTPS endpoint. Before enabling private Serve, the helper verifies that this checkout's process owns the IPv4 loopback listener and that the host accepts that DNS name. The probe uses the regular HTTP entry point on loopback with no proxy. An existing matching route is reused.

Stop matches the current session and exact published executable. A user-restricted named event includes its process ID. A one-shot thread pool wait posts ExitThread to the WinForms UI so the usual connection and icon cleanup runs. There is no remote shutdown endpoint or process-name termination. The helper removes only the matching root proxy and checks the configuration again. It disconnects the Windows client only if no other Serve configuration remains. This can still interrupt ordinary VPN traffic. It never resets Serve, signs the user out or stops the Windows service. The iPad manages its own VPN.

## M7 · Visible GPU activity

The browser observes the graphics section and mounted GPU tiles with IntersectionObserver. It sends one authenticated GPU visibility change when the first surface appears or the last disappears. Dialogs suspend the subscription. Stack flips and deck changes replace the observed nodes. A backgrounded page closes the socket. The enabling command ID identifies the view on both ends, so late results from an earlier view are discarded. Leaving a view ends that portion of the GPU graph.

The session watch loop owns one GpuMonitor. It reuses the one-second telemetry cadence and reads counters outside the command lock. On activation it discovers hardware graphics adapters with [DXCore](https://learn.microsoft.com/en-us/windows/win32/dxcore/dxcore). The small COM declarations follow Microsoft's [DirectX header](https://github.com/microsoft/DirectX-Headers/blob/main/include/directx/dxcore_interface.h). The query uses DXCoreAdapterState.AdapterEngineRunningTimeMicroseconds. Reading engine clocks directly avoids per-process counter enumeration, graphics device creation, vendor libraries and helper processes. An inactive monitor does no discovery or engine reads. On the next tick after hiding, or when the session ends, it releases its COM references.

The first read seeds each adapter's counters. Subsequent ticks divide engine time deltas by elapsed monotonic microseconds. Take the busiest valid engine as in [Windows Task Manager](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/), clamp at 100% and ignore missing or reset counters. Two reusable buffers per adapter hold the before and after readings. An unsupported interface, software renderer or failed adapter cannot produce a misleading zero. Discovery runs once per activation. Reopening the view handles hardware changes without background polling.

The first active sample carries adapter names and integration flags. Later frames add only the view ID and ordered percentages to the existing sample message. No process names or driver identifiers are collected. The browser reuses the bounded 60-second history for the named cards and follows the currently busiest device on a deck tile. The tile is a read-only dashboard action and is excluded from routines.

## M8 · Audio presets and playback outputs

The Mixer loads `mixes.js` on first use. Requests share the paired WebSocket and require an active Mixer subscription. The PC lists active render devices on demand and sends names, opaque endpoint IDs, approval flags and preset summaries. A default-output change invalidates slider gestures and refreshes the open panel. App mute travels with the existing group updates. This adds no polling loop, dependency or resident helper.

`AudioPresets.cs` captures a fresh Windows snapshot on the host. A save request supplies a unique name of 1–32 characters and the current endpoint generation. Up to 12 presets share the local settings file and its atomic replacement. Failed saves restore the previous collection. Each record stores a GUID, name, endpoint digest and display name, master level and mute, and up to 48 active app groups by path digest. A group uses its highest session volume. A mixed mute state is stored as null so replay preserves individual mute choices. Offline pins are excluded.

`MixerCommands.cs` accepts a preset ID for restore or removal. It rejects stale generations and verifies the actual multimedia default before writing, including after an optional switch. The host refreshes sessions on the target, lowers the master before raising app volumes, defers master increases and unmute until after app writes, and checks the resulting levels and mutes. Each write targets the bound endpoint or its active sessions. Missing apps are skipped, failed app readbacks are counted, and a device change interrupts the operation. Windows offers no atomic group write. The host reports partial results and never retries a mix automatically.

`AudioOutputs.cs` keeps switching disabled by default. The manual route opens only `ms-settings:sound`. The tray can pin a user-selected [SoundVolumeView](https://www.nirsoft.net/utils/sound_volume_view.html) executable by absolute path and SHA-256 plus an allowlist of endpoint digests. Replacing the paired browser resets the grant. The host resolves a requested digest against active playback devices and checks the file again before launching without a shell. The only arguments are `/SetDefault`, the Windows endpoint ID and `1` for multimedia. No executable, arguments or raw endpoint IDs come from the browser. The wait releases the server lock and expires after three seconds. A failed or late switch can still change the system output, so the host withholds level writes until it sees success and independently confirms the default. Switching does not reroute individual app streams.

## M9 · GitHub and Codex activity

**Visibility and ownership.** The PC tray owns both opt-ins. Settings are scoped to the paired browser. Revocation and replacement clear both grants, cancel the feed and discard the session summaries. A tablet can subscribe to status but cannot choose repositories, change credentials, write hook files or run provider actions. Activity and the read-only GitHub and Codex tiles share the GPU visibility observer. Scrolling, flipping a stack, opening a dialog or leaving the dashboard changes the subscription. The browser lazily loads `activity.js` on the first result. The existing WebSocket carries an `activity` command with a mask of 0–3. Bit 1 selects GitHub and bit 2 selects Codex. The command ID identifies the view, so delayed responses from a different subscription can be ignored.

**GitHub.** The Windows host issues only HTTPS GETs to `api.github.com`. One reusable client disables cookies and redirects, caps responses at 1 MiB and times out after seven seconds. Up to four validated repository paths limit the number of queries. The optional user-supplied token is protected at rest with Windows DPAPI for the current user. Request only read access to Actions and Pull requests. The host cannot reduce the permissions of an overprivileged token.

- Fetch the newest [workflow run](https://docs.github.com/en/rest/actions/workflow-runs#list-workflow-runs-for-a-repository) across branches. With a token, resolve the login once and search for open PRs with the [requested reviewer](https://docs.github.com/en/search-github/searching-on-github/searching-issues-and-pull-requests) qualifier for that login and repository. Return workflow state, name, branch, review count, up to five PR numbers and check times. Omit issue bodies, titles and the login.
- A single asynchronous poller per visible session runs outside the server lock. Hide cancels in-flight work. The host retains only display values, validators and cooldown state across reconnects. [Conditional requests](https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api) prefer ETags with Last-Modified as fallback. A 304 advances the check time. A failed read leaves the last result marked stale. The one-minute minimum interval scales with repository count for anonymous access. Repeated errors back off to 16 minutes and server retry or reset instructions can extend that delay.

**Codex.** Enabling sharing adds asynchronous [local command hooks](https://developers.openai.com/codex/hooks/) to the user's `hooks.json`. Preserve unrelated entries, back up an existing file beside it and restore it if the settings write fails. On disable, remove this installation's commands. Pairing changes immediately stop sharing but leave hook removal to the PC owner. The command uses absolute paths to the .NET host and assembly, enters `--codex-event` before tray initialization, and returns an empty JSON object. No shell command is built from event data. The hook cannot approve or deny a request.

- A short-lived process handles each matching event. The receiver waits asynchronously on a current-user Windows pipe scoped to the login session and installation. It stays available while opted in so a turn that finishes while the iPad is asleep can be shown on return. There is no transcript scan, network listener or extra resident process. Hook input above 1 MiB is dropped. Only a 13-byte packet crosses the pipe, consisting of an event code, a four-byte digest prefix for the session alias and the hook process start time. Older events cannot overwrite newer timestamps for the same alias.
- UserPromptSubmit and PostToolUse indicate running. PermissionRequest indicates waiting for attention, Stop indicates finished and Interrupt indicates interrupted. Each status describes the most recent signal. The existing one-second tick reconciles at most six entries only while requested and sends changes only. After five minutes of silence show Unknown. Drop entries older than 30 minutes on the next snapshot. No event history is written to disk.
