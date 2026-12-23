# Windows PowerShell 5.1. Keep network, process and service operations inside this fixture.
. (Join-Path $PSScriptRoot '..\scripts\CommandCenter.ps1')
$exe = $PSCommandPath
$mode = 'NoState'
$config = '{}'
$route = '{"TCP":{"443":{"HTTPS":true}},"Web":{"test.ts.net:443":{"Handlers":{"/":{"Proxy":"http://127.0.0.1:48731"}}}}}'
$calls = @()

function Start-Process($FilePath,$WindowStyle) {
    if ((Split-Path -Leaf $FilePath) -ne 'tailscale-ipn.exe') { throw 'Unexpected process' }
    $script:mode = 'Stopped'
}
function Start-LocalCenter($dns) {
    if ($dns -ne 'test.ts.net' -or $mode -ne 'Running') { throw 'Wrong host or order' }
    $script:calls += 'start'
}
function Stop-LocalCenter { $script:calls += 'stop' }
function Invoke-Tailscale {
    $command = $args -join ' '
    if ($command -eq 'status --json --peers=false') {
        return (@{ BackendState=$mode; Self=@{ DNSName='test.ts.net.' } } | ConvertTo-Json)
    }
    if ($command -eq 'serve status --json') { return $script:config }
    $script:calls += $command
    switch ($command) {
        'up' { $script:mode = 'Running' }
        'down' { $script:mode = 'Stopped' }
        'serve --bg http://127.0.0.1:48731' { $script:config = $route }
        'serve --bg http://127.0.0.1:48731 off' { $script:config = '{}' }
        default { throw "Unexpected command $command" }
    }
}
function Assert-Calls($expected) {
    if (($calls -join ',') -ne $expected) { throw "Unexpected calls $calls" }
    $script:calls = @()
}

Start-Center
Start-Center
Assert-Calls 'up,start,serve --bg http://127.0.0.1:48731,start'
Stop-Center
Stop-Center
Assert-Calls 'stop,serve --bg http://127.0.0.1:48731 off,down,stop'
'PASS client launch, startup order and repeated start/stop'

$mode = 'Running'
foreach ($config in @($route.Replace('48731','9000'), '{"AllowFunnel":{"test.ts.net:443":true}}')) {
    try { Start-Center; throw 'Expected route conflict' }
    catch { if ($_.Exception.Message -notlike 'Existing Tailscale*') { throw } }
    Stop-Center
    Assert-Calls 'stop'
}
'PASS occupied HTTPS and public Funnel routes left untouched'
