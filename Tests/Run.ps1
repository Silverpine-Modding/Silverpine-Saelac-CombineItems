param([switch]$WithMods, [switch]$Screenshots)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
dotnet build (Join-Path $PSScriptRoot 'Checks.csproj') -c Release --nologo -m:1 -p:UseSharedCompilation=false
if ($LASTEXITCODE) { throw 'Test build failed.' }

$parent = [IO.Directory]::CreateDirectory((Join-Path $game 'artifacts')).FullName
if ((Get-Item -LiteralPath $parent).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked test directory.' }
$root = Join-Path $parent ('CombineItemsTest-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
Write-Output "Isolated test player in $root"
$marker = Join-Path $root 'combine-items-test.instance'
New-Item -ItemType File -Path $marker | Out-Null
# The workspace's existing test preloader redirects Application.persistentDataPath.
New-Item -ItemType File -Path (Join-Path $root 'acacia-unlocked-test.instance') | Out-Null
foreach ($name in 'Silverpine.exe','UnityPlayer.dll','winhttp.dll','doorstop_config.ini','MonoBleedingEdge') {
    Copy-Item -LiteralPath (Join-Path $game $name) -Destination $root -Recurse
}
$data = [IO.Directory]::CreateDirectory((Join-Path $root 'Silverpine_Data')).FullName
Get-ChildItem -LiteralPath (Join-Path $game 'Silverpine_Data') |
    Where-Object Name -ne 'StreamingAssets' | Copy-Item -Destination $data -Recurse
$streaming = [IO.Directory]::CreateDirectory((Join-Path $data 'StreamingAssets')).FullName
Get-ChildItem -LiteralPath (Join-Path $game 'Silverpine_Data\StreamingAssets') -File | Copy-Item -Destination $streaming
$plugins = [IO.Directory]::CreateDirectory((Join-Path $root 'BepInEx\plugins')).FullName
$patchers = [IO.Directory]::CreateDirectory((Join-Path $root 'BepInEx\patchers')).FullName
Copy-Item -LiteralPath (Join-Path $game 'BepInEx\core') -Destination (Join-Path $root 'BepInEx') -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\..\AcaciaUnlocked\Tests\Isolation\bin\Release\netstandard2.1\AcaciaUnlockedIsolation.dll') -Destination $patchers
Copy-Item -LiteralPath (Join-Path $game 'BepInEx\plugins\ModdingTools') -Destination $plugins -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\bin\Release\netstandard2.1\CombineItems.dll') -Destination $plugins
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\netstandard2.1\CombineItems.Checks.dll') -Destination $plugins

if ($WithMods) {
    foreach ($mod in 'CustomItemLoader','AdditionalEquipmentSlots','CompanionParty','ShowItem','CustomRumors','MonsterDialogue') {
        Copy-Item -LiteralPath (Join-Path $game "BepInEx\plugins\$mod\$mod.dll") -Destination $plugins
    }
    $packs = [IO.Directory]::CreateDirectory((Join-Path $root 'BepInEx\config\CustomItemLoader\CombineTest')).FullName
    $tool = @{ id = 'compass'; name = 'Moonstone Compass'; category = 'Tool'; clone = 'Gold Ring'
        useCloneVisuals = $true; value = 10; description = 'A needle of polished moonstone.' }
    @{ packId = 'combine.test'; items = @($tool) } | ConvertTo-Json -Depth 4 |
        Set-Content -LiteralPath (Join-Path $packs 'items.json') -Encoding utf8
}

$graphics = '-nographics'
if ($Screenshots) {
    $graphics = '-screen-width 1440 -screen-height 900 -screen-fullscreen 0'
    New-Item -ItemType File -Path (Join-Path $root 'screenshots.instance') | Out-Null
}
$process = Start-Process -FilePath (Join-Path $root 'Silverpine.exe') -WorkingDirectory $root -WindowStyle Hidden -PassThru -ArgumentList "-batchmode $graphics -logFile test.log"
if (!$process.WaitForExit(100000)) {
    $process.Kill()
    throw "Test instance timed out."
}
$lines = Get-Content -LiteralPath (Join-Path $root 'checks.txt')
$lines
if ($process.ExitCode -ne 0 -or $lines[-1] -ne 'PASSED') { throw "Checks failed." }
$version = ([xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\CombineItems.csproj') -Raw)).Project.PropertyGroup.Version
$evidence = [IO.Directory]::CreateDirectory((Join-Path $parent "CombineItems-$version-validation")).FullName
$mode = if ($WithMods) { 'with-mods' } else { 'native' }
Copy-Item -LiteralPath (Join-Path $root 'checks.txt') -Destination (Join-Path $evidence "$mode.txt")
if ($Screenshots) {
    foreach ($name in 'picker.png','preview.png') {
        Copy-Item -LiteralPath (Join-Path $root $name) -Destination $evidence
    }
}
if ((Test-Path -LiteralPath $marker -PathType Leaf) -and [IO.Path]::GetDirectoryName($root) -eq $parent -and
    [IO.Path]::GetFileName($root) -match '^CombineItemsTest-[a-f0-9]{32}$' -and (Resolve-Path -LiteralPath $root).Path -eq $root -and
    !((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    Remove-Item -LiteralPath $root -Recurse -Force
}
