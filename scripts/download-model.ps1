# Downloads intfloat/multilingual-e5-small (ONNX export) into models/multilingual-e5-small.
# Usage (from the repository root):  powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1
$ErrorActionPreference = 'Stop'

$base = 'https://huggingface.co/intfloat/multilingual-e5-small/resolve/main/onnx'
$target = Join-Path $PSScriptRoot '..\models\multilingual-e5-small'
New-Item -ItemType Directory -Force -Path $target | Out-Null

foreach ($file in @('sentencepiece.bpe.model', 'model.onnx')) {
    $destination = Join-Path $target $file
    if (Test-Path $destination) {
        Write-Host "$file already present, skipping."
        continue
    }

    Write-Host "Downloading $file ..."
    # curl.exe ships with Windows 10+ and is much faster than Invoke-WebRequest for large files.
    curl.exe --fail --location --progress-bar --output "$destination.part" "$base/$file"
    if ($LASTEXITCODE -ne 0) { throw "Download of $file failed." }
    Move-Item "$destination.part" $destination
}

Write-Host "Model ready in $((Resolve-Path $target).Path)"
