param(
 [Parameter(Mandatory)][string]$Executable,
 [string[]]$Cultures=@('ka-GE','en-US','ru-RU'),
 [switch]$Bulk,
 [switch]$StreetPreview
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes,System.Drawing,System.Windows.Forms
Add-Type 'using System; using System.Runtime.InteropServices; public static class GeoMapTestNative { [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint data, UIntPtr extra); }'
$exe=(Resolve-Path $Executable).Path
$id=[Windows.Automation.AutomationElement]::AutomationIdProperty
$name=[Windows.Automation.AutomationElement]::NameProperty
$type=[Windows.Automation.AutomationElement]::ControlTypeProperty
$scope=[Windows.Automation.TreeScope]::Descendants
$root=[Windows.Automation.AutomationElement]::RootElement
$invoke=[Windows.Automation.InvokePattern]::Pattern
$value=[Windows.Automation.ValuePattern]::Pattern
$select=[Windows.Automation.SelectionItemPattern]::Pattern
$expand=[Windows.Automation.ExpandCollapsePattern]::Pattern
$originalProfile=$env:GEOQSO_PROFILE_DIRECTORY
$shots=Join-Path (Get-Location) 'artifacts/phase4-map'
New-Item -ItemType Directory $shots -Force | Out-Null

function Wait-For([scriptblock]$probe,[string]$description,[int]$seconds=20) {
 $clock=[Diagnostics.Stopwatch]::StartNew()
 while($clock.Elapsed.TotalSeconds -lt $seconds){
  $result=&$probe
  if($result){return $result}
  Start-Sleep -Milliseconds 160
 }
 throw "Timed out: $description"
}
function Find($parent,$property,$expected,$control) {
 $condition=[Windows.Automation.PropertyCondition]::new($property,$expected)
 if($control){$condition=[Windows.Automation.AndCondition]::new($condition,[Windows.Automation.PropertyCondition]::new($type,$control))}
 $parent.FindFirst($scope,$condition)
}
function Field($key) { Wait-For {Find $window $id $key} $key }
function Click($key) {
 $button=Wait-For { $item=Find $window $id $key; if($item -and $item.Current.IsEnabled){$item} } "$key enabled"
 $button.GetCurrentPattern($invoke).Invoke()
}
function Set-Text($key,$content) { (Field $key).GetCurrentPattern($value).SetValue($content) }
function Get-Text($key) { (Field $key).GetCurrentPattern($value).Current.Value }
function Tab($key) {
 $item=Wait-For {Find $window $name $words[$key] ([Windows.Automation.ControlType]::TabItem)} $key
 $item.GetCurrentPattern($select).Select()
}
function Open-App {
 $script:app=Start-Process -FilePath $exe -PassThru
 $handle=Wait-For {
  $app.Refresh()
  if($app.HasExited){throw "Application exited with $($app.ExitCode)"}
  $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$app.Id)
  foreach($candidate in $root.FindAll([Windows.Automation.TreeScope]::Children,$condition)){
   if(Find $candidate $id 'SidebarToggle'){[IntPtr]$candidate.Current.NativeWindowHandle}
  }
 } 'GeoQSO window'
 $script:window=[Windows.Automation.AutomationElement]::FromHandle($handle)
}
function Close-App {
 if(!$app -or $app.HasExited){return}
 Click 'TitleBarCloseButton'
 if(!$app.WaitForExit(7000)){ Stop-Process -Id $app.Id -Force; $app.WaitForExit(); throw 'Test app did not close normally' }
}
function New-Profile($culture) {
 [xml]$resource=[IO.File]::ReadAllText((Join-Path $PSScriptRoot "../GeoQSO.App/Strings.$culture.xaml"))
 $script:words=@{}
 foreach($entry in $resource.DocumentElement.ChildNodes){
  if($entry -is [Xml.XmlElement]){
   $words[$entry.GetAttribute('Key','http://schemas.microsoft.com/winfx/2006/xaml')]=$entry.InnerText
  }
 }
 $script:profile=Join-Path $env:TEMP ('GeoQSO-phase4-'+[guid]::NewGuid().ToString('N'))
 New-Item -ItemType Directory -Path $profile | Out-Null
 $env:GEOQSO_PROFILE_DIRECTORY=$profile
 $settings=@{ Language=$culture; Theme='Dark'; StationSetupSeen=$true; Map=@{Layer='Outline'; AutoCenter=$true} }
 [IO.File]::WriteAllText((Join-Path $profile 'preferences.json'),($settings | ConvertTo-Json -Compress))
}
function Wait-Status($key) {
 $null=Wait-For {Find $window $name $words[$key]} $key
}
function Wait-Map($key) {
 $null=Wait-For {(Field 'MapStatus').Current.Name -eq $words[$key]} $key
}
function Wait-Features([string[]]$required) {
 $null=Wait-For {
  $features=(Field 'MapStatus').Current.HelpText
  $valid=$true
  foreach($key in $required){if(!$features.Contains([string]$words[$key])){$valid=$false}}
  $valid
 } ($required -join ', ')
}
function Wait-Count([int]$expected,[int]$limit=20) {
 $null=Wait-For {
  $label=(Field 'MappedCount').Current.Name
  $digits=[regex]::Replace($label,'[^0-9]','')
  $digits -and [int]$digits -eq $expected
 } "mapped count $expected" $limit
}
function Shot($label) {
 Start-Sleep -Milliseconds 600
 $app.Refresh()
 $rect=$window.Current.BoundingRectangle
 $bitmap=[Drawing.Bitmap]::new([int]$rect.Width,[int]$rect.Height)
 try {
  $graphics=[Drawing.Graphics]::FromImage($bitmap)
  $dc=$graphics.GetHdc()
  try {$success=[GeoMapTestNative]::PrintWindow(([IntPtr]$window.Current.NativeWindowHandle),$dc,2)}
  finally {$graphics.ReleaseHdc($dc);$graphics.Dispose()}
  if(!$success){throw "Window capture failed: $label"}
  $bitmap.Save((Join-Path $shots "$label.png"),[Drawing.Imaging.ImageFormat]::Png)
 } finally {$bitmap.Dispose()}
}
function Choose-Layer($key) {
 Select-Option 'MapLayerPicker' $key
 $null=Wait-For {(Get-Content (Join-Path $profile 'preferences.json') -Raw | ConvertFrom-Json).Map.Layer -eq 'Outline'} $key
}
function Select-Option($automationId,$key) {
 $selector=Field $automationId
 $selector.GetCurrentPattern($expand).Expand()
 $option=Wait-For {Find $selector $name $words[$key] ([Windows.Automation.ControlType]::ListItem)} $key
 $option.GetCurrentPattern($select).Select()
}
function Set-Theme($theme, $returnTab) {
 Tab 'Settings'
 Select-Option 'ThemeSelector' $theme
 $null=Wait-For {(Get-Content (Join-Path $profile 'preferences.json') -Raw | ConvertFrom-Json).Theme -eq $theme} "$theme preference"
 Tab $returnTab
}
function Choose-MapPoint {
 $app.Refresh()
 $null=[GeoMapTestNative]::SetForegroundWindow(([IntPtr]$window.Current.NativeWindowHandle))
 $null=Wait-For {[GeoMapTestNative]::GetForegroundWindow() -eq ([IntPtr]$window.Current.NativeWindowHandle)} 'foreground test window'
 $rect=$window.Current.BoundingRectangle
 $null=[GeoMapTestNative]::SetCursorPos([int]($rect.Left+$rect.Width*.66),[int]($rect.Top+$rect.Height*.66))
 [GeoMapTestNative]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
 [GeoMapTestNative]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
}
function Select-Qso($call) {
 $grid=Field 'DashboardGrid'
 $row=Wait-For {Find $grid $name $call} $call
 while($row -and $row.Current.ControlType -ne [Windows.Automation.ControlType]::DataItem){
  $row=[Windows.Automation.TreeWalker]::ControlViewWalker.GetParent($row)
 }
 if(!$row){throw "Missing row for $call"}
 $row.GetCurrentPattern($select).Select()
}

