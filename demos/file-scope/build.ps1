param([switch]$Test)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $csc)) { throw 'Компилятор .NET Framework не найден.' }
$outDir = Join-Path $PSScriptRoot 'build'
[void][System.IO.Directory]::CreateDirectory($outDir)
$source = Join-Path $PSScriptRoot 'FileScope.cs'
$file = Join-Path $outDir 'FileScope.exe'
& $csc /nologo /codepage:65001 /optimize+ /debug- /target:winexe /platform:anycpu /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$file" $source
if ($LASTEXITCODE -ne 0) { throw 'Ошибка сборки.' }
if ($Test) {
    $qa = Join-Path $outDir ('test-' + [Guid]::NewGuid().ToString('N'))
    [void][System.IO.Directory]::CreateDirectory($qa)
    $proc = Start-Process -FilePath $file -ArgumentList @('--self-test', ('"' + $qa + '"')) -PassThru -Wait -WindowStyle Hidden
    if ($proc.ExitCode -ne 0) { throw "Тест завершился с кодом $($proc.ExitCode)." }
    Write-Output 'Тесты пройдены.'
}
Get-Item -LiteralPath $file
