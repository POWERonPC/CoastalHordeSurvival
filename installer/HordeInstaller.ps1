# Horde Installer: installs MelonLoader 0.7.2 and the Coastal Horde Survival mod for The Long Dark.
# Both files are downloaded from their official GitHub releases and checked by SHA-256. Windows PowerShell 5.1.
param(
    [ValidateSet('gui', 'check', 'install', 'remove')][string]$Action = 'gui',
    [string]$Game = '',      # folder with tld.exe
    [string]$Saves = (Join-Path $env:LOCALAPPDATA 'Hinterland\TheLongDark'),
    [string]$SavesCopy = (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'TheLongDark_SavesCopy')
)
$ErrorActionPreference = 'Stop'
$ML_VER = '0.7.2'
$ML_URL = 'https://github.com/LavaGang/MelonLoader/releases/download/v0.7.2/MelonLoader.x64.zip'
$ML_SHA = '5CEDB66DC5595DE19FD4DD6B4C178440DA293C6D7F511E14BDF0FEA407C9A1F7'
$MOD_API = 'https://api.github.com/repos/POWERonPC/CoastalHordeSurvival/releases/latest'
$MOD_PAGE = 'https://github.com/POWERonPC/CoastalHordeSurvival/releases/'
$MOD_DLL = 'CoastalHordeSurvival.dll'
$NET_PAGE = 'https://dotnet.microsoft.com/download/dotnet/6.0'
$GUIDE = 'https://steamcommunity.com/sharedfiles/filedetails/?id=3864531822'

$script:Box = $null; $script:LogFile = $null
function Say([string]$t) {
    if ($script:LogFile) { [IO.File]::AppendAllText($script:LogFile, "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $t`r`n", [Text.Encoding]::UTF8) }
    if ($script:Box) { $script:Box.AppendText("$t`r`n"); [Windows.Forms.Application]::DoEvents() } else { Write-Output $t | Out-Host }
}
function Stop-Helper([string]$t) { throw [InvalidOperationException]$t }
function Get-Sha([string]$p) { if (Test-Path -LiteralPath $p -PathType Leaf) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash } else { '' } }

