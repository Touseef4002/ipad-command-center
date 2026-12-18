# iPad Command Center

**Implementation plan** · 19 December 2026 · PRD draft 1.0 and [PhoneBox](https://github.com/ersinkoc/phonebox)

Turn one iPad into a touch controller for one Windows 11 PC. Keep the music strip available while you check a notification, adjust one app’s volume or run a saved routine. The PC reports what actually happened after each tap.

## 01 Release strategy

**First demo.** Pair from Safari, launch Calculator, change the PC volume from the iPad and watch the slider follow a physical volume key. Prove this round trip before building the layout editor.

| Priority | What ships | Definition of success |
| --- | --- | --- |
| P0 · First release | Private pairing, tray controls, Deck, Mixer, System, notification inbox, music controls, profiles and macros. | Daily controls work without third-party content accounts. Sleep, lock and disconnect never replay an action. |
| P1 · Upgrades | Wallpaper and RGB first. Then automatic profiles, widget layouts, audio presets, timers, GPU, coding status and local macro drafts. | Enable features individually. Disabled integrations perform no background work. |
| P2 · Extensions | OBS, compatible temperature sensors, game telemetry, multiple PCs and shareable templates. | Each integration proves its own permissions, resource use and recovery behavior before release. |

### What changes from the PRD

Add **Windows notification tracking** and **player selection** to the first release. Keep three main screens. A bell opens the inbox over any of them. A player picker lives in the music strip.

Use [PhoneBox](https://github.com/ersinkoc/phonebox/blob/main/docs/GUIDE.md) for browser layouts and widget ideas. Its alerts arrive by webhook. This inbox mirrors current Windows notifications with permission. An alert dismissed while the iPad sleeps may be missed.

> **First-release targets.** Keep the connected host below 2% average CPU and 200 MB private working set. Acknowledge 95% of simple actions within 250 ms. These targets still need testing on the actual PC and iPad.

**Jump to** [Build order](#02-build-order) · [Notifications](#06-windows-notifications) · [Audio](#07-music-and-volume) · [Performance](#10-performance-tests) · [Acceptance](#13-release-checklist)

## 02 Build order

The stages below describe one developer working sequentially. Estimates include tests and integration work. Re-estimate after the Windows capability checks and the first real iPad run.

### M0 · Prove Windows access and pairing

**1. Capability checks · 2-4 days.** Install a minimal signed Windows package on the target PC. Test notification consent, adding and removing a toast with settings closed, media discovery, volume callbacks and lock detection. Test a real iPad over private HTTPS. Record OS versions, the signing route and unsupported cases.

**2. Private connection · 3-5 days.** Build the single-instance tray host, Connect iPad flow, pairing approval, revocation, pause and first state snapshot. Add only one built-in action. Exit when the approved iPad can launch Calculator and a second browser cannot.

### M1 · Complete the daily controls

**3. First demo · 3-5 days.** Wire master volume and mute in both directions. Show CPU and memory history. Add offline and wake recovery. Demonstrate Calculator and physical volume keys before any editor work.

**4. Inbox and playback · 4-6 days.** Add the filtered Windows inbox, permission states, player selection, media strip and source changes. Test two players, revoked permission and iPad sleep. If the listener cannot run reliably, keep the rest usable and mark notification support unresolved.

### M2 · Make the deck programmable

**5. Profiles and routines · 5-8 days.** Persist layouts and PC-approved actions. Add tap editing, move controls, starter profiles, scoped shortcuts, step-by-step results and cancellation. Exit when the Coding routine survives a restart and stops safely on a failed second step.

### M3 · Finish the mixer and release

**6. Mixer and distribution · 5-8 days.** Group app audio, pin six faders, handle device changes and add opt-in startup. Complete install, upgrade, diagnostic and rollback tests. Run the performance and release checklists on actual hardware.

> **P0 estimate · 22-36 focused engineering days.** This is a planning range, excluding certificate procurement, hardware delays and P1/P2 work. A failed Windows capability check changes the estimate.

## 03 The iPad experience

Use a landscape-first dark layout. The top bar shows PC name, connection state, active profile and the inbox bell. The bottom strip keeps previous, play/pause, next, master volume and output mute available across Deck, Mixer and System.

### The Coding deck

| Column 1 | Column 2 | Column 3 | Column 4 |
| --- | --- | --- | --- |
| Start coding | Open project | Open docs | Project folder |
| Command palette | Toggle terminal | Format document | Find in files |
| CPU usage | Memory usage | Open mixer | Switch profile |

Use the first row for launch actions, the second for editor shortcuts and the third for status and navigation. Show **Set up** until Windows has a valid destination. Keep navigation local so changing screens never sends a PC action.

### Starter profiles

**Everyday** opens ready to use with Calculator, Downloads, the browser, audio and system stats. **Coding** asks for the editor, folder and documentation URL. **Gaming** pins the launcher, voice chat, game and music. **Guitar** opens the practice app, folder and a saved backing track. Offer the last three as opt-in templates.

### Controls that work by touch

- Keep any profile within two taps. Use at least 48 × 48 CSS pixels per target. Reflow to two columns when labels crowd and give volume the full width in portrait. Respect safe areas, text zoom and reduced motion.
- Pair icons and text with each profile accent. Provide VoiceOver labels, accessible values for sliders, keyboard focus and status announcements. Avoid speaking every chart update.
- Require **Edit** to change tiles. Disable execution during editing. Tap to configure, drag or use move buttons to reorder, then preview, save or cancel. Keep at least one profile after a delete.
- Show a pressed state immediately, then pending and the actual result. Use a persistent offline banner and disable live actions when state expires. Keep lock and permission messages distinct.

> **First-run check.** Starting with private HTTPS ready, a new user should complete a first action within three minutes. Test Safari and Home Screen mode separately.

## 04 Runtime and storage

Keep one application process in the signed-in Windows session, running without elevation. Serve the iPad interface and live connection from the same private origin. Windows owns permissions, saved actions and live state. The iPad sends intentions and renders results.

| Component | Proposed choice | Responsibility |
| --- | --- | --- |
| Windows host | C# and [.NET 10 LTS](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), x64 | Run the tray, local settings, approved actions, timers and Windows integrations. Load WPF settings only when opened. |
| Connection | ASP.NET Core in process, SignalR over HTTPS | Serve local assets and one live channel, preferring WebSockets. Handle pairing, snapshots, changes and acknowledgements. |
| iPad | React, TypeScript, CSS Grid and SVG | Use small components for individual tiles. Bundle assets locally. Load the editor and optional panels on demand. |
| Local data | SQLite in per-user app data | Save profiles, ordered tiles, action references, devices, permissions and schema revisions. Use transactions for related changes. |
| Distribution | Signed MSIX candidate | Verify identity, declared capabilities, startup and updates on a clean Windows account before committing to this packaging route. |

### Ownership and boundaries

Keep the Windows host, tablet interface and tests together in [ipad-command-center](https://github.com/Touseef4002/ipad-command-center). Build static web assets into the Windows package. Node tooling belongs on the build machine. The installed app needs no separate web runtime or database service.

The local action catalog holds executable paths, folders, HTTPS links and shortcuts. Send the iPad display names, opaque IDs, bounds and availability. Store only credential digests for pairing. Protect any optional provider secrets with Windows user-scoped protection.

### Persistence rules

Save profile edits atomically against a revision. On conflict, reload before overwriting newer edits. Keep live samples, playback data and notification previews in memory. Store only the last 100 action outcomes with timestamp, action ID, duration and result. Provide **Clear history**. Exclude secrets, raw paths, keystrokes, audio, screen contents and notification text from logs and public examples.

## 05 Pairing and live state

### Connect from the tray

1. **Connect iPad** checks the PC name, listener, private URL and HTTPS prerequisites. Put the loopback service behind [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve) for the prototype. Both devices need Tailscale, an account and HTTPS enabled. A trusted home-network HTTPS proxy is the alternative.
2. Show a QR code containing only the address and a typed URL fallback. Explain [Add to Home Screen](https://support.apple.com/en-az/guide/ipad/ipad8f1f7a29/27/ipados/27) before pairing. A private network may extend beyond home. Keep approval mandatory and avoid public forwarding, Funnel and certificate exceptions.
3. Rate-limit pairing requests. Bind a single-use challenge to that browser. Show the same short verification code on both screens for 90 seconds. Require explicit approval on the unlocked PC. Denial or timeout destroys the challenge.
4. Issue a random revocable credential in a Secure, HttpOnly, SameSite cookie. Reject unknown hosts and cross-origin requests, validate the [WebSocket origin](https://learn.microsoft.com/en-us/aspnet/core/signalr/security?view=aspnetcore-10.0) and check device authorization independently. Keep credentials out of URLs and logs.

### One source of truth

| Event | Host and iPad behavior |
| --- | --- |
| Connect | Authenticate and issue a fresh session ID, layout revision, permissions and state snapshot. Include current player, levels, recent metrics and filtered inbox state. Enable controls only after synchronization. |
| Invoke | Accept a unique request ID, session, revision, approved action ID and bounded arguments. Check lock, pause, revocation, target and value ranges again at execution. Reject duplicates and expired sessions. |
| Update | Send ordered changes with a sequence number. A gap triggers a fresh snapshot. Match results to request IDs. Show **Result unconfirmed** for a lost result. Never resubmit automatically. |
| Sleep or loss | Disable actions, redact private content and stop pending steps. Detect silent disconnects with a bounded heartbeat. Retry with backoff and reconnect immediately on foreground or network return. |

**Tray controls.** Use a per-session mutex to prevent a second host. Offer settings, pause/resume, paired devices, optional sign-in launch and exit. Lock or pause clears the live dashboard. Revocation closes the device connection. Unlock requires fresh state. Exit releases listeners and the tray icon.

## 06 Windows notifications

Make the bell useful on the first release. It opens a list of current Windows app notifications, newest first. Group by source, show the time and count, and let the user filter by app. The badge counts matching active items. It makes no claim about whether a message was read in its source app.

### Verify access before designing the inbox

Use Microsoft’s [UserNotificationListener](https://learn.microsoft.com/en-us/windows/apps/develop/notifications/app-notifications/notification-listener) and declare the [userNotificationListener capability](https://learn.microsoft.com/en-us/uwp/schemas/appxpackage/uapmanifestschema/element-uap3-capability). In a visible Windows settings window, explain the scope and request permission on the UI thread only after opt-in. Test with the settings window closed and the tray host still running.

| State | User experience and host behavior |
| --- | --- |
| Off or denied | Explain how to enable access on the PC. Keep other controls available. Distinguish denial from an empty inbox and avoid repeated prompts. |
| Allowed | Start with a PC-selected app list and metadata only. Enable title or short body previews per app and paired device. Filter on Windows before sending anything. |
| Changed | On NotificationChanged, group bursts and call GetNotificationsAsync for toasts. Compare source, ID and creation time. Send additions, edits and removals. Skip malformed entries. |
| Hidden or revoked | Clear previews on hide, lock, pause, disconnect or revoked permission. Check access before reads and every five seconds while visible. Purge pending updates when permission changes. |

### Recovery and privacy

Keep at most 50 recent visible rows in memory and label the limit. Reconcile on connect, wake and inbox open. If event delivery fails with the tray minimized, test a five-second refresh only while the inbox is open, label delayed data and remeasure CPU. Resolve reliable badge updates before calling the feature complete.

Use plain text, truncate long previews and never persist message bodies. Start read-only. A later **Dismiss on PC** action must explicitly name its effect, validate that the same item still exists and verify removal. Avoid bulk clearing.

> **Limit.** A notification removed while the iPad sleeps may never appear. This is a live mirror, with no permanent archive or guaranteed iPad lock-screen push. Test additions, removals, identical-looking items, excluded apps and mid-session revocation.

## 07 Music and volume

Use the Windows media session for playback commands and Core Audio for volume. Changing the selected player must leave other players and the default output device alone.

### Control the player you intended

1. Declare the globalMediaControl capability and enumerate [Windows media sessions](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager). Follow the current player by default. When two or more are active, show a picker inspired by [PhoneBox’s media controls](https://github.com/ersinkoc/phonebox/blob/main/docs/CONTROL-DECK.md).
2. Display player, title, artist and play state. Subscribe to [playback and track changes](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssession). Enable previous, play/pause and next only when supported. Offer seek, repeat and shuffle in the expanded panel when the player exposes them.
3. Bind each command to the displayed session. If a selected player disappears, stop and offer **Follow Windows**. With no compatible player, show **No active player**. Re-read state after commands. A player accepting a request may still leave playback unchanged.

### Mixer behavior

| Control | Implementation and edge cases |
| --- | --- |
| Master | Mirror the default output with [endpoint volume callbacks](https://learn.microsoft.com/en-us/windows/win32/coreaudio/endpoint-volume-controls). Keep mute separate from gain. Keyboard changes must appear on the iPad. Leave microphones untouched. |
| Per app | Track [shared audio sessions](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nn-audiopolicy-iaudiosessionevents) and group by stable application identity. Pin up to six. Show the highest session level and explain that a drag sets all grouped sessions to the same level. Browser tabs share the browser control. |
| Dragging | Clamp integers to 0-100. Coalesce intermediate values to at most 20 per second. Send the final value on release while connected and reconcile against Windows. Drop unsent values on disconnect. |
| Device change | On a [default device event](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nn-mmdeviceapi-immnotificationclient), cancel stale writes, detach callbacks and rebuild levels. Keep missing apps visible but disabled. Mark unsupported sessions unavailable. |

**Player limits.** Defer playlist browsing, queues and favorites to an optional provider connection. Standard transport controls must work with compatible Windows players without a separate service login.

**Test.** Run music and a browser video together. Skip only the chosen player, lower just the browser, change volume from the keyboard and unplug the headset mid-drag. Verify actual playback and app levels on the PC.

## 08 Buttons and macros

A tile refers to an action approved on Windows. The iPad can arrange actions and compose a bounded sequence from that catalog. Adding a path, URL, executable or key combination always requires a local change.

### Dispatch rules

- **Open or focus.** Resolve the saved target again. Allow configured apps, folders or HTTPS links. Reject raw shell commands. Return **App unavailable** with a setup shortcut if the target is missing. Record an accepted link as opened without claiming the page finished loading.
- **Send a shortcut.** Prefer an app-specific command where available. Otherwise verify the intended foreground window, owning process, integrity level and modifiers immediately before [Windows input dispatch](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput). Reject elevated or ambiguous targets. If focus is wrong, say **Focus VS Code first**.
- **Run a routine.** Accept up to eight approved steps including waits, with a 30-second total timeout. Prevent parallel starts of the same routine. Recheck device, session, focus and cancellation before every step. Stop on failure, lock, pause or connection loss.

### Example routine · Start coding

| Step | Intended result | Evidence and failure handling |
| --- | --- | --- |
| 1 · Open project | Bring the saved VS Code project forward. | Wait up to eight seconds for the expected app window. Stop if it never appears. |
| 2 · Open docs | Open the project’s saved HTTPS address. | Show **2 of 3 · Opening documentation**. On rejection, name the failed step and skip the volume change. |
| 3 · Set volume | Set the default output to 25%. | Verify the reading is within one percentage point. Report the actual value if it differs. |

### Report what happened

Show accepted, running, succeeded, dispatched, failed or rejected for each step. **Dispatched** means Windows accepted input but the app’s effect is unknown. Cancellation skips remaining work and preserves completed changes. A network failure leaves unknown results unconfirmed.

Keep a per-session request ledger independent of the 100-entry diagnostic history. Bound it by expiring the session before dropping deduplication records. Never queue actions offline. Stress-test rapid focus changes. If a shortcut can reach the wrong app, disable that binding until a safe route exists.

## 09 Keeping the app lightweight

Measure a clean baseline after M0. Add one capability at a time and compare CPU, memory and traffic. Keep the PC usable when the iPad sleeps or disconnects.

### Where work happens

| Area | While connected and visible | Hidden, paused or disconnected |
| --- | --- | --- |
| CPU and RAM | Sample Windows CPU and memory counters at 1 Hz. Keep 60 timestamped values for CPU, used RAM and total RAM. Draw SVG lines and show numeric values. | Stop sampling after the last viewer leaves. Mark missing intervals as gaps and discard expired points. |
| Audio and inbox | Use Windows change callbacks. Collapse bursts into the latest value per control. Send only redacted notification changes. | Detach idle listeners where practical. Stop refresh timers, clear private state and rescan on return. |
| Network | One authenticated channel. Send a snapshot on connect and compact changes thereafter. Keep acknowledgements ahead of telemetry. | No queued commands. Use bounded retries with jitter for outages. Stop retrying when revoked or deliberately paused. |
| Rendering | Update only the affected tile. Batch visual updates per frame. Render charts only where visible. Compute song progress locally from timeline events. | Suspend timers and animation. On return refresh state before controls become active. |
| Storage | Write committed edits and bounded diagnostics. Keep transient readings and drag updates off disk. | Close unused readers. Never persist cached dashboards, credentials in web storage or notification previews. |

### Keep the installed footprint predictable

Use system fonts, a small set of SVG icons, CSS layout and the existing browser. Cache only versioned static assets. Set private responses to no-store. Defer the editor, optional charts and artwork. Avoid an embedded browser, always-running Node process, large chart framework or bundled AI model.

**Backpressure.** Keep one pending value for each replaceable measurement. If a slow client falls behind, discard outdated telemetry and send a fresh snapshot. If ordered results cannot be delivered safely, close the connection and show an unconfirmed result.

> **Optimization rule.** Profile before changing libraries. If a target fails, inspect Windows callbacks, allocation rate, render counts and network frames first. Re-run the same scenario after each change. Preserve consent checks, keyboard access and command feedback.

## 10 Performance tests

Use the PRD thresholds as release gates. Measure on the actual PC and iPad with the intended connection. The additional budgets below are provisional engineering goals until the first baseline is available.

### Required release gates

| Metric | Target | How to measure |
| --- | --- | --- |
| First action | Within 3 minutes | Time a new pairing and Calculator launch after private HTTPS is ready. |
| Tap feedback | Within 100 ms | Review 30 taps on a screen recording. Count frames to the first visual response. |
| Command response | p95 within 250 ms | Time 100 simple requests from send to acknowledgement on the same iPad clock over home Wi-Fi. Exclude app launch time. |
| Audio feedback | Within 500 ms | Record 20 external changes, including mute, with PC and iPad visible together. |
| Recovery | Within 5 seconds | Repeat 10 sleep, wake or network cycles. Start once the foreground page can reach the host. Stop at fresh state with controls enabled. |
| Reliability | Zero duplicate or wrong actions | Mix 100 rapid taps, reconnects, focus changes and cancellations. Compare request IDs with actual effects. |
| Host cost | Average CPU below 2% of total capacity and private working set below 200 MB | Sample once per second for 15 minutes with one connected iPad and settings closed. Normalize CPU by logical processors. Record average CPU and peak private working set. |

### Additional budgets to test

Aim for **under 0.5% average CPU** with no client, **250 KiB or less** of compressed initial JavaScript and CSS, and **under 5 KiB/s** of steady application traffic on an idle connected dashboard. Aim for a **two-second p95** for 30 visible notification additions and removals on the event-driven path. Report delayed fallback separately.

**Method.** Record the build, iPad model, PC specs, OS versions, browser mode, network, panels and sample count. Repeat with no viewer, then a connected idle dashboard, then active audio, inbox bursts and repeated screen changes. Log host costs separately from any Tailscale overhead. Check memory settles after 20 reconnects. Compare each optional integration against the baseline before enabling it by default.

## 11 Personalization after launch

Build these features in small releases after P0 passes. The first extension remains the wallpaper panel from the PRD. Each feature must handle missing software, preserve manual overrides and stay idle when disabled.

### P1 · Wallpaper and keyboard lighting

Discover the installed Dynamic Wallpaper Engine’s documented local controls. Map approved scenes, rain intensity and time of day to bounded actions. Send the last slider value and read back the result where possible. Offer **Match keyboard** separately for the RGB project. A missing keyboard integration must never block a wallpaper change.

Verify the two applications’ actual interfaces before scheduling this integration. If an interface is missing, mark the relevant tile **Setup required**. Test with both apps, each app alone and neither installed. A sent change without readback stays **Dispatched**.

### P1 · Layouts and context

| Feature | Planned behavior | Acceptance check |
| --- | --- | --- |
| Automatic profiles | Map foreground apps to profiles on Windows. Wait for 750 ms of stable focus. Let the user pin a manual choice. Suspend switching while editing, dragging or running a macro. | Alt-tab rapidly. The correct page settles once and no tile executes automatically. |
| Resizable widgets | Add grid spans, page templates, a live edit preview and optional [PhoneBox-style stacks](https://github.com/ersinkoc/phonebox#pages--templates). Render the active widget only. | Rotate, resize, undo and reload. Keep every tile reachable without overlap. |
| Focus timers | Offer a countdown, Pomodoro work/break cycle and optional music sleep timer. Persist the end time and recompute on wake. | A timer survives sleep. A late or uncertain playback command never affects a different player. |
| GPU activity | Sample supported Windows counters while the widget is visible. Identify the adapter. | Compare trends with Task Manager. Show unavailable for unsupported hardware. |

### P1 · Optional local macro drafts

For “Open my guitar setup and lower the volume to 20%,” let an already installed local model propose only approved action IDs and values. Flag missing actions, reject invalid sequences and show the full routine for review. Saving requires explicit confirmation. Running requires a separate tap. Keep manual editing available without a model.

## 12 Optional integrations

Use [PhoneBox’s Control Deck](https://github.com/ersinkoc/phonebox/blob/main/docs/CONTROL-DECK.md) as a feature reference. Keep each integration behind a Windows setting. Only the PC handles provider credentials. An unavailable provider affects its own tile.

### P1 · Audio profiles and device switching

Save named presets such as **Desk speakers** and **Gaming headset** with a chosen output, master and app levels, and mute states. Validate the device before modifying any levels. Skip closed apps and show partial results. Switching the output is separate from moving an individual app’s audio stream.

Verify a supported switching route on the target PC. One option is a user-installed [SoundVolumeView](https://www.nirsoft.net/utils/sound_volume_view.html) adapter with fixed arguments for approved endpoint IDs and roles. Never accept free-form commands. Read back the Windows default device before applying the mix. Without a verified adapter, offer Windows Sound settings and keep normal volume controls usable.

### P1 · Coding activity

- **GitHub.** Display review requests and the latest build status for selected repositories. Use read-only credentials and [conditional requests](https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api) only while visible. Start at a 60-second interval, honor rate limits and label stale data. Test a failed build, expired credentials and offline recovery.
- **Codex.** With explicit opt-in, use supported [local hooks](https://developers.openai.com/codex/hooks/) to show running, finished, interrupted or waiting for attention. Keep only a session alias, status and time. Exclude prompts, responses, tool arguments and permission decisions. If events stop, show unknown. Verify the installed client exposes the required events.

### P2 · Studio and hardware

Connect to authenticated [OBS WebSocket](https://obsproject.com/kb/remote-control-guide) on the host. Start with scene selection, source visibility and recording status. Require a deliberate hold for recording or streaming changes and verify OBS state. Disable controls if OBS disconnects. Test in a private scene collection without broadcasting.

Add temperature and game telemetry only through supported sensors or documented game feeds. For multiple PCs, isolate device credentials, layouts and state per host. Require fresh state on switching. Export shareable templates with placeholders and require local rebinding of all actions before use.

## 13 Release checklist

Each row maps a first-release requirement to a test. Use fake Windows events for deterministic failures and repeat integration checks on the target hardware. Keep sensitive examples and live credentials out of the public repository.

| ID | Test to pass before release |
| --- | --- |
| R01 | Reject an unpaired browser, a wrong origin, an expired code, a locked session and a revoked device. Verify updates stop on revocation. |
| R02 | Create, rename, duplicate, reorder and delete profiles. Restart both ends. The original stays independent and the final profile cannot be deleted. |
| R03 | Launch or focus an approved app and open a saved folder and link. Remove one target. Other buttons still work. |
| R04 | Put Notepad in front of VS Code. Try an editor command. Confirm zero input in Notepad. Repeat against an elevated app and rapid focus changes. |
| R05 | Fail step two, cancel during a wait, disconnect and double-tap. Verify completed steps remain, later steps stop and limits are enforced. |
| R06 | Change master mute, move one grouped app and replace the default device. Confirm unrelated levels are unchanged and disabled pins recover. |
| R07 | Test two players, a closed player, an unsupported action and no session. Verify title and actual playback on the intended player. |
| R08 | Start a CPU-heavy build. Compare CPU and memory trends with Windows. Confirm 60 seconds of history and visible gaps for missing data. |
| R09 | Lose Wi-Fi, lock the PC, sleep both devices and change volume before waking. Confirm fresh state and zero replay. |
| R10 | Launch twice, toggle startup, pause, resume and exit. Confirm one tray icon and no surviving controller process. |
| N01 · Added | Grant, deny and revoke notification access. Add, remove and filter test toasts. Check the iPad, network payloads, logs and storage for excluded content. |

### Release procedure

Run unit, contract and browser tests on clean Windows builds. Test portrait and landscape in both Safari and Home Screen mode. Verify a signed install, upgrade with a profile backup, rollback to a compatible backup and uninstall. Publish only after the required performance tests pass.

> **Stop release** for a privacy leak, unauthorized control, wrong-target input, duplicate execution or a stale dashboard that looks live. Record all untested integrations as unavailable. Defer remote desktop, touchpad emulation, raw terminal access, unattended sign-in, native iPad builds and public hosting.
