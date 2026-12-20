param([switch]$Test)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc="$fx\csc.exe"
$dest='dist\FPSMonitor'
$expectedHash='809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A'
if(-not (Test-Path -LiteralPath vendor\PresentMon.exe)){
    $url='https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe'
    $download='vendor\PresentMon.exe.download'
    Invoke-WebRequest -Uri $url -OutFile $download -UseBasicParsing
    if((Get-FileHash -LiteralPath $download).Hash -ne $expectedHash){throw "PresentMon download failed SHA-256 verification"}
    Move-Item -LiteralPath $download -Destination vendor\PresentMon.exe
}
if((Get-FileHash vendor\PresentMon.exe).Hash -ne $expectedHash){throw "Invalid PresentMon.exe"}
New-Item -ItemType Directory -Force -Path "$dest\engine","out\checks\engine" | Out-Null
Copy-Item vendor\PresentMon.exe,vendor\LICENSE.txt,vendor\THIRD_PARTY.txt "$dest\engine"
Copy-Item vendor\PresentMon.exe "out\checks\engine"
Add-Type -AssemblyName System.Drawing
$bmp=[System.Drawing.Bitmap]::new(64,64)
$g=[System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode='AntiAlias'
$g.Clear([Drawing.Color]::Transparent)
$g.FillEllipse([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(35,95,202)),0,0,63,63)
$pen=[Drawing.Pen]::new([Drawing.Color]::White,5)
$pen.LineJoin='Round'
$g.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(9,34),[Drawing.Point]::new(19,34),[Drawing.Point]::new(25,16),[Drawing.Point]::new(34,48),[Drawing.Point]::new(42,25),[Drawing.Point]::new(47,34),[Drawing.Point]::new(55,34)))
$icon=[Drawing.Icon]::FromHandle($bmp.GetHicon())
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'out\app.ico'))
$icon.Save($stream)
$stream.Dispose()
$icon.Dispose()
$g.Dispose()
$bmp.Dispose()
$opts=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/win32manifest:app.manifest','/win32icon:out\app.ico','/resource:src\Panel.xaml,Panel.xaml',"/lib:$fx\WPF",'/r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Web.Extensions.dll')
& $csc @opts /target:winexe "/out:$dest\FPSMonitor.exe" src\*.cs
if($LASTEXITCODE){throw 'Compilation failed'}
if($Test){
    & $csc @opts /target:exe /out:out\checks\Check.exe /main:Check src\*.cs tests\Check.cs
    if($LASTEXITCODE){throw 'Test build failed'}
    & .\out\checks\Check.exe
    if($LASTEXITCODE){throw 'Tests failed'}
    & $csc /nologo /out:out\checks\Frames.exe tests\Frames.cs
    if($LASTEXITCODE){throw 'Renderer build failed'}
    & $csc /nologo /codepage:65001 /out:out\checks\Probe.exe src\Capture.cs tests\Probe.cs
    if($LASTEXITCODE){throw 'Probe build failed'}
    & $csc @opts /target:exe /out:out\checks\Integration.exe /main:FPSMonitor.IntegrationTest src\*.cs tests\Integration.cs
    if($LASTEXITCODE){throw 'Integration build failed'}
}
Copy-Item README.md,LICENSE $dest
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip=Join-Path $PSScriptRoot 'dist\FPSMonitor-Portable-x64.zip'
$stream=[IO.File]::Create($zip)
$archive=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
try {
    foreach($file in 'FPSMonitor.exe','README.md','LICENSE','engine\PresentMon.exe','engine\LICENSE.txt','engine\THIRD_PARTY.txt'){
        if(Test-Path "$dest\$file"){
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Resolve-Path "$dest\$file").Path,('FPSMonitor/'+$file.Replace('\','/'))) | Out-Null
        }
    }
}finally{$archive.Dispose();$stream.Dispose()}
Get-Item $zip | Select-Object FullName,Length
