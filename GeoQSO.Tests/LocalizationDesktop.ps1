param([Parameter(Mandatory)][string]$Executable)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$exe = (Resolve-Path $Executable).Path
$root = [Windows.Automation.AutomationElement]::RootElement
$scope = [Windows.Automation.TreeScope]::Descendants
$name = [Windows.Automation.AutomationElement]::NameProperty
$id = [Windows.Automation.AutomationElement]::AutomationIdProperty
$type = [Windows.Automation.AutomationElement]::ControlTypeProperty
$selection = [Windows.Automation.SelectionItemPattern]::Pattern
$expand = [Windows.Automation.ExpandCollapsePattern]::Pattern
$invoke = [Windows.Automation.InvokePattern]::Pattern
$previousProfile = $env:GEOQSO_PROFILE_DIRECTORY
$xamlNamespace = 'http://schemas.microsoft.com/winfx/2006/xaml'

function Await([string]$Description, [scriptblock]$Probe) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.Elapsed.TotalSeconds -lt 20) {
        $result = & $Probe
        if ($result) { return $result }
        Start-Sleep -Milliseconds 150
    }
    throw "Timed out waiting for $Description"
}

function Find($Parent, $Property, $Expected, $ControlType) {
    $condition = [Windows.Automation.PropertyCondition]::new($Property, $Expected)
    if ($ControlType) {
        $condition = [Windows.Automation.AndCondition]::new($condition,
            [Windows.Automation.PropertyCondition]::new($type, $ControlType))
    }
    $Parent.FindFirst($scope, $condition)
}

function Select-Tab($Caption) {
    $item = Await $Caption { Find $window $name $Caption ([Windows.Automation.ControlType]::TabItem) }
    $item.GetCurrentPattern($selection).Select()
}

function Invoke-Control($Parent, $AutomationId) {
    $control = Await $AutomationId { Find $Parent $id $AutomationId }
    $control.GetCurrentPattern($invoke).Invoke()
}

function Get-AppWindows {
    $condition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id)
    $root.FindAll([Windows.Automation.TreeScope]::Children, $condition)
}

$project = Join-Path $PSScriptRoot '../GeoQSO.App'
[xml]$layout = [IO.File]::ReadAllText((Join-Path $project 'MainWindow.xaml'))
$autonyms = @{}
foreach ($item in $layout.SelectNodes("//*[local-name()='ComboBoxItem'][parent::*[@*[local-name()='Name']='LanguageSelector']]")) {
    $autonyms[$item.GetAttribute('Tag')] = $item.GetAttribute('Content')
}
$resources = @{}
foreach ($culture in @('ka-GE', 'en-US', 'ru-RU')) {
    [xml]$dictionary = [IO.File]::ReadAllText((Join-Path $project "Strings.$culture.xaml"))
    $resources[$culture] = @{}
    foreach ($entry in $dictionary.DocumentElement.ChildNodes) {
        if ($entry -is [Xml.XmlElement]) {
            $resources[$culture][$entry.GetAttribute('Key', $xamlNamespace)] = $entry.InnerText
        }
    }
}

try {
    foreach ($theme in @('Dark', 'Light')) {
        $profile = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('GeoQSO-locale-' + [guid]::NewGuid().ToString('N')))
        $env:GEOQSO_PROFILE_DIRECTORY = $profile.FullName
        $preferences = @{
            Language = 'ka-GE'; Theme = $theme; StationSetupSeen = $true
            Map = @{ Layer = 'Outline'; AutoCenter = $false }
            Station = @{ Callsign = '4L1TEST'; Latitude = 41.7; Longitude = 44.8 }
        }
        [IO.File]::WriteAllText((Join-Path $profile.FullName 'preferences.json'), ($preferences | ConvertTo-Json -Depth 4))
        $app = Start-Process -FilePath $exe -PassThru
        try {
            $window = Await 'main window' {
                Get-AppWindows | Where-Object { Find $_ $id SidebarToggle } | Select-Object -First 1
            }
            $culture = 'ka-GE'
            foreach ($target in @('en-US', 'ru-RU', 'ka-GE', 'ru-RU', 'en-US', 'ka-GE')) {
                Select-Tab $resources[$culture].Settings
                $combo = Await 'language selector' { Find $window $id LanguageSelector }
                $combo.GetCurrentPattern($expand).Expand()
                $choice = Await $target { Find $combo $name $autonyms[$target] ([Windows.Automation.ControlType]::ListItem) }
                $choice.GetCurrentPattern($selection).Select()
                Select-Tab $resources[$target].Logbook
                $grid = Await 'logbook grid' { Find $window $id LogbookGrid }
                $null = Await 'localized column headers' {
                    (Find $grid $name $resources[$target].StartUtc ([Windows.Automation.ControlType]::HeaderItem)) -and
                    (Find $grid $name $resources[$target].Callsign ([Windows.Automation.ControlType]::HeaderItem))
                }
                Select-Tab $resources[$target].WorldMap
                $null = Await 'localized live map' {
                    $status = Find $window $id MapStatus
                    $ruler = Find $window $id MeasureDistanceButton
                    $status -and $status.Current.Name -eq $resources[$target].MapReady -and
                    $ruler -and $ruler.Current.HelpText -eq $resources[$target].MapMeasureDistance
                }
                "$theme $culture -> $target passed"
                $culture = $target
            }

            Select-Tab $resources[$culture].Dashboard
            Invoke-Control $window DashboardNewQso
            Invoke-Control $window TitleBarCloseButton
            $modal = Await 'exit confirmation for active draft' {
                Get-AppWindows | Where-Object { Find $_ $id ExitCancelButton } | Select-Object -First 1
            }
            Invoke-Control $modal ExitCancelButton
            $null = Await 'canceled exit' { !(Get-AppWindows | Where-Object { Find $_ $id ExitCancelButton }) }
            Invoke-Control $window TitleBarCloseButton
            $modal = Await 'second exit confirmation' {
                Get-AppWindows | Where-Object { Find $_ $id ExitDiscardButton } | Select-Object -First 1
            }
            Invoke-Control $modal ExitDiscardButton
            if (!$app.WaitForExit(10000)) { throw 'Exit Without Saving did not close the isolated application' }
            "$theme exit confirmation cancel and discard passed"
        } finally {
            if (!$app.HasExited) { Stop-Process -Id $app.Id }
        }
    }
} finally {
    $env:GEOQSO_PROFILE_DIRECTORY = $previousProfile
}
