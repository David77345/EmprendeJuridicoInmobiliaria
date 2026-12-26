. "$PSScriptRoot\common.ps1"
Assert-Docker
$stamp=Get-Date -Format 'yyyyMMdd_HHmmss'
$output=Join-Path $ProjectRoot "versiones_docker_$stamp.txt"
"GESTOR EMPRENDEMOS - VERSIONES Y DIGESTS" | Set-Content $output -Encoding UTF8
"Fecha: $((Get-Date).ToString('o'))" | Add-Content $output -Encoding UTF8
"" | Add-Content $output -Encoding UTF8
"DOCKER" | Add-Content $output -Encoding UTF8
docker version 2>&1 | Out-String -Width 240 | Add-Content $output -Encoding UTF8
"COMPOSE" | Add-Content $output -Encoding UTF8
docker compose version 2>&1 | Add-Content $output -Encoding UTF8
"SERVICIOS" | Add-Content $output -Encoding UTF8
docker compose --profile antivirus --profile tests --profile tools images 2>&1 | Out-String -Width 240 | Add-Content $output -Encoding UTF8
"IMÁGENES" | Add-Content $output -Encoding UTF8
$imageIds = @(docker compose --profile antivirus --profile tests --profile tools images -q 2>$null | Where-Object { $_ } | Sort-Object -Unique)
foreach($imageId in $imageIds){
    docker image inspect $imageId --format 'Id={{.Id}} Tags={{json .RepoTags}} Digests={{json .RepoDigests}} Created={{.Created}}' 2>&1 | Add-Content $output -Encoding UTF8
}
Write-Ok "Versiones registradas en: $output"
