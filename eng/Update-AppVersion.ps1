[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Patch', 'Minor', 'Major', 'Documentation')]
    [string]$Change,

    [switch]$ApproveMajor
)

$ErrorActionPreference = 'Stop'
if ($Change -eq 'Documentation') { return }
if ($Change -eq 'Major' -and !$ApproveMajor) {
    throw 'A major version increment requires explicit user approval.'
}

$root = Split-Path -Parent $PSScriptRoot
$relativeProject = 'GeoQSO.App/GeoQSO.App.csproj'
$project = Join-Path $root $relativeProject
$previousProject = git -C $root show "HEAD:$relativeProject"
if ($LASTEXITCODE -ne 0) { throw 'Could not read the committed application version.' }

$contents = [IO.File]::ReadAllText($project)
$versionElement = [regex]'(?<=<Version>)(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?=</Version>)'
$committed = $versionElement.Matches(($previousProject -join "`n"))
$current = $versionElement.Matches($contents)
if ($committed.Count -ne 1 -or $current.Count -ne 1) {
    throw 'Expected one MAJOR.MINOR.PATCH version in the application project.'
}
if ($committed[0].Value -ne $current[0].Value) {
    throw 'The application version already differs from HEAD. Review the pending increment before committing.'
}

$version = [Version]$current[0].Value
$next = switch ($Change) {
    'Patch' { '{0}.{1}.{2}' -f $version.Major, $version.Minor, ($version.Build + 1) }
    'Minor' { '{0}.{1}.0' -f $version.Major, ($version.Minor + 1) }
    'Major' { '{0}.0.0' -f ($version.Major + 1) }
}
[IO.File]::WriteAllText($project, $versionElement.Replace($contents, $next, 1))
Write-Output "$version -> $next"
