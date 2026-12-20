param([switch]$FullSuite)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "Install .NET SDK 10 first." }
$root = Split-Path -Parent $PSScriptRoot
$env:TOURV_TEST_DATABASE = 'TourV_Test_DaLat_' + [guid]::NewGuid().ToString('N')
$env:TOURV_SQL_SERVER = '.\SQLEXPRESS'
$env:TOURV_SQL_DEFAULT_FILES = 'true'
$dir = Join-Path $env:TEMP $env:TOURV_TEST_DATABASE
New-Item -ItemType Directory $dir -ErrorAction Stop | Out-Null
$env:Seed__DataPath = $dir
$env:TOURV_TEST_MEDIA = Join-Path $dir 'test-media'
foreach ($name in 'categories.json','tags.json','default-reference-prices.json','place-illustrations.json') {
    Copy-Item (Join-Path "$root/data/seed" $name) $dir
}
$provinces = (Get-Content "$root/data/seed/provinces.json" -Raw -Encoding utf8 | ConvertFrom-Json).provinces
@{provinces=@($provinces | Select-Object id,code,name)} | ConvertTo-Json -Depth 4 | Set-Content "$dir/provinces.json" -Encoding utf8
@{hotlines=@(@{name='Test national';number='112';type='National';displayOrder=1})} | ConvertTo-Json -Depth 4 | Set-Content "$dir/hotlines.json" -Encoding utf8
$features = foreach ($point in @(@(68,108.45,11.95),@(46,107.59,16.46),@(79,106.7,10.8))) {
    $p = $provinces | Where-Object id -eq $point[0]
    $west = $point[1]-0.05
    $east = $point[1]+0.05
    $south = $point[2]-0.05
    $north = $point[2]+0.05
    $ring = @(@($west,$south),@($east,$south),@($east,$north),@($west,$north),@($west,$south))
    @{type='Feature';properties=@{code=$p.code};geometry=@{type='Polygon';coordinates=,@($ring)}}
}
@{type='FeatureCollection';features=@($features)} | ConvertTo-Json -Depth 12 | Set-Content "$dir/provinces.geojson" -Encoding utf8
$env:Seed__Samples__Enabled = 'false'
$env:Seed__Demo__Enabled = 'false'
$env:Hangfire__Enabled = 'false'
$env:TOURV_DEMO_PASSWORD = 'T!'+[guid]::NewGuid().ToString('N')
try {
    ConvertTo-SecureString $env:TOURV_DEMO_PASSWORD -AsPlainText -Force | ConvertFrom-SecureString | Set-Content "$dir/demo-login.dpapi"
    $filter = @('--filter','FullyQualifiedName~DaLatDemoTests')
    if ($FullSuite) { $filter = @() }
    $ErrorActionPreference = 'Continue'
    dotnet test "$root/backend/tests/TourV.IntegrationTests" @filter --logger 'trx;LogFileName=demo.trx' --results-directory $dir *> "$dir/run.log"
    $status = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if (!(Test-Path "$dir/demo.trx")) { throw "Build/test runner failed. See local log in $dir." }
    $r = [xml](Get-Content "$dir/demo.trx" -Raw)
    $r.TestRun.ResultSummary.Counters.OuterXml
    $r.TestRun.Results.UnitTestResult | Where-Object outcome -eq Failed | ForEach-Object testName
    "Results: $dir"
    if ($status) { throw 'One or more tests failed.' }
} finally {
    Remove-Item Env:TOURV_DEMO_PASSWORD -ErrorAction SilentlyContinue
}
