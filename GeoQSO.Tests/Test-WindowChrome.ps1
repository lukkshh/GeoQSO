# Run on an interactive Windows desktop against a built or published GeoQSO.exe.
param([Parameter(Mandatory)][string]$Executable)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class GeoQsoChromeTest
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    public static int HitTest(IntPtr window, int x, int y)
    {
        return SendMessage(window, 0x84, IntPtr.Zero, (IntPtr)((y << 16) | (x & 0xffff))).ToInt32();
    }
}
'@

function Find-Control($window, $id) {
    $condition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    $window.FindFirst('Descendants', $condition)
}

function Assert-Hit($label, $x, $y, $expected) {
    $actual = [GeoQsoChromeTest]::HitTest($handle, [int]$x, [int]$y)
    if ($actual -ne $expected) {
        throw "$label returned hit code $actual rather than $expected."
    }
}

$previousProfile = $env:GEOQSO_PROFILE_DIRECTORY
$profile = Join-Path ([IO.Path]::GetTempPath()) ("GeoQSO-chrome-" + [guid]::NewGuid())
$app = $null
try {
    New-Item -ItemType Directory -Path $profile | Out-Null
    '{"StationSetupSeen":true,"Map":{"Layer":"Outline"}}' | Set-Content (Join-Path $profile 'preferences.json')
    $env:GEOQSO_PROFILE_DIRECTORY = $profile
    $app = Start-Process -FilePath (Resolve-Path -LiteralPath $Executable).Path -PassThru
    $root = [Windows.Automation.AutomationElement]::RootElement
    $process = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
    $window = $null
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    while (!$window -and !$app.HasExited -and [DateTime]::UtcNow -lt $deadline) {
        foreach ($candidate in $root.FindAll('Children', $process)) {
            if (Find-Control $candidate 'SidebarToggle') { $window = $candidate; break }
        }
        if (!$window) { Start-Sleep -Milliseconds 200 }
    }
    if (!$window) { throw 'GeoQSO main window did not open.' }

    $handle = [IntPtr]$window.Current.NativeWindowHandle
    $bounds = $window.Current.BoundingRectangle
    $button = (Find-Control $window 'TitleBarMaximizeButton').Current.BoundingRectangle
    Assert-Hit 'Caption' ($bounds.Left + $bounds.Width / 2) ($button.Top + $button.Height / 2) 2
    Assert-Hit 'Top resize edge' ($bounds.Left + $bounds.Width / 2) ($bounds.Top + 1) 12
    Assert-Hit 'Bottom-right resize corner' ($bounds.Right - 2) ($bounds.Bottom - 2) 17
    foreach ($id in 'SidebarToggle', 'TitleBarIcon', 'TitleBarMinimizeButton', 'TitleBarMaximizeButton', 'TitleBarCloseButton') {
        $control = Find-Control $window $id
        if (!$control) { throw "Missing title bar control $id." }
        $rect = $control.Current.BoundingRectangle
        Assert-Hit $id ($rect.Left + $rect.Width / 2) ($rect.Top + $rect.Height / 2) 1
    }
    Write-Output 'GeoQSO native caption, resize and client hit tests passed.'
} finally {
    if ($app -and !$app.HasExited) {
        if ($app.CloseMainWindow()) { [void]$app.WaitForExit(5000) }
        if (!$app.HasExited) { Stop-Process -Id $app.Id }
    }
    $env:GEOQSO_PROFILE_DIRECTORY = $previousProfile
}
