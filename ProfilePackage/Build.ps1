$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$release = Join-Path $root 'dist'
$null = New-Item -ItemType Directory -Path $release -Force
$exe = Join-Path $root 'ProfileSwitcher\ChatGPT Account Switcher.exe'
$readme = Join-Path $root 'README.md'
if (!(Test-Path -LiteralPath $readme)) { $readme = Join-Path $root 'ProfileREADME.md' }
$payload = [ordered]@{
    'ChatGPT Account Switcher.exe' = $exe
    'README.md' = $readme
    'NOTICES.txt' = Join-Path $root 'ProfileSwitcher\NOTICES.txt'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$staging = Join-Path $root ('setup-build-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $staging
try {
    $zip = Join-Path $staging 'payload.zip'
    $archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $payload.GetEnumerator()) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$entry.Value,$entry.Key)
        }
    } finally { $archive.Dispose() }
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $setup = Join-Path $staging 'ChatGPT Account Switcher Setup.exe'
    & "$fx\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:System.Core.dll "/resource:$zip,release" "/win32icon:$root\ProfileSwitcher\Desk.ico" "/out:$setup" "$root\ProfileSwitcher\Version.cs" "$PSScriptRoot\Setup.cs"
    if ($LASTEXITCODE) { throw 'Setup build failed.' }
    $test = Start-Process -FilePath $setup -ArgumentList '--check' -WorkingDirectory $staging -WindowStyle Hidden -Wait -PassThru
    if ($test.ExitCode) { throw 'Test installation failed.' }
    $extracted = @(Get-ChildItem -LiteralPath $staging -Directory -Filter 'setup-check-*')
    if ($extracted.Count -ne 1) { throw 'The test did not produce a single installer directory.' }
    foreach ($entry in $payload.GetEnumerator()) {
        $copy = Join-Path $extracted[0].FullName $entry.Key
        if ((Get-FileHash -LiteralPath $entry.Value).Hash -ne (Get-FileHash -LiteralPath $copy).Hash) {
            throw "The installed $($entry.Key) differs from the release file."
        }
    }
    Copy-Item -LiteralPath $setup -Destination $release -Force
    Write-Output 'Setup passed two installations in a disposable folder.'
} finally {
    $resolved = (Get-Item -LiteralPath $staging).FullName
    if ([IO.Path]::GetDirectoryName($resolved) -eq $root -and [IO.Path]::GetFileName($resolved) -match '^setup-build-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse
    }
}
