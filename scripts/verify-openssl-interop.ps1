# Independent OpenSSL 4.1.0 cross-implementation interop check for OFDRW.NET (pure .NET BCL SM2/SM3/SM4/X.509/PKCS#12).
# Does NOT require Java, WSL, or Linux renderers. Outputs pass/fail summary and cleans its temp directory.
[CmdletBinding()]
param(
    [string]$OpenSslPath = 'C:\Program Files\Git\usr\bin\openssl.exe',
    [string]$CliDll = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($CliDll)) {
    $CliDll = Join-Path $repoRoot 'samples\Ofdrw.Cli\bin\Release\net10.0\Ofdrw.Cli.dll'
}
if (!(Test-Path $OpenSslPath)) { throw "OpenSSL not found at: $OpenSslPath" }
if (!(Test-Path $CliDll)) { throw "Ofdrw.Cli.dll not found at: $CliDll. Build Release first." }

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("ofdrw-openssl-interop-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
try {
    Write-Host "OpenSSL: $(& $OpenSslPath version)"
    Write-Host "CLI:     $CliDll"
    $passed = 0

    # 1. SM4-CBC bidirectional byte-exact interop (Ofdrw.Cli <-> OpenSSL)
    $keyHex = '0123456789abcdeffedcba9876543210'
    $ivHex  = '1032547698badcfeefcdab8967452301'
    $ptText = 'OFDRW.NET <-> OpenSSL 4.1.0 SM4-CBC interop payload 2026!'
    $ptFile = Join-Path $tmp 'pt.bin'
    [System.IO.File]::WriteAllBytes($ptFile, [System.Text.Encoding]::UTF8.GetBytes($ptText))
    $ptHex = ([System.IO.File]::ReadAllBytes($ptFile) | ForEach-Object { $_.ToString('x2') }) -join ''

    $cliEncJson = (& dotnet $CliDll sm4-cipher encrypt $keyHex $ivHex $ptHex) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "CLI sm4-cipher encrypt failed" }
    $cliEncHex = ($cliEncJson | ConvertFrom-Json).OutputHex.ToLowerInvariant()
    $cliCtFile = Join-Path $tmp 'cli.ct'
    $cliCtBytes = for ($i = 0; $i -lt $cliEncHex.Length; $i += 2) { [Convert]::ToByte($cliEncHex.Substring($i, 2), 16) }
    [System.IO.File]::WriteAllBytes($cliCtFile, [byte[]]$cliCtBytes)

    $osslCtFile = Join-Path $tmp 'ossl.ct'
    & $OpenSslPath enc -sm4-cbc -in $ptFile -out $osslCtFile -K $keyHex -iv $ivHex
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL sm4-cbc encrypt failed" }
    $osslCtHex = ([System.IO.File]::ReadAllBytes($osslCtFile) | ForEach-Object { $_.ToString('x2') }) -join ''
    if ($cliEncHex -ne $osslCtHex) {
        throw "SM4-CBC encrypt mismatch!`nCLI:     $cliEncHex`nOpenSSL: $osslCtHex"
    }

    $osslPtFile = Join-Path $tmp 'ossl.pt'
    & $OpenSslPath enc -d -sm4-cbc -in $cliCtFile -out $osslPtFile -K $keyHex -iv $ivHex
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL sm4-cbc decrypt of CLI ciphertext failed" }
    if ([System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($osslPtFile)) -ne $ptText) {
        throw "SM4-CBC decrypted plaintext mismatch"
    }
    $cliDecJson = (& dotnet $CliDll sm4-cipher decrypt $keyHex $ivHex $osslCtHex) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "CLI sm4-cipher decrypt of OpenSSL ciphertext failed" }
    $cliDecHex = ($cliDecJson | ConvertFrom-Json).OutputHex.ToLowerInvariant()
    if ($cliDecHex -ne $ptHex) { throw "CLI decrypt of OpenSSL ciphertext mismatch" }
    Write-Host "PASS [1] SM4-CBC bidirectional encrypt/decrypt byte-exact with OpenSSL"
    $passed++

    # 2. HMAC-SM3 cross-check against OpenSSL dgst -sm3 -mac HMAC
    $macKey = 'ofdrw-hmac-key-2026'
    $macKeyHex = ([System.Text.Encoding]::UTF8.GetBytes($macKey) | ForEach-Object { $_.ToString('x2') }) -join ''
    $cliHmac = (& dotnet $CliDll hmac-sm3 $macKeyHex $ptHex).Trim().ToLowerInvariant()
    if ($LASTEXITCODE -ne 0) { throw "CLI hmac-sm3 failed" }
    $osslMacLine = (& $OpenSslPath dgst -sm3 -mac HMAC -macopt "hexkey:$macKeyHex" $ptFile).Trim()
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL HMAC-SM3 failed" }
    $osslHmac = ($osslMacLine -split '=\s*')[-1].Trim().ToLowerInvariant()
    if ($cliHmac -ne $osslHmac) {
        throw "HMAC-SM3 mismatch! CLI=$cliHmac OpenSSL=$osslHmac"
    }
    Write-Host "PASS [2] HMAC-SM3 matches OpenSSL dgst -sm3 -mac HMAC ($cliHmac)"
    $passed++

    # 3. SM2 X.509 certificate (CA + leaf) parsed & verified by OpenSSL
    $caKp = ((& dotnet $CliDll sm2-keygen) -join "`n") | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw "CLI sm2-keygen (CA) failed" }
    $leafKp = ((& dotnet $CliDll sm2-keygen) -join "`n") | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw "CLI sm2-keygen (Leaf) failed" }

    $caSpec = Join-Path $tmp 'ca.json'
    $caCertPem = Join-Path $tmp 'ca.pem'
    $leafSpec = Join-Path $tmp 'leaf.json'
    $leafCertPem = Join-Path $tmp 'leaf.pem'

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($caSpec, (@{
        SubjectCommonName = 'OFDRW Interop Root CA'
        SubjectPublicKeyHex = $caKp.PublicKey
        IssuerPrivateKeyHex = $caKp.PrivateKey
        SerialHex = '01'
        NotBefore = '2026-01-01T00:00:00Z'
        NotAfter = '2036-01-01T00:00:00Z'
        IsCa = $true
    } | ConvertTo-Json), $utf8NoBom)
    & dotnet $CliDll create-sm2-cert $caSpec $caCertPem --pem | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "CLI create-sm2-cert (CA) failed" }

    [System.IO.File]::WriteAllText($leafSpec, (@{
        SubjectCommonName = 'OFDRW Interop Leaf'
        SubjectPublicKeyHex = $leafKp.PublicKey
        IssuerCertPath = $caCertPem
        IssuerPrivateKeyHex = $caKp.PrivateKey
        SerialHex = '02'
        NotBefore = '2026-01-01T00:00:00Z'
        NotAfter = '2036-01-01T00:00:00Z'
        IsCa = $false
    } | ConvertTo-Json), $utf8NoBom)
    & dotnet $CliDll create-sm2-cert $leafSpec $leafCertPem --pem | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "CLI create-sm2-cert (Leaf) failed" }

    $x509Info = & $OpenSslPath x509 -in $leafCertPem -text -noout 2>&1
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL failed to parse CLI SM2 leaf cert: $x509Info" }
    $verifyOut = & $OpenSslPath verify -CAfile $caCertPem $leafCertPem 2>&1
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL verify of CLI SM2 chain failed: $verifyOut" }
    Write-Host "PASS [3] SM2 CA + Leaf X.509 certificate chain parsed & verified by OpenSSL ($verifyOut)"
    $passed++

    # 4. SignedData DER structure parsed cleanly by OpenSSL asn1parse
    $leafDer = Join-Path $tmp 'leaf.der'
    & $OpenSslPath x509 -in $leafCertPem -outform DER -out $leafDer
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL x509 PEM->DER failed" }
    $cmsOut = Join-Path $tmp 'cms.der'
    & dotnet $CliDll sign-signed-data $ptFile $leafKp.PrivateKey $leafDer $cmsOut | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "CLI sign-signed-data failed" }
    $asn1 = & $OpenSslPath asn1parse -inform DER -in $cmsOut 2>&1
    if ($LASTEXITCODE -ne 0) { throw "OpenSSL asn1parse failed on CLI SignedData: $asn1" }
    if (-not (($asn1 -join "`n") -match '1\.2\.156\.10197\.6\.1\.4\.2\.2')) {
        throw "OpenSSL asn1parse did not find GM SignedData OID 1.2.156.10197.6.1.4.2.2"
    }
    Write-Host "PASS [4] GM/T 35275 SignedData DER structure parsed cleanly by OpenSSL asn1parse"
    $passed++

    Write-Host "OpenSSL 4.1.0 interop checks passed: $passed/4"
}
finally {
    if (Test-Path $tmp) { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
}
