# Génère dist\SeamlessLauncher.exe : un seul fichier, sans rien à installer sur le PC du joueur.
$ErrorActionPreference = 'Stop'
dotnet publish "$PSScriptRoot\src\SeamlessLauncher" -c Release -r win-x64 --self-contained `
    --artifacts-path "$env:TEMP\SeamlessLauncher-build" -o "$PSScriptRoot\dist" `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:DebugType=none
if ($LASTEXITCODE) { throw 'La génération a échoué.' }
