# Stops private data before it leaves this computer. This repository is PUBLIC: what is pushed once cannot be taken back.
# Used by .githooks (before a commit and a push) and by GitHub (.github/workflows/leak-check.yml). Fails when in doubt.
#   -Staged            what the next commit adds
#   -Commits a..b      what these commits add (any words that git rev-list takes); also their messages and e-mail addresses
param([switch]$Staged, [string[]]$Commits)
$ErrorActionPreference = "Continue"
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# Only these kinds of files may be in git. Anything else needs a decision: add it here on purpose.
$kinds = '\.(cs|csproj|targets|props|c|xml|json|md|txt|ps1|cmd|yml)$'
$names = '^(LICENSE|\.gitignore|\.gitattributes|\.gitleaks\.toml|\.githooks/(pre-commit|pre-push|leak-check))$'
$never = '(^|/)(_bench|_tools|speech-files|bin|obj|logs|compiled|\.vs|\.claude)/|(^|/)(\.env|local\.properties|google-services\.json|expected\.json|report\.json)|\.local\.|\.user$'
# Files that are not text cannot be read by this check, so each is allowed only with exactly this content (git hash-object).
$binaries = @{
    "OfflineDictation.Android/Resources/raw/click.wav" = "3a43562b82d8940f5172b35c644a4232670543a1"
    "OfflineDictation.Android/lib/arm64-v8a/libaccurate.so" = "ff06c5f0975ed1346510091fc69e800fe056aae3"
}
$mails = '^(dev@example\.com|noreply@(github|anthropic)\.com|[^@]+@users\.noreply\.github\.com)$'
$rules = [ordered]@{
    "e-mail address" = '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}'
    "Windows or Mac user folder" = '(?i)([A-Z]:|/[a-z])[\\/]+Users[\\/]+(?!Public\b|<|%|\$)[A-Za-z0-9._-]+|/home/(?!<|\$)[a-z][a-z0-9._-]+/'
    "phone number" = '(?<![\d.])(\+972[- ]?\d|05\d)[- ]?\d{3}[- ]?\d{4}(?!\d)'
    "address in a private network" = '(?<![\d.])(192\.168|10\.\d{1,3}|172\.(1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}(?![\d.])'
    "private key" = '-----BEGIN [A-Z ]*PRIVATE KEY'
    "token or key" = 'gh[pousr]_[A-Za-z0-9]{30}|github_pat_[A-Za-z0-9_]{30}|AKIA[0-9A-Z]{16}|AIza[0-9A-Za-z_-]{35}|(?<![A-Za-z0-9])sk-[A-Za-z0-9_-]{20}|hf_[A-Za-z0-9]{30}|xox[abprs]-[A-Za-z0-9-]{10}|eyJ[A-Za-z0-9_-]{15,}\.eyJ'
    "password in the text" = '(?i)(password|passwd|storepass|keypass|secret|api_?key|access_?token)["'']?\s*[:=]\s*["''][^"''\s$%<{(]{6,}["'']'
}

$found = [Collections.Generic.List[string]]::new()
function Invoke-Git { $out = & git -c core.quotepath=off @args; if ($LASTEXITCODE -ne 0) { Write-Output "git $args failed" | Out-Host; exit 2 }; $out }
function Test-Line([string]$line, [string]$where) {
    foreach ($rule in $rules.GetEnumerator()) {
        foreach ($m in [regex]::Matches($line, $rule.Value)) {
            if ($rule.Key -eq "e-mail address" -and $m.Value -match $mails) { continue }
            # Never print the value itself: the log of a public repository is public too.
            $found.Add("$($rule.Key) in $where")
        }
    }
}
function Test-Change([string[]]$numbers, [string[]]$patch, [string]$tree, [string]$label) {
    foreach ($line in $numbers) {
        if ($line -notmatch '^(\d+|-)\t(\d+|-)\t(.+)$') { continue }
        $binary = $Matches[1] -eq "-"; $path = $Matches[3]
        $blob = "$(& git rev-parse --verify --quiet "${tree}:$path")"
        if (-not $blob) { continue } # Deleted here.
        if ($binaries.ContainsKey($path)) {
            if ($binaries[$path] -ne $blob) { $found.Add("$label${path}: this file is not text and has new content. Check it, then put its new hash in Check-Private.ps1") }
            continue
        }
        if ($path -match $never -or ($path -notmatch $kinds -and $path -notmatch $names)) { $found.Add("$label${path}: this file may not be in git") }
        elseif ($binary) { $found.Add("$label${path}: not readable as text") }
        elseif ([long](& git cat-file -s $blob) -gt 1MB) { $found.Add("$label${path}: larger than 1 MB") }
    }
    $file = ""
    foreach ($line in $patch) {
        if ($line.StartsWith("+++ ")) { $file = $line.Substring(4) -replace '^b/' }
        elseif ($line.StartsWith("+")) { Test-Line $line.Substring(1) "$label$file" }
    }
}

$options = "--no-renames", "--no-ext-diff", "--no-textconv", "--no-color"
if ($Staged) {
    Test-Change @(Invoke-Git diff --cached --numstat @options) @(Invoke-Git diff --cached -U0 @options) "" ""
    $who = "$(& git var GIT_AUTHOR_IDENT) $(& git var GIT_COMMITTER_IDENT)"
    foreach ($m in [regex]::Matches($who, '<([^>]*)>')) { if ($m.Groups[1].Value -notmatch $mails) { $found.Add("your git e-mail address is a real one. Run: git config user.email dev@example.com") } }
    $count = "the next commit"
}
elseif ($Commits) {
    $list = @(Invoke-Git rev-list @Commits)
    foreach ($commit in $list) {
        $label = "$($commit.Substring(0, 8)) "
        foreach ($mail in Invoke-Git log -1 "--format=%ae%n%ce" $commit) { if ($mail -notmatch $mails) { $found.Add("${label}author or committer: a real e-mail address") } }
        foreach ($line in Invoke-Git log -1 --format=%B $commit) { Test-Line $line "${label}commit message" }
        # -m: a merge is compared with each parent, so nothing can hide in one.
        Test-Change @(Invoke-Git show -m --format= --numstat @options $commit) @(Invoke-Git show -m --format= -U0 @options $commit) $commit $label
    }
    $count = "$($list.Count) commits"
}
else { "Use -Staged or -Commits."; exit 2 }

if ($found.Count) {
    $found | Select-Object -Unique | ForEach-Object { "PRIVATE  $_" }
    "BLOCKED: take the lines above out, also out of the commits, before anything is pushed."
    exit 1
}
"Nothing private in $count."
exit 0
