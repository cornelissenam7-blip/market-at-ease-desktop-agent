param([string]$OutputDirectory=(Join-Path $PSScriptRoot 'dist\speech'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$archive=Join-Path $OutputDirectory 'whisper-bin-x64.zip'
$model=Join-Path $OutputDirectory 'ggml-large-v3-turbo-q5_0.bin'
if (!(Test-Path -LiteralPath $archive)) {Invoke-WebRequest -Uri 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip' -OutFile $archive}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne 'ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b') {throw 'Whisper executable archive checksum mismatch'}
Expand-Archive -LiteralPath $archive -DestinationPath $OutputDirectory -Force
if (!(Test-Path -LiteralPath $model)) {Invoke-WebRequest -Uri 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin' -OutFile $model}
if ((Get-FileHash -LiteralPath $model -Algorithm SHA1).Hash -ne 'e050f7970618a659205450ad97eb95a18d69c9ee') {throw 'Whisper model checksum mismatch'}
Write-Host 'Whisper and multilingual model installed.'

