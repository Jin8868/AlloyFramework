# Shared primitives for a project module installer. All managed paths must stay inside its repository.
function Get-ModulePath([string]$path) {
    $full = [IO.Path]::GetFullPath($path)
    if (!$full.StartsWith($moduleRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::Ordinal)) {
        throw "Module path outside project repository: $full"
    }
    return $full
}

function Move-ModulePath([string]$source, [string]$destination) {
    $source = Get-ModulePath $source
    $destination = Get-ModulePath $destination
    if (!(Test-Path -LiteralPath $source) -or (Test-Path -LiteralPath $destination)) {
        throw "Cannot relocate '$source' to '$destination'. Check both locations."
    }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null

    # Persist intent before the atomic move; a terminated installer can undo the same journal.
    $entry = @{Source=$source; Destination=$destination} | ConvertTo-Json -Compress
    [IO.File]::AppendAllText($moduleJournal, $entry + [Environment]::NewLine)
    if ([IO.Directory]::Exists($source)) { [IO.Directory]::Move($source, $destination) }
    else { [IO.File]::Move($source, $destination) }
}

function Undo-ModuleChanges {
    if (!(Test-Path -LiteralPath $moduleJournal)) { return }
    $records = [IO.File]::ReadAllLines($moduleJournal)
    for ($index = $records.Length - 1; $index -ge 0; $index--) {
        $record = $records[$index] | ConvertFrom-Json
        $source = Get-ModulePath $record.Source
        $destination = Get-ModulePath $record.Destination
        if (Test-Path -LiteralPath $destination) {
            if (Test-Path -LiteralPath $source) { throw "Recovery conflict at '$source'. Journal: $moduleJournal" }
            if ([IO.Directory]::Exists($destination)) { [IO.Directory]::Move($destination, $source) }
            else { [IO.File]::Move($destination, $source) }
        }
        # Checkpoint rollback before restoring an older entry which may reuse this path.
        $remaining = [string[]]@()
        if ($index -gt 0) { $remaining = [string[]]$records[0..($index - 1)] }
        $checkpoint = New-ModuleStagePath
        [IO.File]::WriteAllLines($checkpoint, $remaining)
        [IO.File]::Replace($checkpoint, $moduleJournal, (New-ModuleStagePath))
    }
}

function New-ModuleStagePath {
    return (Join-Path $moduleStage ([Guid]::NewGuid().ToString('N')))
}

function Set-ModuleText([string]$path, [string]$text) {
    $path = Get-ModulePath $path
    if ([IO.File]::Exists($path) -and [IO.File]::ReadAllText($path) -ceq $text) { return }
    $newFile = New-ModuleStagePath
    [IO.File]::WriteAllText($newFile, $text, [Text.UTF8Encoding]::new($false))
    if ([IO.File]::Exists($path)) { Move-ModulePath $path (New-ModuleStagePath) }
    Move-ModulePath $newFile $path
}

function Set-ModuleJson([string]$path, $value) {
    Set-ModuleText $path (($value | ConvertTo-Json -Depth 64) + [Environment]::NewLine)
}

function Set-ModuleDependency([string]$manifestPath, [string]$name, [string]$version, [bool]$install) {
    $manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
    $existing = $manifest.dependencies.PSObject.Properties[$name]
    if ($install) {
        if ($existing -and $existing.Value -ne $version) { throw "Conflicting dependency $name : $($existing.Value)" }
        if ($existing) { return }
        $manifest.dependencies | Add-Member -MemberType NoteProperty -Name $name -Value $version
    } else {
        if (!$existing) { return }
        $manifest.dependencies.PSObject.Properties.Remove($name)
    }
    Set-ModuleJson $manifestPath $manifest
}

function Set-ModuleAssemblyReferences([string]$path, [string[]]$names, [bool]$install) {
    $assembly = [IO.File]::ReadAllText($path) | ConvertFrom-Json
    $present = @($names | Where-Object { $assembly.references -contains $_ })
    if (($install -and $present.Count -eq $names.Count) -or (!$install -and !$present.Count)) { return }
    $references = @($assembly.references | Where-Object { $names -notcontains $_ })
    if ($install) { $references += $names }
    $assembly.references = $references
    Set-ModuleJson $path $assembly
}

function Invoke-ModuleTransaction([string]$repository, [string]$workDirectory, [scriptblock]$operation) {
    $moduleRoot = [IO.Path]::GetFullPath($repository)
    $workDirectory = Get-ModulePath $workDirectory
    [IO.Directory]::CreateDirectory($workDirectory) | Out-Null
    $moduleStage = Join-Path $workDirectory 'pending'
    $moduleJournal = Join-Path $moduleStage 'moves.jsonl'
    $lock = [IO.File]::Open((Join-Path $workDirectory 'operation.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    try {
        if (Test-Path -LiteralPath $moduleStage) {
            if (!(Test-Path -LiteralPath (Join-Path $moduleStage 'committed'))) { Undo-ModuleChanges }
            Remove-Item -LiteralPath (Get-ModulePath $moduleStage) -Recurse -Force
        }
        [IO.Directory]::CreateDirectory($moduleStage) | Out-Null
        try {
            & $operation
            [IO.File]::WriteAllText((Join-Path $moduleStage 'committed'), '')
        } catch {
            Undo-ModuleChanges
            Remove-Item -LiteralPath (Get-ModulePath $moduleStage) -Recurse -Force
            throw
        }
        Remove-Item -LiteralPath (Get-ModulePath $moduleStage) -Recurse -Force
    } finally { $lock.Dispose() }
}
