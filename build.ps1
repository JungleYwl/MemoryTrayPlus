param([switch]$Test)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The 64-bit .NET Framework C# compiler was not found.'
}

$sources = @(
    'MemoryTrayPlus.cs', 'MemoryTray.UI.cs', 'Language.cs', 'Thermal.cs', 'Desktop.cs',
    'Capsule.cs', 'Taskbar.cs', 'Motion.cs', 'Startup.cs', 'TaskControl.cs',
    'DeltaCleanup.cs', 'Games.cs', 'Cleanup.UI.cs', 'GamePicker.cs'
)
$references = @(
    "/r:$framework\WPF\UIAutomationClient.dll"
    "/r:$framework\WPF\UIAutomationTypes.dll"
    "/r:$framework\WPF\WindowsBase.dll"
    '/r:System.Management.dll'
    '/r:System.Web.Extensions.dll'
)

function Invoke-Compilation([string]$Output, [string[]]$Files, [string]$EntryPoint) {
    $options = @('/nologo', '/optimize+', '/codepage:65001', "/out:$Output")
    if ($EntryPoint) {
        $options += '/target:exe', "/main:$EntryPoint"
    } else {
        $options += '/target:winexe'
    }
    if ($Output -eq $app) {
        $options += '/win32icon:assets\MemoryTrayPlus.ico'
    }
    & $compiler @options @references @Files
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed for $Output" }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $output = Join-Path $PSScriptRoot 'artifacts'
    [void][IO.Directory]::CreateDirectory($output)
    $app = Join-Path $output 'MemoryTrayPlus.exe'
    Invoke-Compilation $app $sources
    Write-Host "Built $app"
    if (-not $Test) { return }

    # Keep live previews out of the checkout. The cleanup rules also exclude
    # executables inside a directory named MemoryTrayPlus, including a clone.
    $tempRoot = [IO.Path]::GetTempPath()
    $runName = 'mtplus-tests-' + [guid]::NewGuid().ToString('N')
    $runDir = (New-Item -Path (Join-Path $tempRoot $runName) -ItemType Directory).FullName
    $previousTemp = $env:TEMP
    $previousTmp = $env:TMP
    try {
        $env:TEMP = $env:TMP = $runDir
        $preview = Join-Path $runDir 'MemoryTrayPlus.exe'
        Copy-Item -LiteralPath $app -Destination $preview
        $process = Start-Process -FilePath $preview -ArgumentList '--test' -WindowStyle Hidden -PassThru
        if (-not $process.WaitForExit(60000)) {
            $process.Kill()
            $process.WaitForExit()
            throw 'Preview test timed out.'
        }
        $report = Join-Path $runDir 'mtplus-test.txt'
        if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $runDir 'ranking-150.png'))) {
            if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report -Encoding UTF8 -Tail 5 }
            throw 'Preview test failed or another test instance was running.'
        }
        Write-Host 'OK temperature, widget, taskbar and preview checks'

        $sample = Join-Path $runDir 'SampleApp.exe'
        Invoke-Compilation $sample 'tests\SampleApp.cs'
        Copy-Item -LiteralPath $sample -Destination (Join-Path $runDir 'SecondSample.exe')
        foreach ($suite in 'TaskControl', 'Dismissal') {
            $runner = Join-Path $runDir "${suite}Tests.exe"
            Invoke-Compilation $runner ($sources + "tests\$suite.Tests.cs") "${suite}Tests"
            & $runner
            if ($LASTEXITCODE -ne 0) { throw "$suite tests failed" }
        }
    } finally {
        $env:TEMP = $previousTemp
        $env:TMP = $previousTmp
        if ($runDir -eq [IO.Path]::GetFullPath((Join-Path $tempRoot $runName))) {
            Remove-Item -LiteralPath $runDir -Recurse -Force
        }
    }
} finally {
    Pop-Location
}
