# DIY Stream Deck + Command Center

**Product requirements document · Draft 1.0 · 17 December 2026**  
**Controller** iPad running Safari or a Home Screen web app  
**Host** Windows 11 x64 desktop app running in the signed-in user's session

## 1. The daily experience

Place the iPad beside the keyboard. Tap **Start coding** to open a project in VS Code, bring up its documentation and set a comfortable music volume. While coding, lower the browser volume without leaving the editor. When a build slows down the PC, glance at CPU and memory history. Switch to **Guitar** to open a practice app and backing track.

The controller combines a programmable button deck, a live mixer and a PC dashboard. Its most important design rule is that a tap shows what actually happened on Windows. A highlighted button alone cannot tell the user whether a shortcut reached the right app or a macro completed.

**Primary user** — One person with one Windows PC and one iPad. The iPad model is unspecified. The design assumes touch input, with no Apple Pencil, special sensors or new hardware required.

**First useful demo** — From the iPad, open Calculator, change the PC's volume and see a keyboard volume adjustment reflected back on the iPad. Demonstrate this before building the widget editor.

## 2. Release scope and outcomes

| Priority | Included |
| --- | --- |
| P0 · First release | Pairing, configurable buttons, profiles, bounded multi-step macros, media controls, master and per-app volume, CPU and memory graphs, live status, reconnect and a Windows tray app |
| P1 · Personalization | Automatic profile switching, resizable widgets, wallpaper and RGB controls, GPU activity, optional local AI macro drafts |
| P2 · Explore later | Compatible temperature sensors, OBS controls, game telemetry, multiple PCs and shared profile templates |

A new user should run a first action within three minutes once the private connection is ready. A returning user should reach any saved profile in two taps. The user must be able to operate the PC normally if the iPad is asleep, disconnected or out of battery.

**Outside the first release** — Remote desktop video, touchpad emulation, unrestricted terminal commands, a public internet endpoint, unattended sign-in, a native iPad app and a hosted backend.

## 3. What appears on the iPad

Use a landscape-first layout. The top bar shows PC name, connection state and the active profile. A persistent bottom strip contains previous track, play/pause, next track, master volume and output mute. The centre switches between **Deck**, **Mixer** and **System**. Editing requires an explicit **Edit** button.

### Default Deck · Coding profile

| Row | Column 1 | Column 2 | Column 3 | Column 4 |
| --- | --- | --- | --- | --- |
| 1 | Start coding | Open project | Open docs | Project folder |
| 2 | Command palette | Toggle terminal | Format document | Find in files |
| 3 | CPU usage | Memory usage | Open mixer | Switch profile |

The row labels describe placement and do not occupy screen space. The first row launches configured resources. The second row contains shortcuts scoped to VS Code. The last row contains two status tiles and two navigation buttons. Unconfigured actions show **Set up** in place of a working action.

### Touch behaviour

- Keep touch targets at least 48 × 48 CSS pixels and provide a full-width volume slider in portrait. Reflow the grid to two columns when four would squeeze labels.
- Show icon and text on each tile. Use a pressed state immediately, then show pending, confirmed, failed or unconfirmed status from the PC.
- Use a dark neutral background with a user-selected accent per profile. Pair colour with icons and text. Support reduced motion and accessible labels.
- In Edit mode, tapping a tile opens its settings. Dragging reorders it. Provide move buttons as an alternative and disable action execution until editing ends.
- Keep the profile selector and master controls available on each main screen. Show a clear offline banner and disable actions when live state is unavailable.

### Starter profiles

| Profile | Example controls | Setup required |
| --- | --- | --- |
| Everyday | Calculator, Downloads, browser, volume, system stats | Built-in actions work immediately |
| Coding | Start coding, editor shortcuts, project folder, documentation | Select editor, folder and documentation URL on the PC |
| Gaming | Game launcher, voice chat, game and music faders | Pick installed apps and identify their audio sessions |
| Guitar | Open guitar app, practice folder, backing track, play/pause | Select local resources or saved links |

Ship the Everyday profile ready to use. Let users opt into each additional template. Profiles must work independently of installed third-party services.

## 4. Pairing and first run

1. Install the Windows tray app and select **Connect iPad**. Show the PC name, connection prerequisites and whether the private HTTPS endpoint is reachable.
2. Open the private address on the iPad using a QR code or a typed URL. The QR contains the address only. Offer instructions for adding the page to the Home Screen before pairing so the user pairs in the context they intend to use.
3. Select **Request pairing** on the iPad. Both screens display the same short verification code. The user checks the match and explicitly approves on the unlocked PC. Requests expire after 90 seconds.
4. The controller receives a revocable device credential and the current dashboard. Show **Try Calculator** followed by **Try volume**. Offer profile setup after the first successful action.
5. The Windows tray menu provides **Open settings**, **Pause controls**, **Paired devices**, **Start at sign-in** and **Exit**. Removing a device disconnects it immediately. Clearing browser data may require pairing again.