function Find-Game {
    $roots = @()
    foreach ($k in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        $i = Get-ItemProperty $k -ErrorAction SilentlyContinue
        if ($i) { $roots += @($i.PSObject.Properties | Where-Object { $_.Name -in 'SteamPath', 'InstallPath' } | ForEach-Object { $_.Value }) }
    }
    $libs = @()
    foreach ($r in ($roots | Where-Object { $_ } | Select-Object -Unique)) {
        $libs += $r
        $v = Join-Path $r 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $v) { $libs += [regex]::Matches([IO.File]::ReadAllText($v), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
    }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $g = Join-Path $l 'steamapps\common\TheLongDark'
        if (Test-Path -LiteralPath (Join-Path $g 'tld.exe')) { return [IO.Path]::GetFullPath($g) }
    }
    return ''
}
function Resolve-Game([string]$g) {
    if (-not $g) { $g = Find-Game }
    if (-not $g) { Stop-Helper 'Игра не найдена. Нажмите «Папка игры» и укажите папку, где лежит tld.exe.' }
    $g = [IO.Path]::GetFullPath($g).TrimEnd('\')
    if (-not (Test-Path -LiteralPath (Join-Path $g 'tld.exe'))) { Stop-Helper "В папке $g нет файла tld.exe. Укажите папку игры The Long Dark." }
    return $g
}
function Assert-Closed([string]$g) {
    $exe = Join-Path $g 'tld.exe'
    if (Get-Process -Name tld -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq $exe }) { Stop-Helper 'Игра запущена. Закройте её и повторите.' }
}
function Get-Loader([string]$g) {      # '' - none, 'broken' - half of it, otherwise the version
    $d = Join-Path $g 'MelonLoader\net6\MelonLoader.dll'; $p = Join-Path $g 'version.dll'
    $a = Test-Path -LiteralPath $d; $b = Test-Path -LiteralPath $p
    if (-not $a -and -not $b -and -not (Test-Path -LiteralPath (Join-Path $g 'MelonLoader'))) { return '' }
    if (-not ($a -and $b)) { return 'broken' }
    $v = [Diagnostics.FileVersionInfo]::GetVersionInfo($d)
    return "$($v.FileMajorPart).$($v.FileMinorPart).$($v.FileBuildPart)"
}
function Test-Net6 { [bool](Get-ChildItem -Path (Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.NETCore.App') -Filter '6.*' -Directory -ErrorAction SilentlyContinue) }
function Show-State([string]$g) {
    Say "Игра: $g"
    $l = Get-Loader $g
    if (-not $l) { Say 'MelonLoader (загрузчик модов): не установлен.' }
    elseif ($l -eq 'broken') { Say 'MelonLoader: установлен не полностью, или version.dll принадлежит другому моду.' }
    elseif ($l -eq $ML_VER) { Say "MelonLoader ${l}: установлен." }
    else { Say "MelonLoader ${l}: установлен. «Орду» проверяли на $ML_VER." }
    if (-not (Test-Net6)) { Say "ВНИМАНИЕ: не найден .NET 6.0 Runtime x64, его требует MelonLoader. Скачайте с сайта Microsoft: $NET_PAGE" }
    Say $(if (Test-Path -LiteralPath (Join-Path $g "Mods\$MOD_DLL")) { 'Мод «Орда»: установлен.' } else { 'Мод «Орда»: не установлен.' })
}

function Get-Download([string]$url, [string]$sha, [string]$name) {
    $dir = Join-Path $env:TEMP 'HordeInstaller'; $null = New-Item -ItemType Directory -Force $dir
    $f = Join-Path $dir $name
    if ((Get-Sha $f) -eq $sha) { return $f }
    Say "Скачиваю $name..."
    $w = New-Object Net.WebClient; $w.Headers.Add('User-Agent', 'HordeInstaller')
    try {
        $t = $w.DownloadFileTaskAsync($url, $f); $end = (Get-Date).AddMinutes(10)
        while (-not $t.IsCompleted) {
            Start-Sleep -Milliseconds 100
            if ($script:Box) { [Windows.Forms.Application]::DoEvents() }
            if ((Get-Date) -gt $end) { $w.CancelAsync(); Stop-Helper 'Скачивание заняло больше 10 минут. Проверьте интернет и повторите.' }
        }
        if ($t.IsFaulted) { Stop-Helper "Не скачалось: $($t.Exception.InnerException.Message)" }
    } finally { $w.Dispose() }
    if ((Get-Sha $f) -ne $sha) { Remove-Item -LiteralPath $f -Force; Stop-Helper "Файл $name скачан с ошибкой: контрольная сумма не совпала. Повторите." }
    return $f
}
function Get-ModRelease {
    try { $r = Invoke-RestMethod $MOD_API -Headers @{ 'User-Agent' = 'HordeInstaller' } -TimeoutSec 30 } catch { Stop-Helper "GitHub не ответил: $($_.Exception.Message)" }
    $a = @($r.assets | Where-Object { $_.name -eq $MOD_DLL })
    if ($a.Count -ne 1 -or $a[0].digest -notmatch '^sha256:([0-9a-f]{64})$') { Stop-Helper "В выпуске мода нет файла $MOD_DLL с контрольной суммой." }
    return @{ Version = $r.tag_name; Url = $a[0].browser_download_url; Sha = $Matches[1].ToUpper() }
}
function Install-Loader([string]$g) {
    $zip = Get-Download $ML_URL $ML_SHA "MelonLoader-$ML_VER.zip"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $files = @($z.Entries | Where-Object { $_.Name })
        foreach ($e in $files) {
            $to = [IO.Path]::GetFullPath((Join-Path $g $e.FullName))
            if (-not $to.StartsWith("$g\", [StringComparison]::OrdinalIgnoreCase)) { Stop-Helper "Лишний путь в архиве: $($e.FullName)" }
            if (Test-Path -LiteralPath $to) { Stop-Helper "В папке игры уже есть файл $($e.FullName). Установка остановлена, ничего не заменено." }
        }
        foreach ($e in $files) {
            $to = Join-Path $g $e.FullName; $null = New-Item -ItemType Directory -Force (Split-Path $to)
            [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $to, $false)
        }
    } finally { $z.Dispose() }
    if ((Get-Loader $g) -ne $ML_VER) { Stop-Helper 'MelonLoader распаковался не полностью.' }
    Say "MelonLoader $ML_VER установлен."
}
function Copy-Saves {
    if (-not (Test-Path -LiteralPath $Saves)) { Say 'Сохранений игры не нашёл, копировать нечего.'; return }
    $to = Join-Path $SavesCopy (Get-Date -Format 'yyyy-MM-dd_HHmmss'); $null = New-Item -ItemType Directory -Force $to
    Copy-Item -Path (Join-Path $Saves '*') -Destination $to -Recurse -Force
    $a = @(Get-ChildItem -LiteralPath $Saves -Recurse -File -Force).Count; $b = @(Get-ChildItem -LiteralPath $to -Recurse -File -Force).Count
    if ($a -ne $b) { Stop-Helper "Скопировались не все сохранения ($b из $a). Установка остановлена." }
    Say "Копия сохранений: $to"
}
function Install-Mod([string]$g) {
    Assert-Closed $g
    $l = Get-Loader $g
    if ($l -eq 'broken') { Stop-Helper 'MelonLoader установлен не полностью, или version.dll принадлежит другому моду. Сначала разберитесь с ним: помощник чужие файлы не трогает.' }
    $m = Get-ModRelease; $dll = Get-Download $m.Url $m.Sha $MOD_DLL
    Copy-Saves
    if (-not $l) { Install-Loader $g } else { Say "MelonLoader $l уже установлен, не трогаю." }
    $to = Join-Path $g "Mods\$MOD_DLL"; $null = New-Item -ItemType Directory -Force (Split-Path $to)
    if ((Get-Sha $to) -eq $m.Sha) { Say "«Орда» $($m.Version) уже установлена." }
    else {
        if (Test-Path -LiteralPath $to) { Copy-Item -LiteralPath $to -Destination "$to.old" -Force; Say "Прежний файл мода сохранён рядом: $MOD_DLL.old" }
        Copy-Item -LiteralPath $dll -Destination $to -Force
        if ((Get-Sha $to) -ne $m.Sha) { Stop-Helper 'Файл мода не записался в папку Mods.' }
        Say "Мод «Орда» $($m.Version) установлен."
    }
    if (-not (Test-Net6)) { Say "ВНИМАНИЕ: не найден .NET 6.0 Runtime x64. Без него мод не запустится, скачайте с сайта Microsoft: $NET_PAGE" }
    Say '--- Готово ---'
    Say 'Запустите игру через Steam. Первый запуск идёт дольше обычного: загрузчик готовит файлы.'
    Say 'Начните отдельное выживание на Прибрежном шоссе. F1 - карта, Ctrl+F1 - сложность.'
}
function Remove-Mod([string]$g) {
    Assert-Closed $g
    $to = Join-Path $g "Mods\$MOD_DLL"
    if (-not (Test-Path -LiteralPath $to)) { Say 'Мода «Орда» в папке Mods нет.'; return }
    Remove-Item -LiteralPath $to -Force
    Say 'Мод «Орда» удалён. MelonLoader, другие моды и сохранения не тронуты.'
}

function Show-Window {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [Windows.Forms.Application]::EnableVisualStyles()
    $f = New-Object Windows.Forms.Form -Property @{ Text = 'Мод «Орда» для The Long Dark: установка (POWERonPC)'; ClientSize = '720,440'; StartPosition = 'CenterScreen'; MinimumSize = '700,400'; Font = (New-Object Drawing.Font 'Segoe UI', 10) }
    $path = New-Object Windows.Forms.TextBox -Property @{ Left = 12; Top = 14; Width = 570; Anchor = 'Top,Left,Right'; ReadOnly = $true }
    $pick = New-Object Windows.Forms.Button -Property @{ Text = 'Папка игры'; Left = 590; Top = 12; Width = 118; Height = 30; Anchor = 'Top,Right' }
    $b1 = New-Object Windows.Forms.Button -Property @{ Text = 'Установить «Орду»'; Left = 12; Top = 52; Width = 190; Height = 38 }
    $b2 = New-Object Windows.Forms.Button -Property @{ Text = 'Проверить'; Left = 210; Top = 52; Width = 130; Height = 38 }
    $b3 = New-Object Windows.Forms.Button -Property @{ Text = 'Удалить мод'; Left = 348; Top = 52; Width = 150; Height = 38 }
    $b4 = New-Object Windows.Forms.Button -Property @{ Text = 'Руководство в Steam'; Left = 506; Top = 52; Width = 202; Height = 38 }
    $box = New-Object Windows.Forms.TextBox -Property @{ Left = 12; Top = 102; Width = 696; Height = 326; Multiline = $true; ReadOnly = $true; ScrollBars = 'Vertical'; Anchor = 'Top,Bottom,Left,Right'; BackColor = 'White' }
    $f.Controls.AddRange(@($path, $pick, $b1, $b2, $b3, $b4, $box)); $script:Box = $box
    $buttons = $pick, $b1, $b2, $b3
    $do = {
        param([scriptblock]$work)
        foreach ($b in $buttons) { $b.Enabled = $false }
        $script:Busy = $true
        try { $g = Resolve-Game $path.Text; $path.Text = $g; & $work $g } catch { Say "СТОП: $($_.Exception.Message)" }
        finally { $script:Busy = $false; foreach ($b in $buttons) { $b.Enabled = $true }; Say '' }
    }
    $pick.Add_Click({ $d = New-Object Windows.Forms.FolderBrowserDialog -Property @{ Description = 'Папка, где лежит tld.exe' }; if ($d.ShowDialog() -eq 'OK') { $path.Text = $d.SelectedPath; & $do { param($g) Show-State $g } } })
    $b1.Add_Click({ & $do { param($g) Install-Mod $g } })
    $b2.Add_Click({ & $do { param($g) Show-State $g } })
    $b3.Add_Click({ if ([Windows.Forms.MessageBox]::Show('Удалить мод «Орда» из папки Mods?', 'Удалить мод', 'YesNo', 'Question') -eq 'Yes') { & $do { param($g) Remove-Mod $g } } })
    $b4.Add_Click({ Start-Process $GUIDE })
    $f.Add_FormClosing({ if ($script:Busy) { $_.Cancel = $true } })
    $f.Add_Shown({ $path.Text = $Game; & $do { param($g) Show-State $g } })
    [void]$f.ShowDialog()
}

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
try { $script:LogFile = Join-Path $env:TEMP 'HordeInstaller.log'; [IO.File]::AppendAllText($script:LogFile, "`r`n=== $Action`r`n", [Text.Encoding]::UTF8) } catch { $script:LogFile = $null }
if ($Action -eq 'gui') { Show-Window; exit 0 }
try {
    [Console]::OutputEncoding = [Text.Encoding]::UTF8
    $g = Resolve-Game $Game
    switch ($Action) { 'check' { Show-State $g } 'install' { Install-Mod $g } 'remove' { Remove-Mod $g } }
    exit 0
} catch { Say "СТОП: $($_.Exception.Message)"; exit 1 }
