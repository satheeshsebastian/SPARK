$ErrorActionPreference = 'Continue'
Set-Location (Split-Path $PSScriptRoot -Parent)
dotnet build Spark.sln --nologo -v q 2>&1 | Select-Object -Last 4
if ($LASTEXITCODE -ne 0) { Write-Output "REGRESSION: BUILD FAILED"; exit 1 }
dotnet test Spark.sln --no-build --nologo 2>&1 | Select-String -Pattern 'Passed!|Failed!|error|Failed '
$dt = $LASTEXITCODE
Push-Location src/web
npm run lint 2>&1 | Select-Object -Last 5
$lint = $LASTEXITCODE
npm run build 2>&1 | Select-Object -Last 3
$bld = $LASTEXITCODE
npm test -- --testTimeout=30000 --hookTimeout=30000 2>&1 | Select-Object -Last 8
$wt = $LASTEXITCODE
Pop-Location
Push-Location tests/web
if (-not (Test-Path node_modules)) {
  if (Test-Path package-lock.json) { npm ci 2>&1 | Select-Object -Last 3 } else { npm install 2>&1 | Select-Object -Last 3 }
  if ($LASTEXITCODE -ne 0) { Write-Output "REGRESSION: tests/web install FAILED"; Pop-Location; exit 1 }
}
npm test -- --testTimeout=30000 --hookTimeout=30000 2>&1 | Select-Object -Last 8
$a11y = $LASTEXITCODE
Pop-Location
Write-Output "EXIT dotnet-test=$dt lint=$lint build=$bld web-test=$wt a11y-test=$a11y"
if ($dt -ne 0 -or $lint -ne 0 -or $bld -ne 0 -or $wt -ne 0 -or $a11y -ne 0) { exit 1 }
