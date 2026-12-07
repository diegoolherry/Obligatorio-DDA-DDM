# Public launcher probes only; no database, server, real API .env or dependencies.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$source = Join-Path $root 'scripts/start-api-local.ps1'
$scratch = Join-Path $PSScriptRoot ('fixtures/template-' + [Guid]::NewGuid().ToString('N'))
$run = Join-Path $scratch 'probes'
$configured = Join-Path $run 'configured'
$missing = Join-Path $run 'missing'
$apiRelative = 'src/Api/API-Berruti/API-Berruti'
foreach ($tree in @($configured, $missing)) {
    New-Item -ItemType Directory -Path (Join-Path $tree 'scripts') -Force | Out-Null
    New-Item -ItemType Directory -Path (Join-Path $tree $apiRelative) -Force | Out-Null
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $tree 'scripts/start-api-local.ps1')
    }
}
$script:failures = 0
$script:count = 0
$mpKeys = @('MercadoPago__AccessToken', 'MercadoPago__ExpectedSellerId',
    'MercadoPago__ExpectedSiteId', 'MercadoPago__TestCredentialOriginConfirmed',
    'OpenRouter__ApiKey', 'OpenRouter__Modelo', 'OpenRouter__TimeoutSegundos')
function Check([string]$Name, [bool]$Condition) {
    $script:count++
    if ($Condition) { Write-Output "PASS $Name" }
    else { Write-Output "FAIL $Name"; $script:failures++ }
}
function Invoke-Probe([string]$Name, [string]$Text, [bool]$Valid = $false,
    [string]$Profile = 'default', [int]$ChildExit = 0, [switch]$MissingFile,
    [switch]$AbsentPrevious, [switch]$ThrowChild) {
    $tree = $configured
    if ($MissingFile) { $tree = $missing }
    else {
        [IO.File]::WriteAllText((Join-Path $tree "$apiRelative/.env"), $Text)
    }
    $capture = Join-Path $run "$Name.json"
    $driver = Join-Path $PSScriptRoot 'fixtures/invoke.ps1'
    $launcher = Join-Path $tree 'scripts/start-api-local.ps1'
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = (Get-Process -Id $PID).Path
    $info.Arguments = '-NoProfile -File "{0}" -Launcher "{1}" -Capture "{2}" -Profile "{3}" -ChildExit {4}' -f `
        $driver, $launcher, $capture, $Profile, $ChildExit
    if ($AbsentPrevious) { $info.Arguments += ' -AbsentPrevious' }
    if ($ThrowChild) { $info.Arguments += ' -ThrowChild' }
    $info.WorkingDirectory = $run # Deliberately not the fake repository root.
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    @{ Exit = $process.ExitCode; Stdout = $stdout; Stderr = $stderr } |
        ConvertTo-Json -Compress | Set-Content -LiteralPath (Join-Path $run "$Name.transport.json") -Encoding UTF8
    $result = Get-Content -LiteralPath $capture -Raw | ConvertFrom-Json
    $expectedPrevious = 'PREVIOUS_SYNTHETIC'
    if ($AbsentPrevious) { $expectedPrevious = $null }
    $expectedJwtPrevious = 'PREVIOUS_JWT_SYNTHETIC'
    if ($AbsentPrevious) { $expectedJwtPrevious = $null }
    $safe = $result.Restored -ceq $expectedPrevious -and $result.JwtRestored -ceq $expectedJwtPrevious -and $result.Other -ceq 'UNCHANGED'
    foreach ($k in $mpKeys) {
        $expectedMpPrevious = 'PREVIOUS_MP_' + $k
        if ($AbsentPrevious) { $expectedMpPrevious = $null }
        $safe = $safe -and $result.MpRestored.$k -ceq $expectedMpPrevious
    }
    if ($Valid) {
        foreach ($k in $mpKeys) {
            $line = @($Text.Split("`n") | Where-Object { $_.StartsWith($k + '=') })
            $expectedMp = 'PREVIOUS_MP_' + $k
            if ($AbsentPrevious) { $expectedMp = $null }
            if ($line.Count -eq 1) { $expectedMp = $line[0].Substring($k.Length + 1) }
            $safe = $safe -and $result.Mp.$k -ceq $expectedMp
        }
        $expectedValue = $Text.Split("`n") | Where-Object { $_.StartsWith('ConnectionStrings__Berruti=') }
        $expectedValue = $expectedValue.Substring('ConnectionStrings__Berruti='.Length)
        $expectedJwt = ($Text.Split("`n") | Where-Object { $_.StartsWith('Jwt__Key=') }).Substring('Jwt__Key='.Length)
        $expectedProfile = $Profile
        if ($Profile -eq 'default') { $expectedProfile = 'https' }
        $expectedArgs = @('run', '--project', (Join-Path $tree "$apiRelative/API-Berruti.csproj"), '--launch-profile', $expectedProfile)
        $safe = $safe -and $result.Called -and $result.Value -ceq $expectedValue -and $result.JwtValue -ceq $expectedJwt -and `
            (($result.Arguments -join '|') -ceq ($expectedArgs -join '|'))
        if ($ThrowChild) {
            $safe = $safe -and $process.ExitCode -eq 2 -and $stdout -ceq '' -and `
                $stderr -ceq "API local: no se pudo iniciar dotnet.`r`n"
        } else {
            $safe = $safe -and $process.ExitCode -eq $ChildExit -and `
                $stdout -ceq "FAKE_DOTNET`r`n" -and $stderr -ceq ''
        }
    } else {
        $safe = $safe -and !$result.Called -and $process.ExitCode -eq 2 -and `
            $stdout -ceq '' -and $stderr -ceq "API local: configuracion .env invalida o no disponible.`r`n"
    }
    # Failures show only rule names, never file content or captured values.
    Check $Name $safe
}
$value = 'Server=synthetic;Database=fixture;Password=marker==;Literal=$(not-executed);Other=#data'
$entry = 'ConnectionStrings__Berruti=' + $value
$jwtValue = 'synthetic-jwt-key==with$(not-executed)#and;literal-chars-0123456789'
$jwtEntry = 'Jwt__Key=' + $jwtValue
$both = $entry + "`n" + $jwtEntry
Invoke-Probe 'missing-file' '' -MissingFile
Invoke-Probe 'missing-key' "# comment`n`n"
Invoke-Probe 'missing-jwt-key' $entry
Invoke-Probe 'missing-connection-key' $jwtEntry
Invoke-Probe 'empty-value' ('ConnectionStrings__Berruti=' + "`n" + $jwtEntry)
Invoke-Probe 'whitespace-value' ('ConnectionStrings__Berruti=   ' + "`n" + $jwtEntry)
Invoke-Probe 'empty-jwt-value' ($entry + "`nJwt__Key=")
Invoke-Probe 'whitespace-jwt-value' ($entry + "`nJwt__Key=   ")
Invoke-Probe 'malformed-line' ($both + "`nSYNTHETIC_MALFORMED")
Invoke-Probe 'unknown-key' ($both + "`nOTHER=synthetic")
Invoke-Probe 'duplicate-key' ($both + "`n" + $entry)
Invoke-Probe 'duplicate-jwt-key' ($both + "`n" + $jwtEntry)
Invoke-Probe 'wrong-case' ('connectionstrings__berruti=synthetic' + "`n" + $jwtEntry)
Invoke-Probe 'wrong-case-jwt' ($entry + "`njwt__key=" + $jwtValue)
Invoke-Probe 'jwt-colon-name-not-supported' ($entry + "`nJwt:Key=" + $jwtValue)
Invoke-Probe 'export-not-supported' ('export ' + $entry + "`n" + $jwtEntry)
Invoke-Probe 'export-jwt-not-supported' ($entry + "`nexport " + $jwtEntry)
Invoke-Probe 'outer-quotes-not-supported' ('ConnectionStrings__Berruti="synthetic"' + "`n" + $jwtEntry)
Invoke-Probe 'unbalanced-quote' ('ConnectionStrings__Berruti="synthetic' + "`n" + $jwtEntry)
Invoke-Probe 'jwt-double-quotes-not-supported' ($entry + "`nJwt__Key=`"$jwtValue`"")
Invoke-Probe 'jwt-single-quotes-not-supported' ($entry + "`nJwt__Key='$jwtValue'")
Invoke-Probe 'jwt-unbalanced-quote' ($entry + "`nJwt__Key=`"$jwtValue")
Invoke-Probe 'invalid-profile' $both -Profile 'invalid'
Invoke-Probe 'https-forward-literal' ("# comment`n`n" + $both) -Valid $true
Invoke-Probe 'jwt-first-order' ($jwtEntry + "`n" + $entry) -Valid $true
Invoke-Probe 'http-profile' $both -Valid $true -Profile 'http'
Invoke-Probe 'restore-child-nonzero' $both -Valid $true -ChildExit 17
Invoke-Probe 'restore-absent-env' $both -Valid $true -AbsentPrevious
Invoke-Probe 'restore-child-exception' $both -Valid $true -ThrowChild
$mpAll = 'MercadoPago__AccessToken=TEST-synthetic==$(not-executed)#x;y' + "`nMercadoPago__ExpectedSellerId=12345" +
    "`nMercadoPago__ExpectedSiteId=MLU" + "`nMercadoPago__TestCredentialOriginConfirmed=true"
Invoke-Probe 'mp-all-forwarded-literal' ($both + "`n" + $mpAll) -Valid $true
Invoke-Probe 'mp-subset-forwarded' ($both + "`nMercadoPago__ExpectedSiteId=MLU`nMercadoPago__AccessToken=a=b") -Valid $true
Invoke-Probe 'mp-absent-keeps-caller-value' $both -Valid $true
Invoke-Probe 'mp-restore-absent-env' ($both + "`n" + $mpAll) -Valid $true -AbsentPrevious
Invoke-Probe 'mp-restore-child-nonzero' ($both + "`n" + $mpAll) -Valid $true -ChildExit 17
Invoke-Probe 'mp-restore-child-exception' ($both + "`n" + $mpAll) -Valid $true -ThrowChild
Invoke-Probe 'mp-duplicate-key' ($both + "`nMercadoPago__ExpectedSiteId=MLU`nMercadoPago__ExpectedSiteId=MLU")
Invoke-Probe 'mp-quoted-value' ($both + "`nMercadoPago__AccessToken=`"TEST-x`"")
Invoke-Probe 'mp-single-quoted-value' ($both + "`nMercadoPago__ExpectedSellerId='1'")
Invoke-Probe 'mp-empty-value' ($both + "`nMercadoPago__ExpectedSellerId=")
Invoke-Probe 'mp-wrong-case-key' ($both + "`nmercadopago__accesstoken=TEST-x")
Invoke-Probe 'mp-export-not-supported' ($both + "`nexport MercadoPago__ExpectedSiteId=MLU")
Invoke-Probe 'mp-colon-name-not-supported' ($both + "`nMercadoPago:AccessToken=TEST-x")
$orAll = 'OpenRouter__ApiKey=sk-or-v1-synthetic==$(not-executed)#x' + "`nOpenRouter__Modelo=openrouter/free" + "`nOpenRouter__TimeoutSegundos=12"
Invoke-Probe 'openrouter-all-forwarded-literal' ($both + "`n" + $mpAll + "`n" + $orAll) -Valid $true
Invoke-Probe 'openrouter-key-only-forwarded' ($both + "`nOpenRouter__ApiKey=sk-or-v1-synthetic") -Valid $true
Invoke-Probe 'openrouter-restore-absent-env' ($both + "`n" + $orAll) -Valid $true -AbsentPrevious
Invoke-Probe 'openrouter-quoted-value' ($both + "`nOpenRouter__ApiKey=`"sk-or-x`"")
Invoke-Probe 'openrouter-baseurl-not-supported' ($both + "`nOpenRouter__BaseUrl=http://127.0.0.1:1/")
$privatePaths = @('src/Api/API-Berruti/API-Berruti/.env',
    'src/Api/API-Berruti/API-Berruti/.env.local', 'src/Api/API-Berruti/API-Berruti/.env.production',
    '.local/mysql-tests.json', 'src/Api/API-Berruti/API-Berruti/bin/probe.dll')
$ignored = @(& git -C $root check-ignore --no-index -- $privatePaths 2>$null)
Check 'ignore-private-and-existing' (@($privatePaths | Where-Object { $_ -notin $ignored }).Count -eq 0)
$example = 'src/Api/API-Berruti/API-Berruti/api-local-config.example.txt'
& git -C $root check-ignore --no-index --quiet -- $example
Check 'example-trackable' ($LASTEXITCODE -eq 1)
$examplePath = Join-Path $root $example
$blankExample = (Test-Path -LiteralPath $examplePath)
if ($blankExample) {
    $lines = @(Get-Content -LiteralPath $examplePath | Where-Object { $_.Trim() -ne '' -and !$_.Trim().StartsWith('#') })
    $blankExample = $lines.Count -eq 2 -and $lines[0] -ceq 'ConnectionStrings__Berruti=' -and $lines[1] -ceq 'Jwt__Key='
}
Check 'example-only-empty-keys' $blankExample
Write-Output ("RESULT {0}/{1} PASS" -f ($script:count - $script:failures), $script:count)
if ($script:failures -gt 0) { exit 1 }
exit 0
