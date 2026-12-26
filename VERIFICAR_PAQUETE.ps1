$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$manifest=Join-Path $root 'MANIFEST_SHA256.txt'
if(-not(Test-Path $manifest)){throw 'No se encontró MANIFEST_SHA256.txt.'}
$failed=@();$checked=0
Get-Content $manifest | ForEach-Object {
    if([string]::IsNullOrWhiteSpace($_)){return}
    if($_ -notmatch '^([0-9a-fA-F]{64})  (.+)$'){throw "Línea inválida en el manifiesto: $_"}
    $expected=$matches[1].ToUpperInvariant()
    $relative=$matches[2].Replace('/',[IO.Path]::DirectorySeparatorChar)
    $path=Join-Path $root $relative
    if(-not(Test-Path -LiteralPath $path)){$failed+="FALTA: $relative";return}
    $actual=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToUpperInvariant()
    $checked++
    if($actual -ne $expected){$failed+="CAMBIÓ: $relative"}
}
if($failed.Count -gt 0){
    Write-Host 'La verificación encontró diferencias:' -ForegroundColor Red
    $failed | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
    throw 'No ejecute el paquete hasta confirmar el origen de las diferencias.'
}
Write-Host "[OK] $checked archivos coinciden con el manifiesto SHA-256." -ForegroundColor Green
