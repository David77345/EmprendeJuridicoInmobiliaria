. "$PSScriptRoot\common.ps1"
Assert-Docker
docker compose --profile antivirus logs --tail 250 -f
