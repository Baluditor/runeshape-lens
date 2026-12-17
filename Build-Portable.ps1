#requires -Version 7.0
param(
    [ValidateRange(1,64)][int]$Jobs = 6,
    [ValidatePattern('^10\.0\.\d+$')][string]$Runtime = '10.0.16'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$n = Join-Path $PSScriptRoot 'obj\native'
$project = Join-Path $PSScriptRoot 'RuneshapeLens.csproj'
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $n,$dist | Out-Null

function Get-LensSource([string]$Name, [string]$Url, [string]$Hash) {
    $file = Join-Path $n $Name
    if (!(Test-Path -LiteralPath $file)) {
        Invoke-WebRequest -Uri $Url -OutFile "$file.partial" -TimeoutSec 180
        if ((Get-FileHash -LiteralPath "$file.partial").Hash -ne $Hash) { throw "Download failed verification for $Name." }
        Move-Item -LiteralPath "$file.partial" -Destination $file
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $Hash) { throw "Unexpected checksum for $Name." }
    if ($Name.EndsWith('.zip')) {
        [IO.Compression.ZipFile]::ExtractToDirectory($file, $n, $true)
    }
}

foreach ($tool in 'cmake','ninja','gcc','g++','dotnet','objdump') {
    Get-Command $tool -CommandType Application -ErrorAction Stop | Out-Null
}
if ((& g++ -dumpmachine) -ne 'x86_64-w64-mingw32') { throw 'Use the x64 MinGW-w64 compiler.' }
Get-LensSource 'leptonica-1.87.0.zip' 'https://codeload.github.com/DanBloomberg/leptonica/zip/refs/tags/1.87.0' '2CFB7EBE6036F3D017280FA9A000C9699AB28BE8DFF8BE8E2E948E2C79917EDA'
Get-LensSource 'tesseract-5.5.5.zip' 'https://codeload.github.com/tesseract-ocr/tesseract/zip/refs/tags/5.5.5' 'BC073CFB7117C5EA29B4B41D57EC740B90AAFD7B3F631F268904209FC999C394'
Get-LensSource 'eng.traineddata' 'https://raw.githubusercontent.com/tesseract-ocr/tessdata_fast/87416418657359cb625c412a48b6e1d6d41c29bd/eng.traineddata' '7D4322BD2A7749724879683FC3912CB542F19906C83BCC1A52132556427170B2'

# Lens sends greyscale pixels directly. The reader needs no file codecs,
# network libraries, training tools or external C++ runtime.
$l = "$n\leptonica-1.87.0"
$t = "$n\tesseract-5.5.5"
$prefix = "$n\prefix"
$map = '-ffile-prefix-map="' + ($n -replace '\\','/') + '"=/ocr'
$common = @('-G', 'Ninja', '-DCMAKE_BUILD_TYPE=Release', "-DCMAKE_INSTALL_PREFIX=$prefix", "-DCMAKE_C_FLAGS_RELEASE=-O2 -DNDEBUG -DMINIMUM_SEVERITY=5 $map", "-DCMAKE_CXX_FLAGS_RELEASE=-O2 -DNDEBUG -DTESSERACT_DISABLE_DEBUG_FONTS $map")
function Invoke-LensCMake {
    & cmake @args
    if ($LASTEXITCODE -ne 0) { throw 'The OCR build failed.' }
}
Invoke-LensCMake -S $l -B "$n\lept-build" @common -DSW_BUILD=OFF -DBUILD_SHARED_LIBS=OFF -DBUILD_PROG=OFF -DENABLE_ZLIB=OFF -DENABLE_PNG=OFF -DENABLE_JPEG=OFF -DENABLE_OPENJPEG=OFF -DENABLE_GIF=OFF -DENABLE_WEBP=OFF -DENABLE_TIFF=OFF
Invoke-LensCMake --build "$n\lept-build" --target install --parallel $Jobs
Invoke-LensCMake -S $t -B "$n\tess-build" @common "-DCMAKE_PREFIX_PATH=$prefix" -DBUILD_SHARED_LIBS=ON -DBUILD_TRAINING_TOOLS=OFF -DGRAPHICS_DISABLED=ON -DDISABLED_LEGACY_ENGINE=ON -DDISABLE_ARCHIVE=ON -DDISABLE_CURL=ON -DDISABLE_TIFF=ON -DENABLE_NATIVE=OFF -DOPENMP_BUILD=OFF -DENABLE_CCACHE=OFF '-DCMAKE_SHARED_LINKER_FLAGS=-static -static-libgcc -static-libstdc++ -s'
Invoke-LensCMake --build "$n\tess-build" --target libtesseract --parallel $Jobs
$lib = Join-Path $n 'tess-build\bin\libtesseract55.dll'
$imports = & objdump -p $lib | Select-String 'DLL Name:' | ForEach-Object { ($_.Line -split 'DLL Name: ')[-1].Trim() }
if ($LASTEXITCODE -ne 0 -or !$imports) { throw 'Could not verify the native reader.' }
foreach ($dll in $imports) {
    if ($dll -notmatch '^(KERNEL32|msvcrt|ucrtbase|api-ms-win-crt-[a-z0-9-]+)\.dll$') { throw "Unexpected dependency $dll" }
}

$properties = @('-p:SelfContained=true','-p:PublishSingleFile=true',"-p:LensRuntime=$Runtime")
& dotnet restore $project -r win-x64 @properties
if ($LASTEXITCODE -ne 0) { throw 'Could not restore the .NET runtime.' }
$assets = Get-Content -LiteralPath "$PSScriptRoot\obj\project.assets.json" -Raw | ConvertFrom-Json -AsHashtable
$nuget = $assets.project.restore.packagesPath
$core = Join-Path $nuget "microsoft.netcore.app.runtime.win-x64\$Runtime"
$desktop = Join-Path $nuget "microsoft.windowsdesktop.app.runtime.win-x64\$Runtime"
$licenses = (Get-Item (Get-Command g++ -CommandType Application).Source).Directory.Parent.FullName + '\licenses'
$notices = @(
    "Runeshape Lens  /  Third-party notices"
    "Runeshape combinations and effects from https://poe2db.tw/us/Runeshape_Combinations"
    "Island ratings from https://docs.google.com/spreadsheets/d/16YU8mSS7TdLPdmOunVjiPn_NrKVGfcnMkuMQDy8jgZA/"
    "Exchange estimates from https://poe.ninja"
    "Tesseract 5.5.5 and English tessdata_fast model. Apache License 2.0."
    "https://github.com/tesseract-ocr/tesseract and https://github.com/tesseract-ocr/tessdata_fast"
    (Get-Content -Raw -LiteralPath "$t\LICENSE")
    "Leptonica 1.87.0  /  https://github.com/DanBloomberg/leptonica"
    (Get-Content -Raw -LiteralPath "$l\leptonica-license.txt")
    ".NET and .NET Desktop $Runtime  /  https://dotnet.microsoft.com/"
    (Get-Content -Raw -LiteralPath "$core\LICENSE.TXT")
    (Get-Content -Raw -LiteralPath "$desktop\LICENSE")
    (Get-Content -Raw -LiteralPath "$core\THIRD-PARTY-NOTICES.TXT")
    "Windows SDK .NET projections and C#/WinRT  /  https://aka.ms/WinSDKLicenseURL"
    "MinGW-w64, winpthreads and the GCC runtime"
    (Get-Content -Raw -LiteralPath "$licenses\mingw-w64\COPYING.MinGW-w64-runtime.txt")
    (Get-Content -Raw -LiteralPath "$licenses\winpthreads\COPYING")
    (Get-Content -Raw -LiteralPath "$licenses\gcc\COPYING.RUNTIME")
    (Get-Content -Raw -LiteralPath "$licenses\gcc\COPYING3")
)
[IO.File]::WriteAllText("$n\Notices.txt", ($notices -join [Environment]::NewLine))
$stage = Join-Path $n 'single'
& dotnet publish $project -c Release -r win-x64 @properties --no-restore -o $stage -warnaserror
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
$files = @(Get-ChildItem -LiteralPath $stage -File -Recurse)
if ($files.Length -ne 1 -or $files[0].Name -ne 'Runeshape Lens.exe') { throw 'Expected one self-contained executable.' }

# Verify an isolated copy with an empty extraction cache before replacing the download.
$test = Join-Path $n ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $test | Out-Null
$copy = Join-Path $test 'Runeshape-Lens.exe'
Copy-Item -LiteralPath $files[0].FullName -Destination $copy
$start = [Diagnostics.ProcessStartInfo]::new($copy, '--verify-bundle')
$start.WorkingDirectory = $test
$start.UseShellExecute = $false
$start.WindowStyle = 'Hidden'
$start.Environment['DOTNET_BUNDLE_EXTRACT_BASE_DIR'] = "$test\cache"
$start.Environment['DOTNET_ROOT'] = "$test\empty"
$start.Environment['DOTNET_ROOT_X64'] = "$test\empty"
$start.Environment['PATH'] = "$env:SystemRoot\System32;$env:SystemRoot"
$proc = [Diagnostics.Process]::Start($start)
if (!$proc.WaitForExit(60000)) { throw 'The verification did not finish in one minute.' }
if ($proc.ExitCode -ne 0) { throw "Portable verification failed with code $($proc.ExitCode)." }
$reader = Get-ChildItem -LiteralPath "$test\cache" -Filter libtesseract55.dll -File -Recurse
if (!$reader -or (Get-FileHash -LiteralPath $reader.FullName).Hash -ne (Get-FileHash -LiteralPath $lib).Hash) {
    throw 'The executable did not extract the expected text reader.'
}
$exe = Join-Path $dist 'Runeshape-Lens.exe'
Copy-Item -LiteralPath $copy -Destination $exe -Force
$hash = (Get-FileHash -LiteralPath $exe).Hash
"$hash  Runeshape-Lens.exe" | Set-Content -LiteralPath "$dist\SHA256SUMS.txt" -Encoding ascii
Write-Output "Verified $exe"
Write-Output "SHA-256 $hash"
