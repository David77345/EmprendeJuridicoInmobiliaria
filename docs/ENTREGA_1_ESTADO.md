# Estado de la primera entrega 1.4

## Clasificación

Candidata ejecutable para validación en Windows. No equivale todavía a una
versión aceptada por la cliente.

## Incluido

- Aplicación local en estructura de código.
- Docker Compose y scripts PowerShell.
- PostgreSQL 18 con 30 tablas iniciales.
- Backend ASP.NET Core y frontend React + TypeScript.
- Personas, inmuebles, contratos, inventarios, documentos, cartera,
  mantenimiento, búsqueda y auditoría.
- Respaldo cifrado y restauración.
- Pruebas unitarias y script de prueba de humo.
- Documentación oficial 1.4.
- Manifiesto SHA-256 y verificador de paquete.
- Comprobador de entorno y diagnóstico técnico.

## Validación realizada en el entorno de generación

- Revisión de estructura de archivos.
- Balance léxico de delimitadores C#.
- Nombres de tipos C# sin duplicados globales.
- Procesamiento TypeScript con el compilador disponible y declaraciones
  temporales para módulos externos.
- Archivos JSON, XML y YAML válidos.
- Revisión de ruta de volumen de PostgreSQL 18.
- Verificación de que el puerto web se publica solo en 127.0.0.1.
- Verificación de ausencia de `.env`, respaldos y artefactos de compilación.

## No realizado en el entorno de generación

- Restauración de paquetes NuGet y npm.
- Compilación .NET real.
- Construcción Docker.
- Inicio de PostgreSQL.
- Pruebas end-to-end reales.
- Respaldo y restauración reales.

Estas pruebas se ejecutan en Windows mediante `PRUEBAS.ps1` y la lista manual.
No deben marcarse como aprobadas antes de obtener el resultado real.