**Connection choice for the prototype.** Serve the web UI and live connection from one private HTTPS origin. A practical first implementation uses Tailscale Serve in front of a loopback-only PC service. This needs Tailscale on both devices, an account and HTTPS enabled. It adds a setup dependency and may allow access away from home within that private network. Keep application pairing mandatory. A trusted local HTTPS address on the home Wi-Fi network is an alternative for users with that setup. Never require public port forwarding or bypassing browser certificate warnings.

## 5. P0 functional requirements

| ID | Requirement | Acceptance check |
| --- | --- | --- |
| R01 | Require a paired controller, unlocked Windows session and enabled host for every action. | A second browser cannot control the PC without approval. Revoking a connected device stops further actions and updates. |
| R02 | Create, rename, duplicate, reorder and delete profiles. Keep at least one. Save layouts on the PC. | Duplicate Coding, change one tile, restart both ends and confirm the original is unchanged. |
| R03 | Launch or focus an approved app, open a saved folder or navigate to a saved HTTPS link. Configure destinations on Windows. | A missing app yields **App unavailable** with a setup link. Other tiles still function. |
| R04 | Support PC-configured keyboard shortcuts scoped to an intended foreground app. | With Notepad focused, a VS Code shortcut sends no keys and says **Focus VS Code first**. An elevated target is refused. |
| R05 | Run an ordered sequence of up to eight approved steps with waits, cancellation and per-step results. | Break step two of a three-step macro. Show the failing step, keep completed work and skip step three. |
| R06 | Expose master output volume and mute plus up to six pinned app faders for the default output device. | Moving one app fader leaves the other apps unchanged. A physical keyboard volume change updates the master control. |
| R07 | Show the active Windows media session's title and supported controls. | Play/pause and skip follow the current session. With no compatible player, show **No active player** and disable unavailable controls. |
| R08 | Show total CPU use, memory in use and total memory. Plot the last 60 seconds at one sample per second. | Starting a CPU-heavy build changes the graph. A network interruption leaves a labelled gap rather than a false zero. |
| R09 | Reconnect after Wi-Fi loss, tab suspension or wake and request a fresh state snapshot. | Sleep the iPad, change volume on Windows, then reopen. The new volume appears before controls unlock. No old action repeats. |
| R10 | Make startup optional and run one host per user session. Provide pause, resume and immediate exit. | Launch the host twice, pause it, then exit. Only one tray icon appears and no background controller remains after exit. |

### Mixer details

Group compatible shared-mode sessions by application on the default output device. For multiple sessions, display the highest current level and disclose that a drag sets all grouped sessions to the same absolute level. Keep pinned apps visible but disabled when they have no active session. Rebuild the list when the output device changes. A browser entry controls its grouped sessions, with no promise of tab-level control.

Send volume changes at most 20 times per second during a drag and always send the final value on release. Reconcile with Windows after release. A mute button changes output mute only. Microphone control is excluded from the first build.

### Example macro · Start coding

| Step | Action | Completion condition |
| --- | --- | --- |
| 1 | Open saved project in VS Code | The configured editor window appears within 8 seconds |
| 2 | Open the project's documentation | Windows accepts the saved URL for opening |
| 3 | Set master volume to 25% | The Windows output reports the requested level within one percentage point |

The editor must distinguish **Opened link** from a page fully loading. Limit each run to 30 seconds and prevent double-starts. Show progress such as *2 of 3 · Opening documentation*. Cancel stops future steps. It leaves already-opened windows and completed changes in place. Stop remaining steps on lock, host pause or lost controller connection.

## 6. Suggested implementation

| Layer | Proposed technology | Responsibility |
| --- | --- | --- |
| iPad interface | React, TypeScript, CSS Grid and SVG | Touch layout, Home Screen manifest, accessible controls and lightweight graphs |
| Windows host | C# / .NET, WPF tray settings and ASP.NET Core | Serve the bundled UI, manage devices, validate commands and supervise macros |
| Live updates | SignalR over HTTPS, preferring WebSockets | Deliver state snapshots, changes, acknowledgements and reconnect status |
| Windows integration | Windows Core Audio, Windows media sessions, Win32 and performance counters | Query device state, execute configured actions and collect metrics |
| Local storage | SQLite under the user's local app data folder | Store profiles, layout revisions, action references and paired device records |

