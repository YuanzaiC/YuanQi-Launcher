<#
.SYNOPSIS
    Build the bundled ID table used by the launcher command console.

.DESCRIPTION
    The command console used to read item/block IDs from the selected Minecraft
    instance, so a fresh install (no game files) had nothing to show.
    This script produces Resources\CommandIds.json which ships with the launcher.

    Source: the vanilla client jar of an installed version (ID lists + en_us)
    and the zh_cn language file inside the local assets folder.

.PARAMETER VersionJar
    Vanilla client jar. Defaults to the newest jar that has blockstates.

.PARAMETER McFolder
    .minecraft folder used to locate the zh_cn language file.

.PARAMETER OutFile
    Output path. Defaults to YuanQi Launcher\Resources\CommandIds.json.
#>
[CmdletBinding()]
param(
    [string]$VersionJar,
    [string]$McFolder = 'D:\YuanQiLauncher\.minecraft',
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$Root = Split-Path -Parent $PSScriptRoot
if (-not $OutFile) { $OutFile = Join-Path $Root 'YuanQi Launcher\Resources\CommandIds.json' }

function Read-ZipJson($zip, $name) {
    $e = $zip.Entries | Where-Object { $_.FullName -eq $name } | Select-Object -First 1
    if (-not $e) { return $null }
    $sr = New-Object IO.StreamReader($e.Open(), [Text.Encoding]::UTF8)
    try { return $sr.ReadToEnd() | ConvertFrom-Json } finally { $sr.Dispose() }
}

# --- pick jar -------------------------------------------------
if (-not $VersionJar) {
    $candidates = Get-ChildItem (Join-Path $McFolder 'versions') -Directory | ForEach-Object {
        $j = Join-Path $_.FullName ($_.Name + '.jar')
        if (Test-Path $j) { Get-Item $j }
    }
    $best = $null
    foreach ($j in $candidates) {
        $z = [IO.Compression.ZipFile]::OpenRead($j.FullName)
        try {
            $hasBlocks = $z.Entries | Where-Object { $_.FullName -like 'assets/minecraft/blockstates/*' } | Select-Object -First 1
            $hasLang = $z.Entries | Where-Object { $_.FullName -eq 'assets/minecraft/lang/en_us.json' } | Select-Object -First 1
            if (-not $hasBlocks -or -not $hasLang) { continue }
            if (-not $best -or $j.LastWriteTime -gt $best.LastWriteTime) { $best = $j }
        } finally { $z.Dispose() }
    }
    if (-not $best) { throw "No usable vanilla client jar under $McFolder\versions" }
    $VersionJar = $best.FullName
}
Write-Host "jar: $VersionJar"

# --- chinese language file (asset index -> object) ------------
$zh = $null
$indexes = Join-Path $McFolder 'assets\indexes'
foreach ($f in Get-ChildItem $indexes -Filter *.json | Sort-Object Length -Descending) {
    $j = Get-Content $f.FullName -Raw | ConvertFrom-Json
    $node = $j.objects.PSObject.Properties['minecraft/lang/zh_cn.json']
    if (-not $node) { continue }
    $hash = $node.Value.hash
    $obj = Join-Path $McFolder ("assets\objects\" + $hash.Substring(0, 2) + "\" + $hash)
    if (-not (Test-Path $obj)) { continue }
    $zh = Get-Content $obj -Raw -Encoding UTF8 | ConvertFrom-Json
    Write-Host "zh_cn: $($f.Name) -> $hash"
    break
}
if (-not $zh) { throw "No zh_cn language file found in assets" }

# --- read jar -------------------------------------------------
$zip = [IO.Compression.ZipFile]::OpenRead($VersionJar)
try {
    $en = Read-ZipJson $zip 'assets/minecraft/lang/en_us.json'
    $itemIds = New-Object System.Collections.Generic.List[string]
    $modelIds = New-Object System.Collections.Generic.List[string]
    $blockIds = New-Object System.Collections.Generic.List[string]
    $particleIds = New-Object System.Collections.Generic.List[string]
    $structureIds = New-Object System.Collections.Generic.List[string]
    foreach ($e in $zip.Entries) {
        $p = $e.FullName
        if (-not $p.EndsWith('.json')) { continue }
        if ($p.StartsWith('assets/minecraft/items/')) { $itemIds.Add([IO.Path]::GetFileNameWithoutExtension($p)) }
        elseif ($p.StartsWith('assets/minecraft/models/item/')) { $modelIds.Add([IO.Path]::GetFileNameWithoutExtension($p)) }
        elseif ($p.StartsWith('assets/minecraft/blockstates/')) { $blockIds.Add([IO.Path]::GetFileNameWithoutExtension($p)) }
        elseif ($p.StartsWith('assets/minecraft/particles/')) { $particleIds.Add([IO.Path]::GetFileNameWithoutExtension($p)) }
        elseif ($p.StartsWith('data/minecraft/worldgen/structure/')) { $structureIds.Add([IO.Path]::GetFileNameWithoutExtension($p)) }
    }
} finally { $zip.Dispose() }

if ($itemIds.Count -eq 0) { $itemIds = $modelIds }
Write-Host ("ids: items {0} / blocks {1} / particles {2} / structures {3}" -f $itemIds.Count, $blockIds.Count, $particleIds.Count, $structureIds.Count)

function LangGet($table, $key) {
    if (-not $table) { return $null }
    $n = $table.PSObject.Properties[$key]
    if ($n) { return [string]$n.Value }
    return $null
}

function New-Row($id, $zhText, $enText) {
    return @([string]$id, [string]$zhText, [string]$enText)
}

# --- collect --------------------------------------------------
$cats = [ordered]@{}

$items = New-Object System.Collections.Generic.List[object]
foreach ($id in ($itemIds | Sort-Object -Unique)) {
    $z = LangGet $zh "item.minecraft.$id"
    if (-not $z) { $z = LangGet $zh "block.minecraft.$id" }
    if (-not $z) { continue }
    $e = LangGet $en "item.minecraft.$id"
    if (-not $e) { $e = LangGet $en "block.minecraft.$id" }
    $items.Add((New-Row $id $z $e))
}
$cats['Items'] = $items

$blocks = New-Object System.Collections.Generic.List[object]
foreach ($id in ($blockIds | Sort-Object -Unique)) {
    $z = LangGet $zh "block.minecraft.$id"
    if (-not $z) { continue }
    $blocks.Add((New-Row $id $z (LangGet $en "block.minecraft.$id")))
}
$cats['Blocks'] = $blocks

function CollectPrefix($prefix, [bool]$skipDescription) {
    $out = New-Object System.Collections.Generic.List[object]
    $keys = $zh.PSObject.Properties.Name | Where-Object { $_.StartsWith($prefix) }
    foreach ($k in ($keys | Sort-Object)) {
        if ($skipDescription -and $k.EndsWith('.description')) { continue }
        $id = $k.Substring($prefix.Length)
        if ($id.Length -eq 0) { continue }
        if ($id.Contains('.')) { continue }
        $out.Add((New-Row $id (LangGet $zh $k) (LangGet $en $k)))
    }
    return $out
}

$cats['Entities'] = CollectPrefix 'entity.minecraft.' $false
$cats['Effects'] = CollectPrefix 'effect.minecraft.' $false
$cats['Enchantments'] = CollectPrefix 'enchantment.minecraft.' $false
$cats['Attributes'] = CollectPrefix 'attribute.name.' $false
$cats['Biomes'] = CollectPrefix 'biome.minecraft.' $false
$cats['GameRules'] = CollectPrefix 'gamerule.' $true

$particles = New-Object System.Collections.Generic.List[object]
foreach ($id in ($particleIds | Sort-Object -Unique)) {
    $particles.Add((New-Row $id (LangGet $zh "particle.minecraft.$id") (LangGet $en "particle.minecraft.$id")))
}
$cats['Particles'] = $particles

$structures = New-Object System.Collections.Generic.List[object]
foreach ($id in ($structureIds | Sort-Object -Unique)) {
    $structures.Add((New-Row $id (LangGet $zh "structure.minecraft.$id") (LangGet $en "structure.minecraft.$id")))
}
$cats['Structures'] = $structures

# sounds: subtitle keys carry the sound event name
$sounds = New-Object System.Collections.Generic.List[object]
$soundKeys = $zh.PSObject.Properties.Name | Where-Object { $_.StartsWith('subtitles.') }
foreach ($k in ($soundKeys | Sort-Object)) {
    $sounds.Add((New-Row $k.Substring('subtitles.'.Length) (LangGet $zh $k) (LangGet $en $k)))
}
$cats['Sounds'] = $sounds

# --- write json ----------------------------------------------
function EscJson([string]$s) {
    if ($null -eq $s) { return '' }
    return $s.Replace('\', '\\').Replace('"', '\"')
}

$nl = [char]10
$sb = New-Object Text.StringBuilder
[void]$sb.Append('{' + $nl)
[void]$sb.Append('  "Ver": 1,' + $nl)
[void]$sb.Append('  "Source": "' + (EscJson ([IO.Path]::GetFileNameWithoutExtension($VersionJar))) + '"')
foreach ($cat in $cats.Keys) {
    [void]$sb.Append(',' + $nl + '  "' + $cat + '": [')
    $first = $true
    foreach ($row in $cats[$cat]) {
        if (-not $first) { [void]$sb.Append(',') }
        $first = $false
        [void]$sb.Append('["' + (EscJson $row[0]) + '","' + (EscJson $row[1]) + '","' + (EscJson $row[2]) + '"]')
    }
    [void]$sb.Append(']')
}
[void]$sb.Append($nl + '}' + $nl)

$full = [IO.Path]::GetFullPath($OutFile)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($full)) | Out-Null
[IO.File]::WriteAllText($full, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))

$info = Get-Item $full
Write-Host ("out: " + $info.FullName + " (" + [math]::Round($info.Length / 1KB, 1) + " KB)")
foreach ($cat in $cats.Keys) {
    $n = $cats[$cat].Count
    Write-Host ("  " + $cat.PadRight(14) + " " + $n)
}
