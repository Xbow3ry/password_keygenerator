param([string]$SigningThumbprint)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    cargo build --locked --release --target x86_64-pc-windows-gnu
    if ($LASTEXITCODE -ne 0) { throw 'Rust build failed.' }

    npm --prefix ui ci --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'Frontend dependency installation failed.' }
    npm --prefix ui run build
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }

    $version = '1.0.3595.46'
    $sdk = Join-Path $PSScriptRoot "target\webview2-$version"
    if (!(Test-Path "$sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll")) {
        $archive = "$sdk.zip"
        $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
        Invoke-WebRequest -Uri $url -OutFile $archive
        Expand-Archive -LiteralPath $archive -DestinationPath $sdk -Force
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $references = @(
        "/r:$framework\WPF\PresentationFramework.dll"
        "/r:$framework\WPF\PresentationCore.dll"
        "/r:$framework\WPF\WindowsBase.dll"
        "/r:$framework\System.Xaml.dll"
        "/r:$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll"
        "/r:$sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll"
        '/r:System.Security.dll'
        '/r:System.Web.Extensions.dll'
    )
    $resources = @(
        '/resource:target\x86_64-pc-windows-gnu\release\password_generator.exe,generator.exe'
        '/resource:ui\index.html,index.html'
        '/resource:ui\dist\app.js,app.js'
        '/resource:ui\dist\theme.css,theme.css'
        '/resource:ui\vendor\liquid-glass\LICENSE,LiquidGlass.LICENSE'
        "/resource:$sdk\lib\net462\Microsoft.Web.WebView2.Core.dll,Microsoft.Web.WebView2.Core.dll"
        "/resource:$sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll,Microsoft.Web.WebView2.Wpf.dll"
        "/resource:$sdk\runtimes\win-x64\native\WebView2Loader.dll,WebView2Loader.dll"
    )
    & "$framework\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:PasswordKeyGenerator.exe @resources @references .\src\App.cs .\src\Vault.cs .\src\WindowsHello.cs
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
