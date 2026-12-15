#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('before','after','baseline')][string]$Phase,
    [Parameter(Mandatory)][ValidatePattern('^[\p{L}\p{N}_-]{1,64}$')][string]$Label,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]]$Files,
    [string]$Note = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$folder = Join-Path $root 'Backups'
[void][IO.Directory]::CreateDirectory($folder)
$time = [DateTimeOffset]::Now
$zipPath = Join-Path $folder ("{0:yyyyMMdd-HHmmss-fff}_{1}_{2}.zip" -f $time,$Phase,$Label)
$partial = "$zipPath.partial"
$paths = [Collections.Generic.SortedDictionary[string,string]]::new()
function Add-SnapshotFile([string]$FilePath) {
    $file = Get-Item -LiteralPath $FilePath
    $key = [IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
    if ($file.PSIsContainer -or $key -match '^(\.\./|\.git/|Backups/)' -or [IO.Path]::IsPathRooted($key)) { throw "Invalid input $key" }
    $paths[$key] = $file.FullName
}
foreach ($item in $Files) { Add-SnapshotFile (Join-Path $root $item) }
$head = git -C $root rev-parse HEAD
if ($LASTEXITCODE) { throw 'Cannot identify Git revision' }
$manifest = [ordered]@{
    created = $time.ToString('o'); phase = $Phase; label = $Label; gitBase = $head; note = $Note
    files = [Collections.Generic.List[object]]::new()
}
$zip = [IO.Compression.ZipFile]::Open($partial,'Create')
try {
    foreach ($pair in $paths.GetEnumerator()) {
        $file = [IO.FileInfo]::new($pair.Value)
        $stamp = $file.LastWriteTimeUtc
        $inputFile = $file.OpenRead()
        try {
            $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($inputFile))
            $inputFile.Position = 0
            $entry = $zip.CreateEntry($pair.Key,[IO.Compression.CompressionLevel]::Fastest)
            $outputFile = $entry.Open()
            try { $inputFile.CopyTo($outputFile) } finally { $outputFile.Dispose() }
            $manifest.files.Add([ordered]@{path=$pair.Key; modifiedUtc=$stamp.ToString('o'); bytes=$inputFile.Length; sha256=$hash})
        } finally { $inputFile.Dispose() }
    }
    $writer = [IO.StreamWriter]::new($zip.CreateEntry('manifest.json').Open())
    try { $writer.Write(($manifest | ConvertTo-Json -Depth 5)) } finally { $writer.Dispose() }
} finally { $zip.Dispose() }
$zip = [IO.Compression.ZipFile]::OpenRead($partial)
try {
    $reader = [IO.StreamReader]::new($zip.GetEntry('manifest.json').Open())
    try { $saved = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable } finally { $reader.Dispose() }
    if ($saved.files.Count -ne $paths.Count) { throw 'Incomplete manifest' }
    foreach ($item in $manifest.files) {
        $stream = $zip.GetEntry($item.path).Open()
        try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) } finally { $stream.Dispose() }
        if ($actual -ne $item.sha256) { throw "Checksum mismatch $($item.path)" }
        if ([IO.File]::GetLastWriteTimeUtc($paths[$item.path]).ToString('o') -ne $item.modifiedUtc) { throw "Source changed during backup $($item.path)" }
    }
} finally { $zip.Dispose() }
[IO.File]::Move($partial,$zipPath)
Write-Output "Verified $($paths.Count) files in $zipPath"
