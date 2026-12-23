param([ValidateSet('Start','Stop')] [string]$Action)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'artifacts\portable\CommandCenter.exe'
$cli = Join-Path $env:ProgramFiles 'Tailscale\tailscale.exe'
$target = 'http://127.0.0.1:48731'

function Invoke-Tailscale {
    if (!(Test-Path -LiteralPath $cli)) { throw 'Install Tailscale for Windows first.' }
    $result = & $cli @args
    if ($LASTEXITCODE) { throw "Tailscale $($args[0]) failed. Check the Tailscale tray app and sign-in." }
    $result
}

function Get-TailState {
    Invoke-Tailscale status --json --peers=false | ConvertFrom-Json
}

function Get-ServeConfig {
    Invoke-Tailscale serve status --json | ConvertFrom-Json
}

function Get-LocalCenter {
    $session = (Get-Process -Id $PID).SessionId
    Get-Process -Name CommandCenter -ErrorAction SilentlyContinue |
        Where-Object { $_.SessionId -eq $session -and $_.Path -eq $exe } |
        Select-Object -First 1
}

function Stop-LocalCenter {
    $app = Get-LocalCenter
    if (!$app) { return }
    $signal = $null
    if (![Threading.EventWaitHandle]::TryOpenExisting("Local\iPadCommandCenter.Exit.$($app.Id)", [ref]$signal)) {
        if ($app.HasExited) { return }
        throw 'Exit the older preview from its tray menu, then use the new launcher.'
    }
    try { [void]$signal.Set() } finally { $signal.Dispose() }
    if (!$app.WaitForExit(10000)) { throw 'Command Center is still closing. Check its tray window.' }
}

function Start-LocalCenter($dns) {
    $app = Get-LocalCenter
    if (!$app) {
        $sdk = Join-Path $root '.local\dotnet'
        if (Test-Path -LiteralPath "$sdk\dotnet.exe") { $env:DOTNET_ROOT_X64 = $sdk }
        $app = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden -PassThru
    }
    $limit = [DateTime]::UtcNow.AddSeconds(20)
    do {
        if ($app.HasExited) { throw 'Host exited. Check for another preview or missing .NET 10 runtimes.' }
        $listener = Get-NetTCPConnection -State Listen -LocalAddress 127.0.0.1 -LocalPort 48731 -ErrorAction SilentlyContinue
        if ($listener) { break }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $limit)
    if ($listener.OwningProcess -ne $app.Id) { throw 'Command Center does not own port 48731. Check the running host.' }
    $request = [Net.HttpWebRequest]::CreateHttp("$target/")
    $request.Proxy = $null
    $request.Host = $dns
    $request.Timeout = 3000
    try { $request.GetResponse().Dispose() }
    catch { throw "Check Connection settings in the Command Center tray. Expected https://$dns" }
}

function Start-Center {
    if (!(Test-Path -LiteralPath $exe)) { throw 'Publish the portable Windows preview first. See README.md.' }
    $state = Get-TailState
    if ($state.BackendState -eq 'NoState') {
        Start-Process -FilePath (Join-Path (Split-Path $cli) 'tailscale-ipn.exe') -WindowStyle Hidden
        for ($i=0; $i -lt 20 -and $state.BackendState -eq 'NoState'; $i++) {
            Start-Sleep -Milliseconds 400
            $state = Get-TailState
        }
    }
    if ($state.BackendState -ne 'Running') {
        Invoke-Tailscale up
        $state = Get-TailState
    }
    for ($i=0; $i -lt 20 -and $state.BackendState -eq 'Starting'; $i++) {
        Start-Sleep -Milliseconds 400
        $state = Get-TailState
    }
    if ($state.BackendState -ne 'Running' -or !$state.Self.DNSName) { throw 'Connect and sign in to Tailscale first.' }
    $dns = $state.Self.DNSName.TrimEnd('.')
    $key = $dns + ':443'
    $config = Get-ServeConfig
    $handler = $config.Web.$key.Handlers.'/'
    if ($config.AllowFunnel.$key -or $config.Foreground -or
        (($handler -or $config.TCP.'443') -and $handler.Proxy -notin $target,"$target/")) {
        throw 'Existing Tailscale configuration conflicts with private HTTPS. No routes were changed.'
    }
    Start-LocalCenter $dns
    if (!$handler) {
        Invoke-Tailscale serve --bg $target
        if ((Get-ServeConfig).Web.$key.Handlers.'/'.Proxy -notin $target,"$target/") { throw 'Could not confirm the private route.' }
    }
    Write-Host 'Ready. Open Command Center on the connected iPad.'
}

function Stop-Center {
    try { Stop-LocalCenter } finally {
        $state = Get-TailState
        $config = Get-ServeConfig
        $key = ([string]$state.Self.DNSName).TrimEnd('.') + ':443'
        if ($config.Web.$key.Handlers.'/'.Proxy -in $target,"$target/") {
            Invoke-Tailscale serve --bg $target off
            $config = Get-ServeConfig
            if ($config.Web.$key.Handlers.'/'.Proxy -in $target,"$target/") { throw 'Command Center route is still active.' }
        }
        if ($config.PSObject.Properties.Name) {
            Write-Warning 'Other Tailscale routes exist. Left the connection alone.'
        } elseif ($state.BackendState -in 'Running','Starting') {
            Invoke-Tailscale down
        }
    }
    Write-Host 'Command Center stopped.'
}

if ($MyInvocation.InvocationName -ne '.') {
    $lock = [Threading.Mutex]::new($false, 'Local\iPadCommandCenter.Launcher')
    try {
        try { $acquired = $lock.WaitOne(30000) } catch [Threading.AbandonedMutexException] { $acquired = $true }
        if (!$acquired) { throw 'Another launcher is still working. Check its window.' }
        if ($Action -eq 'Start') { Start-Center }
        elseif ($Action -eq 'Stop') { Stop-Center }
        else { throw 'Use Start-Command-Center.cmd or Stop-Command-Center.cmd.' }
    } catch {
        Write-Host $_.Exception.Message -ForegroundColor Red
        exit 1
    } finally {
        if ($acquired) { $lock.ReleaseMutex() }
        $lock.Dispose()
    }
}
