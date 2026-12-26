# Compatibilidad técnica declarada

## Equipo anfitrión

La entrega está preparada para ejecutarse en Windows mediante Docker Desktop con
contenedores Linux y backend WSL 2. El equipo anfitrión no necesita instalaciones
locales de .NET, Node.js, Nginx ni PostgreSQL.

Requisitos operativos del anfitrión:

- Windows de 64 bits compatible con la versión instalada de Docker Desktop.
- WSL 2 actualizado.
- Virtualización habilitada en BIOS/UEFI.
- Docker Desktop iniciado en modo de contenedores Linux.
- Docker Compose v2.
- PowerShell 5.1 o posterior.
- Navegador moderno.
- 8 GB de RAM como mínimo; 16 GB resulta más cómodo.
- 10 GB libres como mínimo para la primera construcción; con menos de 50 GB
  conviene mantener ClamAV desactivado y mover respaldos al disco externo.

Compruébelo con:

```powershell
.\COMPROBAR_ENTORNO.ps1
```

## Versiones declaradas por el proyecto

| Componente | Referencia declarada |
|---|---|
| Backend | ASP.NET Core / .NET 10 (`net10.0`) |
| SDK de construcción | `mcr.microsoft.com/dotnet/sdk:10.0` |
| Runtime | `mcr.microsoft.com/dotnet/aspnet:10.0` |
| Base de datos | `postgres:18-alpine` |
| Proveedor PostgreSQL | Npgsql 10.0.0 |
| Acceso a datos | Dapper 2.1.66 |
| Frontend | React 19.1.1 + TypeScript 5.9.2 |
| Construcción frontend | `node:24-alpine` + Vite 7.3.8 |
| Servidor web | `nginx:1.29-alpine` |
| Antivirus opcional | `clamav/clamav:stable` |
| Utilidad de respaldo | `alpine:3.22` + OpenSSL |

Las etiquetas de familia, como `10.0`, `18-alpine` y `24-alpine`, permiten
recibir parches compatibles dentro de la misma línea. Tras validar la primera
instalación se deben registrar los digests descargados para poder reproducir
exactamente la entrega aceptada.

## Consideración específica de PostgreSQL 18

PostgreSQL 18 cambió la ubicación de datos de la imagen oficial. El volumen de
esta entrega se monta en:

```text
/var/lib/postgresql
```

No debe cambiarse a `/var/lib/postgresql/data`, que corresponde al esquema
histórico de versiones anteriores de la imagen.

## Qué comprueba Docker y qué no

Docker reduce diferencias de versiones del equipo anfitrión porque construye y
ejecuta las dependencias dentro de contenedores. No elimina estas condiciones:

- La CPU debe admitir virtualización.
- WSL y Docker Desktop deben funcionar correctamente.
- El equipo debe tener RAM y espacio suficientes.
- La descarga inicial necesita acceso a los registros de imágenes y paquetes.
- Los volúmenes y respaldos deben conservarse.
- El funcionamiento real debe comprobarse en cada computador de destino.

## Estado de validación

La estructura y sintaxis del paquete fueron verificadas en el entorno de
generación. Ese entorno no dispone de motor Docker ni SDK .NET, por lo que la
compatibilidad efectiva queda confirmada cuando en Windows terminan sin error:

```powershell
.\VERIFICAR_PAQUETE.ps1
.\PRUEBAS.ps1
```

Después deben completarse las pruebas manuales y una restauración de respaldo.
