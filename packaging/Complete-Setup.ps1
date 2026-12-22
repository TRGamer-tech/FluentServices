<#
.SYNOPSIS
Completes a Setup MSI the way "vpk pack" leaves it, so that it can take the place of an installed
older version.

.DESCRIPTION
An MSI that replaces a version lets that one uninstall itself first and then installs its own
files. As vpk packs it, three things go wrong with that:

- Windows Installer chooses the files to install while the older version is still there. It leaves
  out a file that the older version has with a higher version number, and then removes the older
  one together with the older version. A library that a release brings along in an older version
  than the last one did would be missing, and the app would not start. REINSTALLMODE=amus makes
  Windows Installer install every file, whatever it finds.
- An app that runs in the notification area uses its files, and files in use make Windows
  Installer want Windows restarted. The helper, src/FluentServices.SetupHelper, asks the app to
  end before Windows Installer looks for such files, and waits until they are free.
- Only a lower version number counts as older. A build that takes the place of another one with
  the same number would be installed next to that one, both in the same folder and each with an
  uninstaller of its own. Here the same number counts as older too.

And the dialog that asks whom to install for preselects "all users". With an installation for one
user present, that would put a second one next to it, so then it preselects "just for you".

What the app keeps for the user needs no such care: it lies outside the folder the app is
installed to, and no uninstaller touches it.

The release workflow runs this on every MSI it packs. Changing an MSI needs Windows. The script
keeps to what Windows PowerShell 5.1 and PowerShell 7 both understand.

.EXAMPLE
dotnet build src/FluentServices.SetupHelper -c Release -o helper
.\packaging\Complete-Setup.ps1 -Setup Releases\FluentServices-win-x64.msi -Helper helper\FluentServices.SetupHelper.exe
#>
[CmdletBinding()]
param(
    # The MSI. It is changed in place.
    [Parameter(Mandatory = $true)]
    [string] $Setup,

    # The built FluentServices.SetupHelper.exe.
    [Parameter(Mandatory = $true)]
    [string] $Helper
)

$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path -LiteralPath $Setup).ProviderPath
$Helper = (Resolve-Path -LiteralPath $Helper).ProviderPath

# Windows PowerShell does not see the members of Windows Installer's objects, so they are called
# by name.
function Invoke-Member($Object, [string] $Name, [System.Reflection.BindingFlags] $Kind, [object[]] $Arguments) {
    $Object.GetType().InvokeMember($Name, $Kind, $null, $Object, $Arguments)
}

# Runs one statement. A "?" in it stands for the next of the values: a text, a number, or a file
# whose content goes into the database. Returns the first column of the first row, if there is one.
function Invoke-Sql([string] $Sql, [object[]] $Values = @()) {
    $view = Invoke-Member $database 'OpenView' 'InvokeMethod' @($Sql)
    $record = Invoke-Member $windowsInstaller 'CreateRecord' 'InvokeMethod' @($Values.Count)
    for ($i = 1; $i -le $Values.Count; $i++) {
        $value = $Values[$i - 1]
        if ($value -is [System.IO.FileInfo]) { Invoke-Member $record 'SetStream' 'InvokeMethod' @($i, $value.FullName) | Out-Null }
        elseif ($value -is [int]) { Invoke-Member $record 'IntegerData' 'SetProperty' @($i, $value) | Out-Null }
        else { Invoke-Member $record 'StringData' 'SetProperty' @($i, $value) | Out-Null }
    }
    Invoke-Member $view 'Execute' 'InvokeMethod' @($record) | Out-Null
    if ($Sql -like 'SELECT *') {
        $row = Invoke-Member $view 'Fetch' 'InvokeMethod' $null
        if ($row) { Invoke-Member $row 'StringData' 'GetProperty' @(1) }
    }
    Invoke-Member $view 'Close' 'InvokeMethod' $null | Out-Null
}

function Get-Sequence([string] $Table, [string] $Action) {
    $number = Invoke-Sql "SELECT ``Sequence`` FROM ``$Table`` WHERE ``Action`` = '$Action'"
    if (-not $number) { throw "$Setup has no $Action in $Table, so vpk packs it differently now." }
    [int] $number
}

