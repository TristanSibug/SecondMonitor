# Shared by the local release builder and the separate CI compatibility build.
function Get-ReleaseDirectory([string]$WindowsVersion) {
    if ($WindowsVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid Windows version.' }
    # 1.6.0 -> v1.6, but keep patch versions such as 1.6.1 distinct.
    $folder = 'v' + ($WindowsVersion -replace '\.0$', '')
    Join-Path $PSScriptRoot "output\$folder"
}

function Publish-ReleaseFiles([string]$Directory, [string[]]$Files) {
    # Back up only generated files. Leave personal files and other versions alone.
    # Keep the backup outside the temporary build tree in case rollback itself fails.
    $backup = "$Directory.previous-$([guid]::NewGuid().ToString('N'))"
    $names = @($Files | ForEach-Object { Split-Path -Leaf $_ })
    $published = @()
    [IO.Directory]::CreateDirectory($Directory) | Out-Null
    [IO.Directory]::CreateDirectory($backup) | Out-Null
    try {
        foreach ($old in (Get-ChildItem -LiteralPath $Directory -File)) {
            # The tablet version can change independently of the Windows version.
            if ($old.Name -in $names -or $old.Name -match '^SecondMonitor-\d+(\.\d+)+\.apk$') {
                [IO.File]::Move($old.FullName, (Join-Path $backup $old.Name))
            }
        }
        foreach ($source in $Files) {
            $target = Join-Path $Directory (Split-Path -Leaf $source)
            [IO.File]::Move($source, $target)
            $published += $target
        }
    } catch {
        foreach ($target in $published) { [IO.File]::Delete($target) }
        foreach ($old in (Get-ChildItem -LiteralPath $backup -File)) {
            [IO.File]::Move($old.FullName, (Join-Path $Directory $old.Name))
        }
        [IO.Directory]::Delete($backup)
        throw
    }
    Remove-Item -LiteralPath $backup -Recurse -Force
}