Keep one Windows process for the first version. C# gives the tray UI and Windows integrations a shared implementation. The iPad only renders state and requests approved actions.

### Command and state contract

- **Connect** — Authenticate the paired device and return the host status, layout revision, profile list, current media, mixer levels and recent metrics.
- **Invoke** — Send a unique request ID, current layout revision and action ID. The host resolves the action from its own catalogue. A volume request also carries an integer level from 0 to 100.
- **Acknowledge** — Return accepted, running, succeeded, dispatched, rejected or failed. Use dispatched when Windows accepts a shortcut but the app cannot confirm its effect. Duplicate request IDs must never execute twice within a session.
- **Recover** — Reject obsolete layout revisions and refresh the controller. If a result is unknown after a disconnect, display **Result unconfirmed**. Never automatically replay button presses or macros.

### Privacy and control boundaries

Run with standard user privileges. Never elevate to reach a protected app. The iPad can arrange existing actions, while adding executable paths, new links or shortcut definitions requires local Windows approval. Validate device identity and origin on each connection. Protect device credentials using platform storage. Never send raw shell commands from the dashboard.

Keep the most recent 100 action outcomes locally for diagnostics. Store timestamps, action IDs, durations and outcomes only. Do not record keystrokes, audio, screenshots or window contents. Clear the dashboard on PC lock and require a fresh snapshot after unlock. Include a **Clear history** option.

## 7. Release targets and verification

Treat these as targets until measured on the actual iPad and PC. Record the iPad model, iPadOS version, Windows build, connection method and network conditions.

| Measure | Target | Verification |
| --- | --- | --- |
| Tap feedback | Pressed state within 100 ms | Review a screen recording of 30 taps |
| Host response | 95% of simple actions acknowledged within 250 ms on home Wi-Fi | Measure 100 requests from tap to acknowledgement, excluding app launch time |
| Mixer feedback | External volume changes visible within 500 ms | Repeat 20 adjustments from Windows, including mute and unmute |
| Recovery | Live state restored within 5 seconds after the foreground page can reach the host | Repeat 10 sleep, wake and Wi-Fi interruption cycles |
| Reliability | No duplicate launches, unintended shortcuts or stale queued actions | Run 100 mixed commands including rapid taps, disconnects and focus changes |
| Host overhead | Average CPU below 2% of total capacity and private working set below 200 MB | Measure 15 minutes with one dashboard connected and the settings window closed |

**Release blockers** include any action from an unpaired device, a shortcut sent to the wrong app, a repeated macro after reconnect, or an offline dashboard that appears live. Test landscape and portrait in both Safari and Home Screen mode. Include Windows lock, PC sleep, changed audio devices and unavailable media apps.

## 8. Build order

| Milestone | Deliverable | Done when |
| --- | --- | --- |
| M0 · Connection | Windows tray host, private page, pairing and revocation | The iPad can request Calculator launch. An unpaired browser and a revoked device cannot. |
| M1 · Useful every day | Master fader, output mute, CPU and RAM tiles, reconnect | Complete the first demo and repeat it after iPad sleep. |
| M2 · Programmable deck | Profiles, tile editor, action catalogue, scoped shortcuts and macros | Start coding works with visible results. Wrong-focus and partial-failure tests pass. |
| M3 · Mixer and release | Per-app audio, media controls, installer, startup and diagnostics | Pass the release tests on the target PC and iPad. |

**First extension to build.** Add a Wallpaper panel with scene selection, rain intensity and a time-of-day slider. Use the same approved-action model to send settings to the Dynamic Wallpaper Engine if installed. Add a separate **Match keyboard** toggle for the RGB project. Neither integration should be required to run the controller.

**Optional AI feature.** Let the user type “Open my guitar practice setup and lower the volume to 20%.” A local model drafts a sequence from existing action IDs, highlights missing actions and displays every change. Require review and an explicit save before it becomes a button. Generating a draft never executes it.

## 9. Implementation references

- [Apple · Turn a website into an app in Safari on iPad](https://support.apple.com/guide/ipad/ipad8f1f7a29/ipados) — Home Screen setup.
- [Microsoft · Endpoint volume controls](https://learn.microsoft.com/en-us/windows/win32/coreaudio/endpoint-volume-controls) — device and shared-mode session volume.
- [Microsoft · GetCurrentSession](https://learn.microsoft.com/en-us/uwp/api/windows.media.control.globalsystemmediatransportcontrolssessionmanager.getcurrentsession) — selecting the current media session.
- [Microsoft · SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput) — Windows input privilege restrictions.
- [Tailscale · Serve](https://tailscale.com/docs/features/tailscale-serve) — private HTTPS access to a local service and setup dependencies.
