# Downloads PaddleOCR (PP-OCRv5) models and ONNX Runtime for HyperShot, verifying SHA-256 of every file.
# Run by build.bat; safe to run again (files that are already correct are skipped).
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$root   = Split-Path -Parent $PSScriptRoot
$models = Join-Path $root 'models'
New-Item -ItemType Directory -Force -Path $models | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $models 'licenses') | Out-Null

function Get-Sha([string]$path) { (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant() }

function Get-Verified([string]$url, [string]$dst, [string]$sha) {
    if ((Test-Path -LiteralPath $dst) -and ((Get-Sha $dst) -eq $sha)) {
        Write-Host ('  ok   ' + (Split-Path -Leaf $dst))
        return
    }
    Write-Host ('  get  ' + (Split-Path -Leaf $dst))
    $tmp = $dst + '.part'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $tmp
    if ((Get-Sha $tmp) -ne $sha) {
        Remove-Item -LiteralPath $tmp -Force
        throw ('Checksum mismatch: ' + $url)
    }
    Move-Item -LiteralPath $tmp -Destination $dst -Force
}

# PP-OCRv5 models (Apache-2.0, PaddlePaddle), converted to ONNX by the oar-ocr project
$base = 'https://github.com/GreatV/oar-ocr/releases/download/v0.3.0'
$files = @(
    @('pp-ocrv5_mobile_det.onnx',       '1eb7b4f7ab657ebd1c66d5f79bca7497f29768a2e3c15e52daecbba1a8e4a039'),
    @('eslav_pp-ocrv5_mobile_rec.onnx', '36a66a68097e88b103e0f60f489e88c7239d3ea79d96fbac2d80ac9d134944cd'),
    @('ppocrv5_eslav_dict.txt',         '3e95f1581557162870cacdba5af91a4c6be2890710d395b0c3c7578e7ee5e6eb'),
    @('en_pp-ocrv5_mobile_rec.onnx',    '8307465d3c9ef2ba4055c3bd0be55aafe11f518630212b7598b70ccb376028ac'),
    @('ppocrv5_en_dict.txt',            'e025a66d31f327ba0c232e03f407ae8d105e1e709e7ccb3f408aa778c24e70d6')
)
foreach ($f in $files) { Get-Verified ($base + '/' + $f[0]) (Join-Path $models $f[0]) $f[1] }

# ONNX Runtime 1.20.1 (MIT, Microsoft): only onnxruntime.dll is needed, next to HyperShot.exe
$ortVer = '1.20.1'
$dll    = Join-Path $root 'onnxruntime.dll'
$dllSha = '4cb41e89b8bf30578e1dd95e9c40292d61974a4bfcd666409302c4f0c5aa8ce0'
if ((Test-Path -LiteralPath $dll) -and ((Get-Sha $dll) -eq $dllSha)) {
    Write-Host '  ok   onnxruntime.dll'
} else {
    $zip = Join-Path $env:TEMP ('onnxruntime-win-x64-' + $ortVer + '.zip')
    Get-Verified ('https://github.com/microsoft/onnxruntime/releases/download/v' + $ortVer + '/onnxruntime-win-x64-' + $ortVer + '.zip') $zip '78d447051e48bd2e1e778bba378bec4ece11191c9e538cf7b2c4a4565e8f5581'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $prefix = 'onnxruntime-win-x64-' + $ortVer + '/'
        foreach ($e in $z.Entries) {
            if ($e.FullName -eq ($prefix + 'lib/onnxruntime.dll')) {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $dll, $true)
            } elseif ($e.FullName -eq ($prefix + 'LICENSE') -or $e.FullName -eq ($prefix + 'ThirdPartyNotices.txt')) {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($e, (Join-Path $models ('licenses\onnxruntime-' + $e.Name)), $true)
            }
        }
    } finally {
        $z.Dispose()
    }
    if ((Get-Sha $dll) -ne $dllSha) { throw 'onnxruntime.dll checksum mismatch' }
    Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
    Write-Host '  ok   onnxruntime.dll'
}
