# Hotfix 1.4.2

## Motivo

La primera solicitud real de inicio de sesión devolvía HTTP 500. El mensaje visible
podía interpretarse como credenciales inválidas, pero los registros técnicos mostraron
que Dapper no podía materializar `UserAccount` porque PostgreSQL/Npgsql entrega las
columnas `timestamptz` como `System.DateTime`, mientras el modelo utilizaba
`System.DateTimeOffset` en un record posicional.

## Correcciones

1. Los DTO y modelos leídos directamente desde PostgreSQL usan `DateTime`/`DateTime?`
   para columnas `timestamptz`.
2. La lógica de bloqueo de inicio de sesión compara con `DateTime.UtcNow`.
3. La inicialización de cuentas utiliza timestamps UTC compatibles.
4. Se añadió `global using Xunit;` para corregir los errores de `Fact`, `Theory` e
   `InlineData` en el proyecto de pruebas.
5. Las llaves de ASP.NET Core Data Protection se guardan en un volumen Docker
   persistente para que las sesiones no dependan del ciclo de vida del contenedor.
6. Se añadieron `VER_USUARIOS.ps1` y `REINICIAR_INSTALACION.ps1`.

## Importante

No es necesario borrar la base de datos para aplicar este hotfix. Las cuentas creadas
anteriormente siguen siendo válidas. Descomprima esta versión en una carpeta nueva,
copie el `.env` de la instalación anterior y ejecute:

```powershell
docker compose down
docker compose build --no-cache api web tests
docker compose up -d
```

Después pruebe el inicio de sesión con los mismos usuarios y contraseñas.

Si no recuerda los nombres de usuario, ejecute:

```powershell
.\VER_USUARIOS.ps1
```

La compilación y ejecución final deben confirmarse en Windows con Docker mediante
`PRUEBAS.ps1`.