try {
 if($StreetPreview){
  New-Profile 'en-US'
  $settings=Get-Content (Join-Path $profile 'preferences.json') -Raw | ConvertFrom-Json
  $settings.Map=[pscustomobject]@{Layer='Auto';AutoCenter=$false;Center=@{Latitude=41.715;Longitude=44.805};Zoom=14}
  $settings | Add-Member -NotePropertyName Station -NotePropertyValue @{Callsign='4L1PREVIEW';Latitude=41.715;Longitude=44.805}
  [IO.File]::WriteAllText((Join-Path $profile 'preferences.json'),($settings | ConvertTo-Json -Depth 6 -Compress))
  Open-App
  Wait-Features @('MyStation','Dark')
  Start-Sleep -Seconds 5
  Shot 'dark-streets'
  Write-Host "Street layer in dark mode: $((Field 'MapStatus').Current.Name)"
  Set-Theme 'Light' 'Dashboard'
  Wait-Features @('MyStation','Light')
  $null=Wait-For {(Get-Content (Join-Path $profile 'preferences.json') -Raw | ConvertFrom-Json).Theme -eq 'Light'} 'saved Light theme'
  Close-App
  Open-App
  Wait-Features @('MyStation','Light')
  Start-Sleep -Seconds 4
  Shot 'light-streets'
  Write-Host "Street layer in light mode: $((Field 'MapStatus').Current.Name)"
  Close-App
  return
 }
 foreach($culture in $Cultures){
  New-Profile $culture
  Open-App
  Wait-Map 'MapStationMissing'
  Tab 'Settings'
  Set-Text 'StationCallsign' '4L1OWNER'
  Set-Text 'StationOperatorName' 'Test operator'
  Click 'SaveSettings'
  Wait-Status 'PreferencesSaved'
  Click 'OpenStationPicker'
  $null=Field 'MapPickLatitude'
  Start-Sleep -Milliseconds 500
  Choose-MapPoint
  $null=Wait-For {Get-Text 'MapPickLatitude'} 'clicked map coordinates'
  Click 'MapCancelPoint'
  if(Get-Text 'StationLatitude'){throw 'Cancel persisted a preview'}
  Click 'OpenStationPicker'
  Set-Text 'MapPickLatitude' '41.715'
  Set-Text 'MapPickLongitude' '44.827'
  Click 'MapPreviewPoint'
  $null=Wait-For { (Get-Text 'MapPickGrid').Length -eq 6 } 'calculated Maidenhead locator'
  Click 'MapConfirmPoint'
  Wait-Status 'PreferencesSaved'
  Tab 'Dashboard'
  Click 'DashboardNewQso'
  Set-Text 'FieldCallsign' 'K1MAP'
  Set-Text 'FieldFrequency' '14.074'
  $null=Wait-For {(Get-Text 'FieldCountry') -eq 'United States'} 'CTY country'
  Wait-Features @('MyStation','MapCurrent','MapPaths')
  $start=Get-Text 'FieldStartUtc'
  $end=Get-Text 'FieldEndUtc'
  if($culture -eq 'ka-GE'){Shot 'dark-dashboard'}
  Set-Theme 'Light' 'Dashboard'
  $null=Wait-For {(Get-Text 'FieldEndUtc') -ne $end} 'timer advancing after theme switch'
  if((Get-Text 'FieldStartUtc') -ne $start -or (Get-Text 'FieldCallsign') -ne 'K1MAP'){throw 'Theme reset the draft'}
  Wait-Features @('MyStation','MapCurrent','MapPaths','Light')
  if($culture -eq 'ka-GE'){Shot 'light-dashboard'}
  Click 'SaveContact'
  Wait-Status 'Saved'
  Set-Text 'DashboardSearch' 'K1MAP'
  Wait-Status 'SearchResults'
  Select-Qso 'K1MAP'
  $null=Wait-For {(Field 'DashboardEdit').Current.IsEnabled} 'dashboard row selection'
  Write-Host "Selected Dashboard row in $culture"
  Wait-Features @('MyStation','MapSelected','MapPaths')
  Wait-Count 1
  Tab 'WorldMap'
  Write-Host "Opened World Map in $culture"
  Wait-Features @('MyStation','MapSelected','MapPaths')
  if($culture -eq 'ka-GE'){Shot 'light-world-map'}
  Set-Theme 'Dark' 'WorldMap'
  Wait-Features @('MyStation','MapSelected','MapPaths','Dark')
  if($culture -eq 'ka-GE'){Shot 'dark-world-map'}
  if($culture -eq 'en-US'){
   Tab 'Settings'
   Set-Text 'TileTemplate' 'https://geoqso-test.invalid/{z}/{x}/{y}.png'
   Set-Text 'TileCredit' 'Test tiles unavailable'
   $saveProvider=Wait-For {Find $window $name $words.MapSaveProvider ([Windows.Automation.ControlType]::Button)} 'save custom provider'
   $saveProvider.GetCurrentPattern($invoke).Invoke()
   Tab 'WorldMap'
   Wait-Map 'MapTilesUnavailable'
   Wait-Features @('MyStation','MapSelected','MapPaths')
   Choose-Layer 'MapOutline'
  }
  Tab 'WorldMap'
  Close-App
  Open-App
  Wait-Map 'MapReady'
  $stored=Get-Content (Join-Path $profile 'preferences.json') -Raw | ConvertFrom-Json
  if($stored.Theme -ne 'Dark' -or $stored.Map.Layer -ne 'Outline' -or $stored.Station.Latitude -ne 41.715){
    throw 'Preferences or station location did not persist'
  }
  Set-Text 'DashboardSearch' 'K1MAP'
  Wait-Count 1
  Close-App
  "$culture map workflow passed."
 }
 if($Bulk){
  foreach($size in @(1000,10000,50000)){
   New-Profile 'en-US'
   $seed='import sqlite3,sys,pathlib; c=sqlite3.connect(sys.argv[1]); source=pathlib.Path("GeoQSO.Infrastructure/InitialLog.cs").read_text(encoding="utf-8"); c.executescript(source.split(chr(34)*3)[1]); c.execute("CREATE TABLE __EFMigrationsHistory (MigrationId TEXT PRIMARY KEY, ProductVersion TEXT NOT NULL)"); c.execute("INSERT INTO __EFMigrationsHistory VALUES (?,?)",("20261226000100_InitialLog","10.0.16")); c.executemany("INSERT INTO Contacts (Callsign,StartUtc,Country,Comments,OperatorName,Frequency,Band,Mode,RstSent,RstReceived,Grid,Qth,QslSent,QslReceived,CreatedAt,UpdatedAt,Latitude,Longitude) VALUES (?,datetime(),char(65),char(65),char(65),14.074,char(50,48,109),char(70,84,56),char(53,57),char(53,57),char(76,78,50,49),char(65),0,0,datetime(),datetime(),?,?)", ((f"K1PERF{i}",(i%14000)/100-70,(i%35000)/100-175) for i in range(int(sys.argv[2])))); c.commit()'
   $seed | python - (Join-Path $profile 'logbook.db') $size
   if($LASTEXITCODE -ne 0){throw 'Synthetic log seed failed'}
   $clock=[Diagnostics.Stopwatch]::StartNew()
   Open-App
   Wait-Count $size 120
   $clock.Stop()
   "Desktop map $size markers: $([Math]::Round($clock.Elapsed.TotalSeconds,2)) seconds from launch."
   Close-App
  }
 }
}
finally {
 if($app -and !$app.HasExited){
  $null=$app.CloseMainWindow()
  if(!$app.WaitForExit(2500)){ Stop-Process -Id $app.Id -Force }
 }
 $env:GEOQSO_PROFILE_DIRECTORY=$originalProfile
}
