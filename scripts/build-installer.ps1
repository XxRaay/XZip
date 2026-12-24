param(
    [string]$Configuration = "Release",
    [string]$Platform = "x64",
    [string]$Runtime = "win-x64",
    [string]$Version = "",
    [string]$IsccPath = "",
    [switch]$SkipShellExt
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src\XZip.App\XZip.App.csproj"
$helperProject = Join-Path $repoRoot "src\XZip.Helper\XZip.Helper.csproj"
$shellExtProject = Join-Path $repoRoot "src\XZip.ShellExt\XZip.ShellExt.vcxproj"
$shellExtDll = Join-Path $repoRoot "src\XZip.ShellExt\x64\$Configuration\XZip.ShellExt.dll"
$issPath = Join-Path $repoRoot "installer\XZip.iss"

$artifactsDir = Join-Path $repoRoot "artifacts"
$publishRoot = Join-Path $artifactsDir "publish"
$appPublishDir = Join-Path $publishRoot "app"
$helperPublishDir = Join-Path $publishRoot "helper"
$outputDir = Join-Path $repoRoot "installer\output"

if (!(Test-Path $appProject)) { throw "Project not found: $appProject" }
if (!(Test-Path $helperProject)) { throw "Project not found: $helperProject" }
if (!(Test-Path $issPath)) { throw "Installer script not found: $issPath" }

# ---------------------------------------------------------------------------
# Version (x.y.z) -> Inno Setup wants a 4-part version for VersionInfoVersion
# ---------------------------------------------------------------------------
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$props = Get-Content (Join-Path $repoRoot "Directory.Build.props")
    $Version = [string]$props.Project.PropertyGroup.Version
    if ([string]::IsNullOrWhiteSpace($Version)) { $Version = "0.3.0" }
}
$Version = $Version.Trim().TrimStart("v", "V")
if ($Version -notmatch '^\d+\.\d+\.\d+') {
    throw "Version must look like MAJOR.MINOR.PATCH (got '$Version')"
}
$versionParts = $Version.Split(".")
while ($versionParts.Count -lt 4) { $versionParts += "0" }
$Version4 = ($versionParts[0..3] -join ".")

# ---------------------------------------------------------------------------
# Locate tools
# ---------------------------------------------------------------------------
function Find-MSBuild {
    if ($env:XZIP_MSBUILD -and (Test-Path $env:XZIP_MSBUILD)) { return $env:XZIP_MSBUILD }

    $cmd = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" 2>$null |
            Select-Object -First 1
        if ($found) { return $found }
    }

    $fallbacks = @(
        "C:\Program Files\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe",
        "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe",
        "D:\VSBuildTools\MSBuild\Current\Bin\MSBuild.exe"
    )
    foreach ($candidate in $fallbacks) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

function Find-Iscc {
    param([string]$Explicit)
    $candidates = @(
        $Explicit,
        $env:ISCC,
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        "D:\InnoSetup\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    $fromPath = Get-Command iscc.exe -ErrorAction SilentlyContinue
    if ($fromPath) { $candidates += $fromPath.Source }
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return (Resolve-Path $candidate).Path }
    }
    return $null
}

$dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
if (-not $dotnet) { throw "dotnet SDK not found in PATH." }
$dotnet = $dotnet.Source

$iscc = Find-Iscc -Explicit $IsccPath
if (-not $iscc) {
    throw "Inno Setup (ISCC.exe) not found. Install Inno Setup 6 or pass -IsccPath <path>."
}

Write-Host "==> XZip installer build"
Write-Host "    Version:     $Version ($Version4)"
Write-Host "    Runtime:     $Runtime"
Write-Host "    dotnet:      $dotnet"
Write-Host "    Inno Setup:  $iscc"

