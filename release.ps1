# Sends the version on this branch to GitHub as one commit on main, and has GitHub build a draft release.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1          checks only, changes nothing
#   powershell -NoProfile -ExecutionPolicy Bypass -File release.ps1 -Push    checks, then pushes and starts the build
#
# Before it: raise AppVersion in Directory.Build.props (and extension/manifest.json with extension/package.json
# if the extension changed), date the changelogs, rewrite .github/release-notes.md, commit.
# After it: read the draft on GitHub, try its zip, press Publish. That creates the tag.
param([switch]$Push, [string[]]$CoAuthor = @())
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$remote = 'public'; $main = "$remote/main"

function Invoke-Git { $out = git @args; if ($LASTEXITCODE) { throw "git $args failed." }; $out }

Invoke-Git fetch --quiet $remote main
$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.AppVersion
$extension = (Get-Content extension/manifest.json -Raw | ConvertFrom-Json).version
$latest = gh release view --repo (Invoke-Git remote get-url $remote) --json tagName --jq .tagName
if ($LASTEXITCODE) { throw 'Could not read the latest release from GitHub.' }
Invoke-Git fetch --quiet --no-tags $remote "refs/tags/$latest"   # FETCH_HEAD, for the release notes below

$problems = @(
    if (Invoke-Git status --porcelain) { 'There are uncommitted changes.' }
    if ([version]$version -le [version]$latest.TrimStart('v')) { "AppVersion $version is not newer than the published $latest." }
    if ((Get-Content extension/package.json -Raw | ConvertFrom-Json).version -ne $extension) { 'extension/package.json and extension/manifest.json name different versions.' }
    foreach ($entry in @('CHANGELOG.md', $version), @('extension/CHANGELOG.md', $extension)) {
        if (-not (Select-String -Path $entry[0] -Pattern "^## \[$([regex]::Escape($entry[1]))\] - \d{4}-\d\d-\d\d" -Quiet)) { "$($entry[0]) has no dated section for $($entry[1])." }
    }
    # Without this, work merged on GitHub and never pulled would be undone by the new commit.
    git merge-base --is-ancestor $main HEAD
    if ($LASTEXITCODE) { "$main has commits this branch does not have. Merge it first." }
    git diff --quiet FETCH_HEAD HEAD -- .github/release-notes.md
    if (-not $LASTEXITCODE) { '.github/release-notes.md is still the text of the last release.' }
)
if ($problems) { $problems | ForEach-Object { Write-Host "[STOP] $_" }; exit 1 }

Write-Host "v$version (extension $extension) is ready. Latest on GitHub: $latest."
Invoke-Git diff --shortstat $main HEAD
if (-not $Push) { Write-Host 'Nothing was sent. Add -Push to send it.'; exit 0 }

$message = @("release: v$version") + $(if ($CoAuthor) { ($CoAuthor | ForEach-Object { "Co-authored-by: $_" }) -join "`n" })
$commit = Invoke-Git commit-tree 'HEAD^{tree}' -p $main @($message | ForEach-Object { '-m'; $_ })
Invoke-Git push $remote "${commit}:refs/heads/main"
# Same files, so this only records that the branch has everything on main.
Invoke-Git merge --quiet -s ours -m "chore: record the v$version commit on main" $commit
gh workflow run release.yml --repo (Invoke-Git remote get-url $remote) --ref main
if ($LASTEXITCODE) { throw 'main is pushed, but the build did not start. Start it on GitHub: Actions, Release, Run workflow.' }
Write-Host 'The build started. The draft appears on the releases page in about 10 minutes.'
