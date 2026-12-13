param([string]$SigningThumbprint)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    cargo build --locked --release --target x86_64-pc-windows-gnu
    if ($LASTEXITCODE -ne 0) { throw 'Rust build failed.' }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $references = @(
        "/r:$framework\WPF\PresentationFramework.dll"
        "/r:$framework\WPF\PresentationCore.dll"
        "/r:$framework\WPF\WindowsBase.dll"
        "/r:$framework\System.Xaml.dll"
        '/r:System.Security.dll'
    )
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ /out:PasswordKeyGenerator.exe /resource:src\window.xaml,window.xaml /resource:target\x86_64-pc-windows-gnu\release\password_generator.exe,generator.exe @references .\src\App.cs .\src\Vault.cs .\src\VaultUi.cs .\src\WindowsHello.cs
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    if ($SigningThumbprint) {
        $signTool = Get-Command signtool.exe -ErrorAction Stop
        & $signTool.Source sign /sha1 $SigningThumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /d 'Ключ' PasswordKeyGenerator.exe
        if ($LASTEXITCODE -ne 0) { throw 'Authenticode signing failed.' }
        & $signTool.Source verify /pa PasswordKeyGenerator.exe
        if ($LASTEXITCODE -ne 0) { throw 'Authenticode verification failed.' }
    }
} finally {
    Pop-Location
}


