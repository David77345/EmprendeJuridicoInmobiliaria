. "$PSScriptRoot\common.ps1"
Assert-Docker
docker compose --profile antivirus ps
$values=Read-EnvFile;$port=if($values['APP_PORT']){$values['APP_PORT']}else{'8080'}
try { Invoke-RestMethod "http://127.0.0.1:$port/api/health" | ConvertTo-Json } catch { Write-Warn 'La API no respondió.' }
