$ErrorActionPreference = 'Stop'

# Project root: parent directory of the Zip folder
$source = Split-Path -Parent $PSScriptRoot

# ZIP destination
$destination = Join-Path $source "Corfu Cruises.zip"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

try {
    if (Test-Path $destination) {
        Remove-Item $destination -Force
    }

    $zip = [System.IO.Compression.ZipFile]::Open(
        $destination,
        [System.IO.Compression.ZipArchiveMode]::Create
    )

    try {
        Get-ChildItem -LiteralPath $source -Recurse -File |
            Where-Object {
                $_.FullName -ne $destination -and

                # Excluded build and temporary directories
                $_.FullName -notmatch '(?i)[\\/](bin|obj|frontEnd|logs)[\\/]' -and

                # Excluded personal and confidential documents
                $_.FullName -notmatch '(?i)[\\/](Uploaded Cashiers|Uploaded Expenses|Uploaded Lease Agreements|Uploaded Documents)[\\/]' -and

                # Excluded configuration files
                $_.Name -notlike 'appsettings*.json'
            } |
            ForEach-Object {
                $relativePath = $_.FullName.Substring(
                    $source.TrimEnd('\').Length + 1
                ).Replace('\', '/')

                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $zip,
                    $_.FullName,
                    $relativePath
                ) | Out-Null
            }
    }
    finally {
        $zip.Dispose()
    }

    Write-Host "ZIP created successfully: $destination" -ForegroundColor Green
}
catch {
    Write-Host "ZIP creation failed: $_" -ForegroundColor Red
    exit 1
}
