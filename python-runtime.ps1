# Builds the Python that ships beside the app and runs m3u8_cf_bypass.py, so that nobody
# has to install Python or curl_cffi. publish.bat calls this.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File python-runtime.ps1 <target folder>
#
# To update: change the versions, addresses and checksums below. python.org and PyPI both
# list the SHA-256 next to each file. The wheels must fit the Python version (cp314).
param([Parameter(Mandatory)][string]$Target)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # the progress bar makes Windows PowerShell download slowly

$python = 'https://www.python.org/ftp/python/3.14.11/python-3.14.11-embed-amd64.zip'
$pypi = 'https://files.pythonhosted.org/packages'
$files = [ordered]@{
    $python = '52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964'
    "$pypi/8f/b0/ace1d6fc05e822b854f9fb0a4a1ce5105f0bad1c19e34653f79bec096ea7/curl_cffi-0.17.1-cp310-abi3-win_amd64.whl" = 'ee47c4c8ae6a5e5893f99008648a6f1cc744ba5d8a42526395597775de589dd6'
    # What curl_cffi needs.
    "$pypi/a7/06/1c3e01e3ba14c39f6d10bfbac52753b7e22259e38088e5cfe1d704918690/cffi-2.1.1-cp314-cp314-win_amd64.whl" = '3222ba5d678f80a030e6afbcc33dc1ae5cb45facabb61cee2c7016b8432fde48'
    "$pypi/6d/39/5eec3296860b94ac20bb8ed807725b88f6adfab3f343df592afd975f5f86/certifi-2026.11.20-py3-none-any.whl" = '7422df25243767b9877031a2248cb14d09ddac9beee846f4cef3d5c9191d488f'
    "$pypi/b6/ae/315bbeee126a769cbde43cf4908acb4b40408d8bf8bbf334dd7368d8dadf/pycparser-3.12-py3-none-any.whl" = 'a076f3f489b39b43ed13563a1dafe42447445bec2e294154ec5c57fcdda4c85e'
}

if (Test-Path -LiteralPath $Target) { throw "$Target exists already." }
$cache = Join-Path $PSScriptRoot 'tools\python-runtime'   # git-ignored
$packages = Join-Path $Target 'Lib\site-packages'
New-Item -ItemType Directory -Force $cache, $packages | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

# .NET, not Get-FileHash: started from PowerShell 7, Windows PowerShell inherits a module path without it.
function Get-Sha256([string]$path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($path)
    try { [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '').ToLower() } finally { $stream.Dispose() }
}

foreach ($url in $files.Keys) {
    $file = Join-Path $cache ($url -split '/')[-1]
    if (-not (Test-Path -LiteralPath $file) -or (Get-Sha256 $file) -ne $files[$url]) {
        Write-Host "Downloading $(Split-Path $file -Leaf)..."
        Invoke-WebRequest $url -OutFile $file -UseBasicParsing
        $actual = Get-Sha256 $file
        if ($actual -ne $files[$url]) { throw "$file has SHA-256 $actual, expected $($files[$url])." }
    }
    $folder = if ($url -eq $python) { $Target } else { $packages }
    [IO.Compression.ZipFile]::ExtractToDirectory($file, $folder)
}

# With a ._pth file Python takes modules from these places only: never from a Python that
# the user has, nor from PYTHONPATH.
$pth = @(Get-ChildItem -LiteralPath $Target -Filter 'python*._pth')
if ($pth.Count -ne 1) { throw "Expected one ._pth file in $Target, found $($pth.Count)." }
[IO.File]::AppendAllText($pth[0].FullName, "`r`nLib\site-packages`r`n")

# -B: no __pycache__ in the release.
$version = & (Join-Path $Target 'python.exe') -B -c "import curl_cffi; print(curl_cffi.__version__)"
if ($LASTEXITCODE -ne 0) { throw 'The bundled Python cannot import curl_cffi.' }
Write-Host "Bundled Python runs curl_cffi $version."
