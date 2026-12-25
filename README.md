# iPad Command Center

A private Windows 11 controller for iPad Safari. The Windows tray host owns actions and state.

[Product requirements](docs/PRD.md) · [Implementation plan](docs/ipad-command-center-plan.md) · [PDF](docs/ipad-command-center-plan.pdf) · [Architecture](ARCHITECTURE.md) · [Development status](HANDOFF.md)

## Windows preview

Exit any older Command Center from the tray first. For a portable ZIP, extract all files together and run **CommandCenter.exe**. The build shares the x64 .NET 10 Desktop and ASP.NET Core runtimes. With a local checkout and a published `artifacts/portable` folder, **Start-Preview.cmd** also supports a private SDK in `.local/dotnet`. Publish again after changing source files.

### One-click controls on Windows

After pairing over Tailscale, double-click **[Start-Command-Center.cmd](Start-Command-Center.cmd)** in the checkout. It connects Tailscale, starts or reuses the published host and checks the private HTTPS route. Connect Tailscale on the iPad and open the dashboard. You can create desktop shortcuts to both files. Keep the scripts in the checkout.

Double-click **[Stop-Command-Center.cmd](Stop-Command-Center.cmd)** to exit the local tray host, remove its Serve route and disconnect Tailscale on the PC. This disconnects other Tailscale traffic on the PC too. If other Serve routes remain, the script leaves the network connected. It leaves the installed service, sign-in, saved pairing, iPad connection and optional companion apps alone.

Use the default Windows Tailscale installation and a current portable publish. An older host needs to be exited once through its tray menu. The launchers use Windows PowerShell with a process-only RemoteSigned policy. They leave the window open on errors. **Start-Preview.cmd** still opens only the host and leaves Tailscale alone.

## Run from source

Use the .NET 10 SDK on Windows 11 x64. From this checkout run:

```powershell
dotnet run -c Release --project tests -- --probe
dotnet run -c Release --project host
```

The probe checks access without listing personal content or changing volume. The tray app starts at http://127.0.0.1:48731 for a local browser preview. Pairing replaces the one previous browser.

For iPad, put [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve) on the PC in front of that address, using a private tailnet with HTTPS enabled and the iPad signed in. Check existing Serve routes before assigning the root. On an unused endpoint use `tailscale serve --bg http://127.0.0.1:48731`. Keep it private. Never use Funnel or forward a public port.

Enter the resulting HTTPS origin without a trailing slash in **Connection settings**. The proxy must preserve the Host and Origin headers and upgrade WebSockets. Scan the QR in **Connect iPad**, open Safari, optionally Add to Home Screen, then request pairing in the intended browser. Approve only an exact code match on the unlocked PC. Use **Paired device** to revoke or **Pause controls** to suspend access. Resetting the address revokes access.

## Using the dashboard

The media strip follows Windows. Tap the track to select a player or use supported seek, shuffle and repeat controls. System graphs cover up to one minute while connected. The Mixer follows the default multimedia endpoint. Microphone controls are excluded.

After pairing, choose **Notifications** on the Windows tray menu and **Load apps**. Grant Windows access only if desired. Select senders that currently have a notification and save. Previews are off by default. Replacing the paired browser clears sharing choices. This is a read-only mirror of up to 50 current alerts. Dismissed alerts and background iPad delivery are outside its scope.

## GPU monitoring

Open **System** for each supported GPU's name, utilization and up to 60 seconds of history. The first reading takes two samples. On a laptop you can see integrated and discrete graphics side by side. A percentage represents the busiest engine on that adapter. Zero means idle. A dash means there is no valid reading yet.

For a smaller view, choose **Edit → Add tile → Tile action → GPU activity**, give the tile a label and save. You can also stack it behind another widget. The tile follows the busiest adapter and shows that adapter's name and graph. Tap it to see all GPUs. The Gaming template includes this tile. Existing profiles stay unchanged.

GPU sampling uses Windows DXCore once per second while a GPU widget is visible. It stops when you scroll away, cover the dashboard with a dialog, hide the widget or disconnect. No vendor utility is required. Older versions of Windows or drivers without engine timing support show **GPU monitoring unavailable**. Reopen the view after a driver or adapter change.