# ---------------------------------------------------------------------------
# 1. Publish the helper self-contained (used by the shell extension)
# ---------------------------------------------------------------------------
Write-Host "==> Publishing xzip-helper ($Runtime, self-contained)"
if (Test-Path $helperPublishDir) { Remove-Item $helperPublishDir -Recurse -Force }
& $dotnet publish $helperProject -c $Configuration -r $Runtime --self-contained true `
    -p:Version=$Version -p:DebugType=None -p:DebugSymbols=false `
    -o $helperPublishDir --nologo
if ($LASTEXITCODE -ne 0) { throw "xzip-helper publish failed with exit code $LASTEXITCODE" }

# ---------------------------------------------------------------------------
# 2. Publish the WinUI app self-contained (.NET + Windows App SDK included)
# ---------------------------------------------------------------------------
Write-Host "==> Publishing XZip.App ($Runtime, self-contained)"
if (Test-Path $appPublishDir) { Remove-Item $appPublishDir -Recurse -Force }
& $dotnet publish $appProject -c $Configuration -r $Runtime --self-contained true `
    -p:Platform=$Platform -p:WindowsPackageType=None -p:Version=$Version `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $appPublishDir --nologo
if ($LASTEXITCODE -ne 0) { throw "XZip.App publish failed with exit code $LASTEXITCODE" }

# ---------------------------------------------------------------------------
# 3. Overlay the self-contained helper next to the app
# ---------------------------------------------------------------------------
Write-Host "==> Overlaying xzip-helper into the app folder"
& robocopy $helperPublishDir $appPublishDir /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Failed to overlay helper files (robocopy exit code $LASTEXITCODE)" }
$global:LASTEXITCODE = 0

# ---------------------------------------------------------------------------
# 4. Build the C++ shell extension and copy it next to the app
# ---------------------------------------------------------------------------
if (-not $SkipShellExt) {
    $msbuild = Find-MSBuild
    if (-not $msbuild) {
        throw "MSBuild (Visual Studio / Build Tools with C++) not found. Install VS Build Tools or pass -SkipShellExt."
    }

    Write-Host "==> Building XZip.ShellExt (C++, $Configuration|$Platform)"
    & $msbuild $shellExtProject /p:Configuration=$Configuration /p:Platform=$Platform /p:PlatformToolset=v143 /m /nologo /v:m
    if ($LASTEXITCODE -ne 0) { throw "XZip.ShellExt build failed with exit code $LASTEXITCODE" }
}

if (Test-Path $shellExtDll) {
    Copy-Item $shellExtDll (Join-Path $appPublishDir "XZip.ShellExt.dll") -Force
}
else {
    Write-Warning "XZip.ShellExt.dll not found; the installer will not include Explorer context menu integration."
}

# Drop debug symbols from the payload.
Get-ChildItem $appPublishDir -Recurse -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

$required = @("XZip.App.exe", "xzip-helper.exe", "XZip.ico")
foreach ($file in $required) {
    if (!(Test-Path (Join-Path $appPublishDir $file))) {
        throw "Published app is missing required file: $file"
    }
}

$payloadBytes = (Get-ChildItem $appPublishDir -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("    Payload:     {0:N1} MB ({1} files)" -f ($payloadBytes / 1MB), (Get-ChildItem $appPublishDir -Recurse -File).Count)

# ---------------------------------------------------------------------------
# 5. Compile the Inno Setup installer
# ---------------------------------------------------------------------------
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$installerName = "XZip-Setup-$Version"
$installerPath = Join-Path $outputDir "$installerName.exe"
if (Test-Path $installerPath) { Remove-Item $installerPath -Force }

Write-Host "==> Compiling installer with Inno Setup"
& $iscc "/DAppVersion=$Version" "/DAppVersion4=$Version4" "/DSourceDir=$appPublishDir" `
    "/O$outputDir" "/F$installerName" $issPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed with exit code $LASTEXITCODE" }

if (!(Test-Path $installerPath)) {
    throw "Installer was not produced at $installerPath"
}

$sizeMb = [math]::Round((Get-Item $installerPath).Length / 1MB, 1)
Write-Host ""
Write-Host "Done. Installer created:"
Write-Host "  $installerPath ($sizeMb MB)"
Write-Host ""