function Add-Action([string] $Name, [int] $Type, [string] $Source, [string] $Target) {
    Invoke-Sql 'INSERT INTO `CustomAction` (`Action`, `Type`, `Source`, `Target`) VALUES (?, ?, ?, ?)' @($Name, $Type, $Source, $Target)
}

function Add-ToSequence([string] $Table, [string] $Action, [string] $Condition, [int] $Number) {
    Invoke-Sql "INSERT INTO ``$Table`` (``Action``, ``Condition``, ``Sequence``) VALUES (?, ?, ?)" @($Action, $Condition, $Number)
}

$windowsInstaller = New-Object -ComObject WindowsInstaller.Installer
$readAndChange = 1
$database = Invoke-Member $windowsInstaller 'OpenDatabase' 'InvokeMethod' @($Setup, $readAndChange)

# The version that is searched for ends below this one. The columns are the key of the table and
# cannot be changed, so the row makes way for one that ends with this version.
$olderVersionFound = 'WIX_UPGRADE_DETECTED'
$row = "``Upgrade`` WHERE ``ActionProperty`` = '$olderVersionFound'"
$upgradeCode = Invoke-Sql "SELECT ``UpgradeCode`` FROM $row"
$thisVersion = Invoke-Sql "SELECT ``VersionMax`` FROM $row"
$language = Invoke-Sql "SELECT ``Language`` FROM $row"
if (-not $upgradeCode -or -not $thisVersion) { throw "$Setup looks for older versions in another way than this script knows." }
$migrateFeatures = 1     # msidbUpgradeAttributesMigrateFeatures, which the row had
$includeMaximum = 512    # msidbUpgradeAttributesVersionMaxInclusive
Invoke-Sql "DELETE FROM $row"
Invoke-Sql 'INSERT INTO `Upgrade` (`UpgradeCode`, `VersionMax`, `Language`, `Attributes`, `ActionProperty`) VALUES (?, ?, ?, ?, ?)' @(
    $upgradeCode, $thisVersion, $language, ($migrateFeatures + $includeMaximum), $olderVersionFound)

# Every file is installed, whatever is there; registry values and shortcuts as by default.
Invoke-Sql 'INSERT INTO `Property` (`Property`, `Value`) VALUES (?, ?)' @('REINSTALLMODE', 'amus')

# The helper runs as the user who installs, whose app it is. It ends the app before InstallValidate,
# which looks for programs that use the files.
$validate = Get-Sequence 'InstallExecuteSequence' 'InstallValidate'
$remove = Get-Sequence 'InstallExecuteSequence' 'RemoveExistingProducts'
$initialize = Get-Sequence 'InstallExecuteSequence' 'InstallInitialize'
if (-not ($validate -lt $remove -and $remove -lt $initialize)) {
    throw "$Setup removes the older version at another point ($validate, $remove, $initialize) than this script knows."
}

$helperName = 'SetupHelper'
$runProgram = 2          # msidbCustomActionTypeExe, stored in the MSI: a failure ends the installation
$carryOnAnyway = 64      # msidbCustomActionTypeContinue: a failure does not

Invoke-Sql 'INSERT INTO `Binary` (`Name`, `Data`) VALUES (?, ?)' @($helperName, (Get-Item -LiteralPath $Helper))
Add-Action 'EndRunningApp' ($runProgram + $carryOnAnyway) $helperName 'end FluentServices'
Add-ToSequence 'InstallExecuteSequence' 'EndRunningApp' $olderVersionFound ($validate - 1)

# Before the dialogs open, Windows Installer looks for older versions of this user alone.
$setProperty = 51        # msidbCustomActionTypeTextData + msidbCustomActionTypeProperty
$find = Get-Sequence 'InstallUISequence' 'FindRelatedProducts'
Add-Action 'PreselectJustForYou' $setProperty 'WixAppFolder' 'WixPerUserFolder'
Add-ToSequence 'InstallUISequence' 'PreselectJustForYou' $olderVersionFound ($find + 1)

Invoke-Member $database 'Commit' 'InvokeMethod' $null | Out-Null

# The database keeps the file open for as long as it lives.
[System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) | Out-Null
[System.Runtime.InteropServices.Marshal]::FinalReleaseComObject($windowsInstaller) | Out-Null
[GC]::Collect()
[GC]::WaitForPendingFinalizers()

"$(Split-Path $Setup -Leaf) installs every file, ends a running app first and replaces a build with the same number."
