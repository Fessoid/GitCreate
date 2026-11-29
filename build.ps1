$ErrorActionPreference = 'Stop'
$cache = Join-Path $env:LOCALAPPDATA 'GitCreate\packages'
$null = New-Item -ItemType Directory -Force -Path $cache
function Get-ReleaseArchive($url, $hash) {
    $path = Join-Path $cache ([IO.Path]::GetFileName($url))
    if ((Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $path).Hash -eq $hash) { return $path }
    $download = "$path.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $download
        if ((Get-FileHash -LiteralPath $download).Hash -ne $hash) { throw "Invalid release checksum: $url" }
        Copy-Item -LiteralPath $download -Destination $path -Force
    } finally { if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download } }
    return $path
}
$git = Get-ReleaseArchive 'https://github.com/git-for-windows/git/releases/download/v2.56.1.windows.1/MinGit-2.56.1-64-bit.zip' '4a92850b6e917da4fd010669b614b55dccf5b0ec333a534cc4be4700dfefdafd'
$gh = Get-ReleaseArchive 'https://github.com/cli/cli/releases/download/v2.106.0/gh_2.106.0_windows_amd64.zip' 'd406f442ca0baa3d3e9c695e9cded1aa48e67dad3294b8947e5ab84f980b4844'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs').FullName
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /utf8output /out:GitCreate.exe /win32icon:assets\GitCreate.ico /win32manifest:app.manifest /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Web.Extensions.dll "/resource:$git,MinGit-2.56.1.zip" "/resource:$gh,gh-2.106.0.zip" $sources
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
    Get-Item -LiteralPath 'GitCreate.exe' | Select-Object FullName, Length
} finally {
    Pop-Location
}
