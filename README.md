# iPad Command Center

A private Windows 11 controller for iPad Safari. The Windows tray host owns actions and state.

[Product requirements](docs/PRD.md) · [Implementation plan](docs/ipad-command-center-plan.md) · [PDF](docs/ipad-command-center-plan.pdf) · [Architecture](ARCHITECTURE.md) · [Development status](HANDOFF.md)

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

## Profiles and routines

In the tray, open **Approved actions** to add an executable and optional project folder, a folder, an HTTPS destination, or an application-specific shortcut. Only approve trusted software. The built-in Browser tile opens Bing and Downloads uses the Windows known folder.

Choose **Edit** on the tablet to manage profiles and actions. Templates show Set up until bound. Reorder by drag or the move controls. Assign Custom routine and add up to eight steps. Save, then tap the tile. Cancel stops later steps without undoing completed work. Removing a PC binding resets dependent tiles.
