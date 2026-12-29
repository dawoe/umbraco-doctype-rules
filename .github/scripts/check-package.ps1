# Asserts that the packed NuGet package is complete.
# Guards against a stale --no-build manifest producing a package without the
# assemblies or the compiled backoffice client assets.
param(
    [Parameter(Mandatory = $true)]
    [string] $PackageDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$packages = @(Get-ChildItem -Path $PackageDirectory -Filter '*.nupkg' -Recurse |
    Where-Object { $_.Name -notlike '*.symbols.nupkg' })

if ($packages.Count -ne 1) {
    throw "Expected exactly one .nupkg in '$PackageDirectory' but found $($packages.Count): $($packages.Name -join ', ')"
}

$expected = @(
    'lib/net10.0/Umbraco.Community.DocTypeRules.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Core.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Infrastructure.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.BackOffice.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Persistence.Sqlite.dll',
    'lib/net10.0/Umbraco.Community.DocTypeRules.Persistence.SqlServer.dll',
    'staticwebassets/App_Plugins/DocTypeRules/entry-point.js',
    'staticwebassets/App_Plugins/DocTypeRules/umbraco-package.json',
    'logo.png',
    'readme.md'
)

# Chunks the client bundle loads on demand, and those that several of them share; their names carry a content hash of
# eight characters. Matching its length keeps a chunk such as rules-workspace.context-token from standing in for
# rules-workspace.context. The effective rules contexts of the page and of a block are not here: they are part of
# entry-point.js on purpose.
$expectedPatterns = @(
    'staticwebassets/App_Plugins/DocTypeRules/en-*.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-workspace.context-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/document-rules-view.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-rules-view.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-element-type.condition-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/in-document-type.condition-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-rules-edit.context-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/owner-element-type-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/effective-rules.context-token-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/icons-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/icon-doctype-rules-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-rules.context-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/protection-rules.context-token-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/document-not-protected.condition-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-saved.event-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/display-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/creation-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/show-when-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/mandatory-when-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/condition-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-hidden-by-rules.condition-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-workspace.context-token-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules-view-state-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/not-available.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/element-type-controls-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules.requests-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/icon-names-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/decorate-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/containers-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-groups-editor.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/user-group-input.element-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/rules.api-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/condition-evaluator-????????.js',
    'staticwebassets/App_Plugins/DocTypeRules/property-mandatory-????????.js'
)

$clientPrefix = 'staticwebassets/App_Plugins/DocTypeRules/'

$zip = [System.IO.Compression.ZipFile]::OpenRead($packages[0].FullName)
try {
    $entries = @($zip.Entries | ForEach-Object { $_.FullName })

    # The client gets its server URL at runtime from Umbraco's HTTP client: no dev-machine server URL
    # may end up in the shipped bundle (entry-point.js and every other App_Plugins file).
    $withLocalhost = @($zip.Entries |
        Where-Object { $_.FullName.StartsWith($clientPrefix) -and $_.Length -gt 0 } |
        Where-Object {
            $reader = New-Object System.IO.StreamReader($_.Open())
            try { $reader.ReadToEnd() -match 'localhost' }
            finally { $reader.Dispose() }
        } |
        ForEach-Object { $_.FullName })
}
finally {
    $zip.Dispose()
}

if ($withLocalhost.Count -gt 0) {
    throw "Package '$($packages[0].Name)' has 'localhost' in the client bundle: $($withLocalhost -join ', ')"
}

# The marker extension of the test site is for the E2E tests only.
$testOnly = @($entries -like '*DocTypeRulesE2E*')
if ($testOnly.Count -gt 0) {
    throw "Package '$($packages[0].Name)' has test-only files: $($testOnly -join ', ')"
}

$missing = @($expected | Where-Object { $entries -notcontains $_ }) +
    @($expectedPatterns | Where-Object { @($entries -like $_).Count -eq 0 })
if ($missing.Count -gt 0) {
    Write-Host "Package entries:"
    $entries | ForEach-Object { Write-Host "  $_" }
    throw "Package '$($packages[0].Name)' is missing: $($missing -join ', ')"
}

Write-Host "Package '$($packages[0].Name)' contains all expected files."