## Coding activity

Open **Activity** on the iPad or add **GitHub** and **Codex** widgets in **Edit**. Both appear in new Coding profiles. Existing profiles stay unchanged. After pairing, right-click the Windows tray icon and choose **Coding activity**. Each integration starts disabled.

- **GitHub** accepts up to four `owner/repository` names, one per line. Try `Touseef4002/ipad-command-center` for public Actions status. **No runs** means GitHub returned no workflow runs. For private repositories or personal review requests, create a [fine-grained token](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens) for just those repositories with **Actions** and **Pull requests** set to **Read-only**. Paste it in the PC dialog and save. The iPad shows each repository's latest workflow across branches, the number of requested reviews and up to five PR numbers. Clear the list and save to remove GitHub access.
- **Codex** requires local [command hooks](https://developers.openai.com/codex/hooks/). Check **Share local Codex session status** and save, then review the new commands under **Settings → Hooks** in Codex or `/hooks` in the CLI. Start a new local turn. The iPad shows only a short session alias, status and time. **Unknown** means there has been no recent signal. A long quiet operation can still be running. Uncheck sharing and save before moving the portable folder to remove this installation's commands.

Saving reconnects the dashboard. GitHub requests stop when its panel and tiles are hidden. Polling starts at one minute and slows for anonymous multi-repository access, failures or rate limits. Stale results show the previous check time. Codex background hooks can run whenever your local Codex session produces a matching event, even with Command Center closed. Replacing the paired browser clears both sharing grants. If commands remain after re-pairing, use **Remove leftover Command Center hooks on save** in the tray.

## Profiles and routines

In the tray, open **Approved actions** to add an executable and optional project folder, a folder, an HTTPS destination, or an application-specific shortcut. Only approve trusted software. The built-in Browser tile opens Bing and Downloads uses the Windows known folder.

Choose **Edit** on the tablet to manage profiles and actions. Templates show Set up until bound. Reorder by drag or the move controls. Assign Custom routine and add up to eight steps. Save, then tap the tile. Cancel stops later steps without undoing completed work. Removing a PC binding resets dependent tiles.

## Mixer and startup

Open Mixer while an app is playing. Sessions for the same executable are grouped. The displayed value is the highest session level. Adjusting it sets all matching sessions to the same value. Pin up to six apps. Pins remain visible when inactive. Changing output devices refreshes the list.

Use **Mute** or **Unmute** beside an app. **Mixed** means only some sessions are muted. Tap it to mute them all.

### Audio presets and outputs

1. Set up the mix on the current Windows playback device. Open **Mixer → Outputs & presets**, enter a name and tap **Save**. Keep up to 12 presets on this PC.
2. Tap **Apply** to restore master volume, master mute and the saved app levels and mutes. A saved **Mixed** group leaves each session's mute state alone. Closed apps are skipped. The result counts any inactive or unconfirmed apps.
3. For another device, tap **Open sound settings on PC**, select the output in Windows, then tap **Refresh**. A disconnected device must reconnect before its preset can run.

For optional one-tap switching, open **Audio outputs** in the PC tray after pairing. Choose your own trusted copy of [SoundVolumeView](https://www.nirsoft.net/utils/sound_volume_view.html), check the outputs to allow and save. **Use output** changes the multimedia default. **Switch & apply** also restores the saved mix once Windows confirms the output. Apps with their own audio routing may stay on the old device. Reselect the utility after an update. **Disable switching → Save** or pairing a new browser clears approval.

### Startup and history

The tray also offers optional **Start at sign-in** and **Recent actions**. Startup is off by default. Remove startup registration before moving a portable build. History is local to this run. **Clear history** empties it immediately.

## Build and check

The host requires Windows 11 x64 build 22621 or newer. A framework-dependent publish needs the x64 .NET 10 Desktop and ASP.NET Core runtimes. The development SDK provides both for local development.

```powershell
dotnet build tests -c Release
dotnet run --project tests -c Release -- --probe --tray --measure
dotnet run --project tests -c Release -- --measure --gpu
dotnet run --project tests -c Release -- --audio
dotnet run --project tests -c Release -- --activity
dotnet publish host -c Release -r win-x64 --self-contained false -o artifacts/portable
./packaging/Build.ps1
```

The optional audio check plays silence and adjusts only the test application's audio session, then restores it. The tray check briefly binds the normal loopback port. Close any existing host first. The measurement option samples the in-process server and test client for about 30 seconds. It does not certify real iPad performance.

The activity checks use simulated GitHub responses, temporary Codex configuration and isolated pipes. Add `--github` for a live, anonymous GET against this repository's public Actions endpoint. Compare `--measure` with `--measure --github` for idle costs with the Activity view hidden and visible. The visible test also starts an empty Codex receiver in the test build without installing hooks.

For browser checks, install Node 22+ and Edge. After building tests, run:

```powershell
npm install --prefix .local --ignore-scripts playwright-core
$env:NODE_PATH=(Resolve-Path .local/node_modules).Path
node tests/browser.cjs
```

Run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File tests/Launcher.ps1` to test launcher decisions using simulated processes and network state. The existing `--tray` check exercises the local exit signal.

The package script downloads the Windows SDK build tools with NuGet. Its default MSIX is unsigned for validation. For installation, supply a trusted code-signing certificate from CurrentUser/My using `-CertificateThumbprint` and a four-part `-Version`. Use the same signing identity for upgrades. Never commit certificates or settings.

**Preview status.** The first release still needs signed installation and device testing. See [HANDOFF](HANDOFF.md) for the checklist and [third-party notices](THIRD-PARTY.txt) for library credits.

## Wallpaper and keyboard

After pairing, open **Wallpaper and keyboard** from the Windows tray. Enable Aftertone, select an approved TufAmbient.exe or choose both. Start the companion apps separately. Use **System → Wallpaper & keyboard** on the iPad, or assign the panel to a deck tile. Replacing the paired browser clears these permissions.

- **Aftertone 1.1** supports 16 scene choices, time of day, clock following and Monsoon Window rain intensity. Adjust the controls, tap **Preview on PC**, then **Keep wallpaper** or **Revert**. Aftertone reverts an unconfirmed trial after 45 seconds. Refresh to recheck changes made on the PC.
- **Match keyboard** starts or stops an already running TUF Ambient window. TUF Ambient samples the primary display locally. Sync can continue after disconnect or revoking access. Use Stop in TUF Ambient to end it locally. Keyboard driver support and lighting restoration remain the companion's responsibility.

Run `dotnet run -c Release --project tests -- --desktop` to test the protocol and button behavior with isolated fixtures. This check does not apply wallpaper or start screen sampling.

## Profiles and widgets

After pairing, open **Automatic profiles** in the PC tray. Select a profile, choose the app executable and save the mappings. Focus an approved app for 750 ms to switch decks. Choosing a profile manually pins it for the current connection. Tap **Pinned** to follow apps again. Pairing a new browser clears the mappings.

In **Edit**, pick a tile and choose its size. CPU, memory, GPU activity, GitHub, Codex, notifications, music and mixer widgets can share a slot. Tap **1/2** or **2/2** to change the visible widget. The editor previews the grid. Undo the latest size or stack change on that tile, or cancel to discard the entire draft. Save to keep the layout.

## Timers

Open **System → Focus timer**, or assign **Focus timer** to a tile. Run one timer at a time.

- **Countdown** accepts 1–180 minutes. **Pomodoro** runs four 25-minute focus sessions with three 5-minute breaks. Both use the PC clock and resume at the correct point when the dashboard reconnects. Status appears in the dashboard. There are no background alerts.
- **Music sleep timer** works with a playing Windows session that supports pause. Keep the dashboard connected and visible. Changing the player, a Windows media session list change, locking the PC or losing the connection cancels the scheduled pause. A delayed or unconfirmed pause is never retried.

Use `node tests/browser.cjs --timer` for the additional one-minute expiry check.
