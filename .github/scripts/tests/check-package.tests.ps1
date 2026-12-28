# Self-test for check-package.ps1. Builds fixture packages in a temp folder and asserts exit code and message.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$script = Join-Path $PSScriptRoot '..' 'check-package.ps1'
$failures = 0

$complete = @(
    'lib/net10.0/Umbraco.Community.DocTypeRules.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Core.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Infrastructure.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.BackOffice.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Persistence.Sqlite.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Persistence.SqlServer.dll',
    'staticwebassets/App_Plugins/DocTypeRules/entry-point.js',
    'staticwebassets/App_Plugins/DocTypeRules/umbraco-package.json',
    'staticwebassets/App_Plugins/DocTypeRules/en-AbC123.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-workspace.context-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/document-rules-view.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-rules-view.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-element-type.condition-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/in-document-type.condition-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-rules-edit.context-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/owner-element-type-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/effective-rules.context-token-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/icons-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/icon-doctype-rules-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-rules.context-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-rules.context-token-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/document-not-protected.condition-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-saved.event-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/display-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/creation-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/show-when-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/mandatory-when-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/condition-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-hidden-by-rules.condition-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-workspace.context-token-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-view-state-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-available.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/element-type-controls-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules.requests-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/icon-names-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/decorate-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/containers-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-groups-editor.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/user-group-input.element-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules.api-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/condition-evaluator-AbC123_-.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-mandatory-AbC123_-.js',
    'logo.png',
    'readme.md'
)

function New-Package {
    param([string] $Path, [string[]] $Entries, [hashtable] $Content = @{})

    $zip = [System.IO.Compression.ZipFile]::Open($Path, 'Create')
    try {
        foreach ($entry in $Entries) {
            $writer = New-Object System.IO.StreamWriter($zip.CreateEntry($entry).Open())
            try { $writer.Write($(if ($Content.ContainsKey($entry)) { $Content[$entry] } else { 'x' })) }
            finally { $writer.Dispose() }
        }
    }
    finally {
        $zip.Dispose()
    }
}

function Invoke-Case {
    param([string] $Name, [scriptblock] $Arrange, [int] $ExpectedExit, [string] $ExpectedFragment = '')

    $root = Join-Path ([IO.Path]::GetTempPath()) ("checkpackage-" + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $root | Out-Null
    & $Arrange $root

    $output = & pwsh -NoProfile -File $script -PackageDirectory $root 2>&1 | Out-String
    $exit = $LASTEXITCODE
    Remove-Item $root -Recurse -Force

    $ok = ($exit -eq $ExpectedExit) -and ($output -like "*$ExpectedFragment*")
    if ($ok) {
        Write-Host "PASS $Name"
    }
    else {
        Write-Host "FAIL $Name (exit $exit, expected $ExpectedExit; expected fragment '$ExpectedFragment')`n$output"
        $script:failures++
    }
}

Invoke-Case 'complete package' { param($root) New-Package (Join-Path $root 'a.1.0.0.nupkg') $complete } 0
Invoke-Case 'missing assembly' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*.Core.dll' })
} 1 'is missing'
Invoke-Case 'missing localization chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/en-*.js' })
} 1 'en-*.js'
Invoke-Case 'missing workspace context chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/rules-workspace.context-*.js' })
} 1 'rules-workspace.context-????????.js'
Invoke-Case 'context token chunk instead of the workspace context chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/rules-workspace.context-AbC123_-.js' })
} 1 'rules-workspace.context-????????.js'
Invoke-Case 'missing property rules view chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/property-rules-view.element-*.js' })
} 1 'property-rules-view.element-????????.js'
Invoke-Case 'missing protection editor chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/protection-editor.element-*.js' })
} 1 'protection-editor.element-????????.js'
Invoke-Case 'missing display editor chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/display-editor.element-*.js' })
} 1 'display-editor.element-????????.js'
Invoke-Case 'missing creation editor chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/creation-editor.element-*.js' })
} 1 'creation-editor.element-????????.js'
Invoke-Case 'missing show when editor chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/show-when-editor.element-*.js' })
} 1 'show-when-editor.element-????????.js'
Invoke-Case 'missing mandatory when editor chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/mandatory-when-editor.element-*.js' })
} 1 'mandatory-when-editor.element-????????.js'
Invoke-Case 'missing not hidden by rules condition chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/not-hidden-by-rules.condition-*.js' })
} 1 'not-hidden-by-rules.condition-????????.js'
Invoke-Case 'missing not protected condition chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/document-not-protected.condition-AbC123_-.js' })
} 1 'document-not-protected.condition-????????.js'
Invoke-Case 'missing protection rules context chunk' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike '*/protection-rules.context-AbC123_-.js' })
} 1 'protection-rules.context-????????.js'
# Chunks that others share: without one of them the views or contexts that import it do not load.
foreach ($chunk in @(
        'rules-workspace.context-token',
        'effective-rules.context-token',
        'rules-view-state',
        'not-available.element',
        'element-type-controls',
        'rules.requests',
        'icon-names',
        'decorate',
        'condition-evaluator',
        'condition-editor.element',
        'property-mandatory'
    )) {
    Invoke-Case "missing shared chunk $chunk" {
        param($root)
        New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike "*/$chunk-AbC123_-.js" })
    } 1 "$chunk-????????.js"
}
# The controls of the user group rules, and the chunks they share with the rules views.
foreach ($chunk in @(
        'containers-editor.element',
        'property-groups-editor.element',
        'user-group-input.element',
        'not-available.element',
        'rules.api'
    )) {
    Invoke-Case "missing chunk $chunk" {
        param($root)
        New-Package (Join-Path $root 'a.1.0.0.nupkg') ($complete | Where-Object { $_ -notlike "*/$chunk-AbC123_-.js" })
    } 1 "$chunk-????????.js"
}
Invoke-Case 'localhost in the client bundle' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') $complete @{ 'staticwebassets/App_Plugins/DocTypeRules/entry-point.js' = 'fetch("https://localhost:44401")' }
} 1 'localhost'
Invoke-Case 'marker extension of the test site in the package' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') (@($complete) + 'staticwebassets/App_Plugins/DocTypeRulesE2E/marker.js')
} 1 'DocTypeRulesE2E'
Invoke-Case 'two packages' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') $complete
    New-Package (Join-Path $root 'b.1.0.0.nupkg') $complete
} 1 'Expected exactly one'
Invoke-Case 'package with its symbols package' {
    param($root)
    New-Package (Join-Path $root 'a.1.0.0.nupkg') $complete
    New-Package (Join-Path $root 'a.1.0.0.symbols.nupkg') @('lib/net10.0/a.pdb')
} 0

if ($failures -gt 0) {
    Write-Host "$failures case(s) failed"
    exit 1
}

Write-Host 'All cases passed'
