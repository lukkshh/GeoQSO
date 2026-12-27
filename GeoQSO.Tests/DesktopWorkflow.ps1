param(
    [Parameter(Mandatory)][string]$Executable,
    [string[]]$Cultures = @('ka-GE', 'en-US', 'ru-RU')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$executablePath = (Resolve-Path -LiteralPath $Executable).Path
$name = [Windows.Automation.AutomationElement]::NameProperty
$id = [Windows.Automation.AutomationElement]::AutomationIdProperty
$type = [Windows.Automation.AutomationElement]::ControlTypeProperty
$descendants = [Windows.Automation.TreeScope]::Descendants
$value = [Windows.Automation.ValuePattern]::Pattern
$invoke = [Windows.Automation.InvokePattern]::Pattern
$selection = [Windows.Automation.SelectionItemPattern]::Pattern
$root = [Windows.Automation.AutomationElement]::RootElement
$previousProfile = $env:GEOQSO_PROFILE_DIRECTORY

function Await-Value([scriptblock]$Probe, [string]$Description) {
    for ($attempt = 0; $attempt -lt 50; $attempt++) {
        $result = & $Probe
        if ($result) { return $result }
        Start-Sleep -Milliseconds 200
    }
    throw "Timed out waiting for $Description"
}

function Find-Element($Parent, $Property, $Expected, $Control) {
    $condition = [Windows.Automation.PropertyCondition]::new($Property, $Expected)
    if ($Control) {
        $condition = [Windows.Automation.AndCondition]::new($condition,
            [Windows.Automation.PropertyCondition]::new($type, $Control))
    }
    $Parent.FindFirst($descendants, $condition)
}

function Field($Name) {
    Await-Value { Find-Element $window $id $Name } $Name
}

function Set-Field($Name, $Text) {
    (Field $Name).GetCurrentPattern($value).SetValue($Text)
}

function Read-Field($Name) {
    (Field $Name).GetCurrentPattern($value).Current.Value
}

function Click-Field($Name) {
    $button = Await-Value {
        $element = Find-Element $window $id $Name
        if ($element -and $element.Current.IsEnabled) { $element }
    } "$Name enabled"
    $button.GetCurrentPattern($invoke).Invoke()
}

function Select-Tab($Key) {
    $tab = Await-Value { Find-Element $window $name $words[$Key] ([Windows.Automation.ControlType]::TabItem) } $Key
    $tab.GetCurrentPattern($selection).Select()
}

function Wait-Status($Key) {
    try {
        $null = Await-Value { Find-Element $window $name $words[$Key] } "status $Key"
    } catch {
        $status = Find-Element $window $id 'OperationStatus'
        Write-Host "Expected status $Key, saw '$($status.Current.Name)'"
        foreach ($fieldName in @('FieldCallsign', 'FieldFrequency', 'FieldStartUtc', 'FieldEndUtc', 'FieldMode')) {
            $fieldItem = Find-Element $window $id $fieldName
            if ($fieldItem) {
                $valuePattern = $null
                if ($fieldItem.TryGetCurrentPattern($value, [ref]$valuePattern)) {
                    Write-Host "$fieldName = $($valuePattern.Current.Value)"
                }
            }
        }
        throw
    }
}

function Wait-Contact($Call) {
    Await-Value {
        $grid = Find-Element $window $id 'LogbookGrid'
        if ($grid) {
            $row = Find-Element $grid $name $Call
            while ($row -and $row.Current.ControlType -ne [Windows.Automation.ControlType]::DataItem) {
                $row = [Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($row)
            }
            $row
        }
    } "row $Call"
}

function Wait-Window($Process) {
    Await-Value {
        $Process.Refresh()
        if ($Process.HasExited) { throw "GeoQSO exited with $($Process.ExitCode)" }
        $condition = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::ProcessIdProperty, $Process.Id)
        foreach ($candidate in $root.FindAll([Windows.Automation.TreeScope]::Children, $condition)) {
            if (Find-Element $candidate $id 'SidebarToggle') { $candidate }
        }
    } 'GeoQSO window'
}

try {
    foreach ($culture in $Cultures) {
        [xml]$resource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "../GeoQSO.App/Strings.$culture.xaml"))
        $words = @{}
        foreach ($entry in $resource.DocumentElement.ChildNodes) {
            if ($entry -is [Xml.XmlElement]) {
                $words[$entry.GetAttribute('Key','http://schemas.microsoft.com/winfx/2006/xaml')] = $entry.InnerText
            }
        }
        $path = Join-Path $env:TEMP ('GeoQSO-desktop-' + [Guid]::NewGuid().ToString('N'))
        $null = New-Item -ItemType Directory $path
        $env:GEOQSO_PROFILE_DIRECTORY = $path
        $testCall = if ($culture -eq 'ka-GE') { 'K1TEST' } else { 'Q0TEST' }
        $profile = '{"Language":"' + $culture + '","StationSetupSeen":true,"Map":{"Layer":"Outline"}}'
        [IO.File]::WriteAllText((Join-Path $path 'preferences.json'), $profile)
        $process = Start-Process -FilePath $executablePath -PassThru
        try {
            $window = Wait-Window $process
            if ($culture -eq 'ka-GE') {
                Select-Tab 'Settings'
                Set-Field 'StationCallsign' '4L1OWN'
                Set-Field 'StationGrid' 'LN21'
                Click-Field 'SaveSettings'
                Wait-Status 'PreferencesSaved'
                Select-Tab 'Dashboard'
            }
            try {
                $new = Await-Value { Find-Element $window $name $words.NewQso ([Windows.Automation.ControlType]::Button) } 'new contact'
            } catch {
                $window.FindAll($descendants, [Windows.Automation.Condition]::TrueCondition) |
                    ForEach-Object { "$($_.Current.ControlType.ProgrammaticName) $($_.Current.Name) $($_.Current.AutomationId)" } |
                    Select-Object -First 45 | Write-Host
                throw
            }
            $new.GetCurrentPattern($invoke).Invoke()
            $initialStart = Read-Field 'FieldStartUtc'
            $initialEnd = Read-Field 'FieldEndUtc'
            Set-Field 'FieldCallsign' $testCall
            if ($culture -eq 'ka-GE') {
                $null = Await-Value { (Read-Field 'FieldCountry') -eq 'United States' } 'United States offline lookup'
                $null = Await-Value { (Field 'PathDistanceValue').Current.Name -ne $words.Unavailable } 'station-to-contact distance'
            } else {
                $null = Await-Value { Find-Element $window $name $words.CountryUnknown } 'unknown country message'
            }
            Set-Field 'FieldFrequency' '14,074'
            $modeBox = Field 'FieldMode'
            $mode = Find-Element $modeBox $id 'PART_EditableTextBox'
            if ($mode) { $mode.GetCurrentPattern($value).SetValue('FT8') }
            else { $modeBox.GetCurrentPattern($value).SetValue('FT8') }
            $null = Await-Value { $initialEnd -ne (Read-Field 'FieldEndUtc') } 'advancing UTC end preview'
            if (!$initialStart -or $initialStart -ne (Read-Field 'FieldStartUtc')) {
                throw "$culture automatic start changed from '$initialStart' to '$(Read-Field FieldStartUtc)'"
            }
            Set-Field 'FieldFrequency' 'invalid'
            Click-Field 'SaveContact'
            Wait-Status 'Fix'
            $null = Await-Value { Find-Element $window $name $words.FrequencyInvalid } 'inline frequency error'
            Set-Field 'FieldFrequency' '14.074'
            Click-Field 'SaveContact'
            Wait-Status 'Saved'
            if ((Field 'SaveContact').Current.IsEnabled) { throw 'Saved QSO still allows repeated saves' }
            Select-Tab 'Logbook'
            Set-Field 'LogSearch' $testCall
            $row = Wait-Contact $testCall
            $row.GetCurrentPattern($selection).Select()
            Click-Field 'EditContact'
            Set-Field 'FieldComments' 'isolated desktop edit'
            Click-Field 'SaveContact'
            Wait-Status 'Saved'
            Start-Sleep -Milliseconds 800
            $close = Find-Element $window $id 'TitleBarCloseButton' ([Windows.Automation.ControlType]::Button)
            if ($close -and $close.Current.IsEnabled) { $close.GetCurrentPattern($invoke).Invoke() }
            else { $null = $process.CloseMainWindow() }
            if (!$process.WaitForExit(5000)) { throw 'GeoQSO did not close after saving' }
            $process = Start-Process -FilePath $executablePath -PassThru
            $window = Wait-Window $process
            if ($culture -eq 'ka-GE') {
                Select-Tab 'Settings'
                if ((Read-Field 'StationCallsign') -ne '4L1OWN' -or (Read-Field 'StationGrid') -ne 'LN21') {
                    throw 'Station profile did not survive restart'
                }
            }
            Select-Tab 'Logbook'
            Set-Field 'LogSearch' $testCall
            $row = Wait-Contact $testCall
            $row.GetCurrentPattern($selection).Select()
            Click-Field 'EditContact'
            if ((Read-Field 'FieldComments') -ne 'isolated desktop edit') { throw 'Edited comment did not survive restart' }
            if ((Read-Field 'FieldStartUtc') -ne $initialStart) { throw 'Historical start changed' }
            Select-Tab 'Logbook'
            $row = Wait-Contact $testCall
            if (!(Field 'DeleteContact').Current.IsEnabled) { $row.GetCurrentPattern($selection).Select() }
            Click-Field 'DeleteContact'
            $confirm = Await-Value {
                $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
                foreach ($popup in $root.FindAll([Windows.Automation.TreeScope]::Children, $condition)) {
                    Find-Element $popup $name $words.DialogDeleteAction ([Windows.Automation.ControlType]::Button)
                }
            } 'delete confirmation'
            $confirm.GetCurrentPattern($invoke).Invoke()
            Wait-Status 'Deleted'
            $null = Await-Value { !(Find-Element $window $name $testCall) } 'contact removal'
            "$culture desktop workflow passed. Profile $path"
        }
        finally {
            if (!$process.HasExited) {
                $null = $process.CloseMainWindow()
                if (!$process.WaitForExit(3000)) { Stop-Process -Id $process.Id -Force }
            }
        }
    }
}
finally { $env:GEOQSO_PROFILE_DIRECTORY = $previousProfile }
