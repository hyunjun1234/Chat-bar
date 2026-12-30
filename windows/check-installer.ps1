# Installs ChatBarSetup.exe silently and checks the installed app: it starts, reaches the
# Google sign-in page, stays a single instance, quits and uninstalls cleanly.
# For a throwaway machine: it removes the Chat Bar of the current user.
param([string]$Images)
$ErrorActionPreference = 'Stop'
$app = "$env:LOCALAPPDATA\Programs\Chat Bar\ChatBar.exe"
$data = "$env:LOCALAPPDATA\ChatBar"
$failed = 0

function Check($ok, $name) {
    if ($ok) { "ok    $name" } else { "FAIL  $name"; $script:failed++ }
}
function Wait-Until([scriptblock]$condition, [int]$seconds = 20) {
    for ($i = 0; $i -lt $seconds * 5; $i++) { if (& $condition) { return $true }; Start-Sleep -Milliseconds 200 }
    return $false
}
function Running { @(Get-Process ChatBar -ErrorAction SilentlyContinue) }
function Save-Screen($name) {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $area = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap = New-Object System.Drawing.Bitmap $area.Width, $area.Height
    [System.Drawing.Graphics]::FromImage($bitmap).CopyFromScreen($area.Location, [System.Drawing.Point]::Empty, $area.Size)
    $bitmap.Save("$Images\$name.png")
}

New-Item -ItemType Directory -Force $Images | Out-Null
$setup = Start-Process .\ChatBarSetup.exe '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait -PassThru
Check ($setup.ExitCode -eq 0 -and (Test-Path $app)) 'installs without an administrator'
$shortcut = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Chat Bar.lnk"
Check (Test-Path $shortcut) 'start menu shortcut'

Start-Process $app
Check (Wait-Until { (Running).Count -eq 1 -and (Running)[0].MainWindowHandle -ne 0 }) 'opens a window'
Start-Sleep 12
Save-Screen 'sign-in'
Check ((Running)[0].Responding) 'responds'
Start-Process $app -Wait
Check ((Running).Count -eq 1) 'a second start does not add another copy'
Check (Test-Path "$data\WebView2") 'keeps its data in the user folder'

$setup = Start-Process .\ChatBarSetup.exe '/VERYSILENT', '/SUPPRESSMSGBOXES', '/MERGETASKS=!startmenu' -Wait -PassThru
Check ($setup.ExitCode -eq 0 -and (Running).Count -eq 0) 'installing again closes the running copy'
Check (-not (Test-Path $shortcut)) 'and removes the start menu shortcut when it is turned off'

Start-Process $app '--hidden'
Check (Wait-Until { (Running).Count -eq 1 }) 'starts in the tray'
Start-Sleep 5
Check ((Running)[0].MainWindowHandle -eq 0) 'without a window'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path $run)) { New-Item $run | Out-Null }
Set-ItemProperty $run ChatBar 'test'
Get-Content "$data\log.txt"

Start-Process "$env:LOCALAPPDATA\Programs\Chat Bar\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait
Check (Wait-Until { -not (Test-Path $app) }) 'uninstalls while running'
Check ((Running).Count -eq 0) 'nothing keeps running'
Check (-not (Test-Path $data)) 'removes the sign-in data'
Check (-not (Get-Item $run).GetValue('ChatBar')) 'removes the startup entry'
Check (-not (Test-Path 'HKCU:\Software\Classes\AppUserModelId\hyunjun1234.ChatBar')) 'removes the notification entry'
exit $failed
