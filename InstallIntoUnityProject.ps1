# Copies the Open Road game files into a Unity project created with the
# "3D (Built-In Render Pipeline)" template.
#
# Usage (PowerShell):
#   .\InstallIntoUnityProject.ps1 -ProjectPath "C:\Users\dell\Desktop\Projects\game 1\OpenRoad"
#
param(
    [Parameter(Mandatory = $true)]
    [string]$ProjectPath
)

$source = Join-Path $PSScriptRoot "UnityProjectFiles\Assets"
$target = Join-Path $ProjectPath "Assets"

if (-not (Test-Path (Join-Path $ProjectPath "ProjectSettings"))) {
    Write-Error "'$ProjectPath' does not look like a Unity project (no ProjectSettings folder). Create the project in Unity Hub first."
    exit 1
}

Write-Host "Copying game files from $source to $target ..."
Copy-Item -Path (Join-Path $source "*") -Destination $target -Recurse -Force
Write-Host "Done. Switch to the Unity Editor - it will compile the scripts and run the automatic setup."
