

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $PSScriptRoot 'package.json'))) {
    $root = $PSScriptRoot
}
Push-Location $PSScriptRoot

function Ensure-Command($cmd, $hint) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) {
        Write-Error "$cmd not found. $hint"
        exit 1
    }
}

Ensure-Command 'node'   'Install Node.js from https://nodejs.org'
Ensure-Command 'npm'    'npm should ship with Node.js'
Ensure-Command 'circom' 'Install circom: cargo install --git https://github.com/iden3/circom.git'

Write-Host "`n=== Installing npm dependencies ===" -ForegroundColor Cyan
npm install

$buildDir = Join-Path $PSScriptRoot 'build'
if (-not (Test-Path $buildDir)) { New-Item -ItemType Directory -Path $buildDir | Out-Null }

Write-Host "`n=== Compiling circom circuit ===" -ForegroundColor Cyan
circom circuits/threshold_check.circom `
    --r1cs --wasm --sym `
    -o build `
    -l node_modules

Write-Host "  ✔ R1CS + WASM generated" -ForegroundColor Green

Write-Host "`n=== Starting Powers of Tau ceremony ===" -ForegroundColor Cyan

$pot0 = Join-Path $buildDir 'pot14_0000.ptau'
$pot1 = Join-Path $buildDir 'pot14_0001.ptau'
$potFinal = Join-Path $buildDir 'pot14_final.ptau'

npx snarkjs powersoftau new bn128 14 $pot0 -v
npx snarkjs powersoftau contribute $pot0 $pot1 --name="Medical-ZKP setup" -v -e="medical-zkp-entropy-$(Get-Date -Format o)"
npx snarkjs powersoftau prepare phase2 $pot1 $potFinal -v

Write-Host "  ✔ Powers of Tau complete" -ForegroundColor Green

Write-Host "`n=== Generating Groth16 proving key ===" -ForegroundColor Cyan

$r1cs  = Join-Path $buildDir 'threshold_check.r1cs'
$zkey0 = Join-Path $buildDir 'threshold_check_0000.zkey'
$zkey  = Join-Path $buildDir 'threshold_check.zkey'
$vkey  = Join-Path $buildDir 'verification_key.json'

npx snarkjs groth16 setup $r1cs $potFinal $zkey0
npx snarkjs zkey contribute $zkey0 $zkey --name="Medical-ZKP phase2" -v -e="medical-zkp-phase2-$(Get-Date -Format o)"
npx snarkjs zkey export verificationkey $zkey $vkey

Write-Host "  ✔ Proving key:       $zkey"  -ForegroundColor Green
Write-Host "  ✔ Verification key:  $vkey"  -ForegroundColor Green

Remove-Item $pot0, $pot1, $zkey0 -ErrorAction SilentlyContinue

Write-Host "`n=== Setup complete! ===" -ForegroundColor Green
Write-Host "Start the service with:  npm start" -ForegroundColor Yellow

Pop-Location
