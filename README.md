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
