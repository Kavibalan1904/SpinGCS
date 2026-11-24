$exe = Join-Path $PSScriptRoot "src\SpinGCS.App\bin\Debug\net8.0-windows\SpinGCS.App.exe"
if (Test-Path $exe) {
    Start-Process $exe
} else {
    Write-Host "SpinGCS executable not found. Running one-time build..." -ForegroundColor Yellow
    $env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"
    $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot ".dotnet_home"
    $env:DOTNET_NOLOGO = "1"
    dotnet build (Join-Path $PSScriptRoot "src/SpinGCS.App/SpinGCS.App.csproj") -c Debug
    if ($LASTEXITCODE -eq 0) {
        Start-Process $exe
    }
}
