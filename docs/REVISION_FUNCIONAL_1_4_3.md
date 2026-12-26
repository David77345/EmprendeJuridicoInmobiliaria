# Revisión funcional 1.4.3

Fecha: 26 de diciembre de 2026 (UTC).
Proyecto revisado: gestor_emprendemos_v1_4_2_windows_docker.
Destino: https://github.com/David77345/EmprendeJuridicoInmobiliaria

## Resultado

El núcleo funciona en una instalación local de prueba después de corregir los
fallos descritos abajo. Se preservan React + TypeScript, ASP.NET Core, PostgreSQL
18, los UUID y el acceso exclusivo por localhost. La carpeta conserva su nombre
original; la revisión entregada se identifica como 1.4.3.

La prueba se hizo sobre una copia con cuentas aleatorias y datos ficticios.
No se usó la base operativa ni se publican credenciales, respaldos, diagnósticos
locales o documentos de la instalación.

## Fallos encontrados y corregidos

| Prioridad | Hallazgo y efecto | Corrección y evidencia |
|---|---|---|
| Alta | No se podían registrar fechas contractuales: Dapper rechazaba DateOnly como parámetro. | Manejador explícito de fechas; creación y consulta de contratos probadas por HTTP. El fallo original se reprodujo con una solicitud real. |
| Alta | El listado de contratos respondía HTTP 500 incluso vacío: payment_day llegaba como Int16 y el DTO esperaba Int32. | Conversión SQL explícita y prueba de todos los listados y expedientes. Error original reproducido. |
| Alta | Los cargos reversados conservaban saldo pendiente; los pagos reversados mostraban disponible. | Saldos anulados por estado, totales y filtros coherentes. Pruebas de reversión y reconstrucción del estado de cuenta. |
| Alta | Una aplicación o reversión simultánea podía producir conflictos no manejados o comprobaciones sobre datos antiguos. | Bloqueos de pago y cargo en orden estable, transacciones y respuesta HTTP 409 cuando corresponde. Prueba de aplicaciones concurrentes sin sobrepago. |
| Alta | La API permitía solicitar un contrato activo durante el alta y editar condiciones o partes confirmadas. | Alta solo en Draft; validación de partes activas, canon y unidad antes de firmar/activar; edición directa protegida tras confirmar. El flujo de otrosíes todavía debe implementarse. |
| Alta | El control de porcentajes de propietarios solo revisaba el día actual y no serializaba altas. | Validación de todas las fechas relevantes de la vigencia, incluidas futuras, bajo bloqueo del inmueble. Pruebas de periodos y altas simultáneas. |
| Alta | Una regla económica con vigencia igual o anterior podía cerrar incorrectamente la anterior. | Nueva vigencia estrictamente posterior, conservación de versiones y transacciones con auditoría. Pruebas de comisión y mora. |
| Alta | La carga documental aceptaba vínculos incompletos, tipos o UUID inexistentes y podía competir por el número de versión. | Vínculos validados contra los expedientes admitidos, bloqueo del documento, rechazo de nuevas versiones en documentos archivados y auditoría dentro de la transacción. Pruebas de versiones, duplicados, descargas y vínculos inválidos. |
| Alta | Un fallo de auditoría posterior al commit documental podía terminar intentando retirar un archivo ya registrado. | Auditoría antes del commit; los errores previos descartan el archivo nuevo y no sobrescriben versiones. Corrección revisada en código y flujo documental probado. |
| Alta | Los scripts de respaldo/restauración no comprobaban todos los códigos de salida y copiaban base y documentos mientras la API podía escribir. | Comprobación de cada comando, pausa de escritura, limpieza de temporales, validaciones previas y respaldo de seguridad antes de restaurar. Ensayo completo ejecutado. |
| Media | Los cambios de contraseña no revocaban otras sesiones. El instalador aceptaba cuentas iguales. | Revocación de otras sesiones en la transacción y comprobación de nombres/contraseñas distintos. Pruebas de revocación, deshabilitación y rehabilitación de soporte. |
| Media | El inventario podía cambiar entre consultar su estado y modificar un elemento. | Bloqueo de la inspección durante edición y transiciones. Prueba de inmutabilidad del inventario firmado. |
| Media | Los importes positivos menores de un centavo podían convertirse en cero y fallar al guardar; el cliente ocultaba centavos. | Validación después del redondeo, política monetaria uniforme y presentación con dos decimales. Pruebas unitarias y funcionales. |
| Media | Los costos de mantenimiento podían ser negativos o asociarse a un contrato de otra unidad. | Validaciones de costo, título y relación contrato/unidad; restricciones SQL acumulativas y pruebas HTTP. |
| Media | El servidor anunciaba 50 MB pero Kestrel conservaba un límite inferior. TXT/CSV solo inspeccionaban una muestra inicial. | Límite de solicitud ajustado; lectura UTF-8 completa. Se cargó un TXT ficticio de 31 MiB a través de Nginx y Kestrel con HTTP 201. Pruebas de contenido binario tardío y frontera UTF-8. |
| Media | Las validaciones ASP.NET devolvían un error genérico en pantalla y el token CSRF podía quedar desactualizado entre pestañas. | Lectura de problem+json y del token vigente por petición. Cuatro pruebas de cliente. |
| Media | Los formularios de reglas económicas mostraban valores iniciales en lugar de lo guardado y no había botones de reversión en cartera. | Carga de la regla registrada y controles para reversar con motivo. Compilación TypeScript y Vite completadas. |
| Media | npm audit informó dos avisos altos y uno crítico en el árbol de dependencias. | React Router 7.18.8 y Vite 7.3.8, dentro de la misma versión mayor. Nueva auditoría: 0 avisos conocidos. No se realizó una prueba de explotación. |
| Media | Las migraciones y su marcador se confirmaban por separado. | Transacción común y bloqueo entre ejecutores. Instalación limpia probada; migración 001 preservada y 002 aplicada de forma acumulativa en la copia con esquema existente. |

## Verificaciones realizadas

| Etapa | Resultado y límite |
|---|---|
| Revisión estática | Backend, frontend, esquema, scripts y documentación contrastados con AGENTS.md y la brújula del proyecto. No equivale a aceptación. |
| Compilación | API .NET 10 e interfaz TypeScript/Vite construidas en Docker Desktop para Windows. Se conserva package-lock.json y se usa npm ci. |
| Pruebas automáticas de backend | 38/38 aprobadas: 16 unitarias y 22 casos funcionales, incluidos los casos parametrizados, con PostgreSQL 18 en test-db. |
| Pruebas de frontend | 4/4 aprobadas con el ejecutor incorporado de Node, incluidas validación, CSRF y presentación de dinero. |
| Humo HTTP | Salud de API y página principal responden correctamente por localhost. |
| Carga de tamaño real | TXT ficticio de 31 MiB admitido por el proxy y el servidor, por encima del antiguo límite de Kestrel. |
| Respaldo/restauración | Respaldo cifrado creado; se añadió un cambio posterior y luego se restauraron base y documento originales; el cambio posterior desapareció. Se verificaron copia previa, rechazo de contraseña incorrecta y limpieza de temporales. |
| Windows PowerShell | Los 26 scripts analizan correctamente con Windows PowerShell 5.1. Se añadió BOM UTF-8 para conservar textos en español. La ejecución de pruebas y respaldo se hizo con PowerShell 7. |
| Inspección visual | Pantalla de acceso y mensaje de credenciales inválidas comprobados en navegador. No se completó la aceptación visual de todos los formularios. Los procesos del negocio se probaron por HTTP. |
| Aceptación del cliente | Pendiente. Tampoco se probaron disco externo, ClamAV activado, instalación interactiva completa en el computador de la cliente ni carga de expedientes reales. |

Antes de los cambios, la versión original compiló y aprobó sus 8 pruebas unitarias,
pero falló al listar y crear contratos en las solicitudes reales. Por eso pasar
las pruebas originales no demostraba que el proceso completo funcionara.

Para repetir compilación, pruebas y humo después de instalar:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\PRUEBAS.ps1
```

Las pruebas funcionales usan una base cuyo nombre termina en _tests, con tmpfs,
sin puerto publicado. El script detiene test-db al terminar. El humo HTTP arranca
la aplicación local configurada; no ejecuta operaciones del negocio en su base.

## Próximas correcciones y ampliaciones, en orden sugerido

1. **Otrosíes, renovación y corrección de contratos confirmados.** La protección
   actual impide sobrescribirlos, pero aún falta un flujo para documentar cambios
   de canon, fechas y participantes con motivo, versión y documento de origen.
2. **Cargos periódicos y recibos internos.** Hoy los cargos se registran manualmente.
   Falta generación por periodo sin duplicados, recibo imprimible y exportación de
   cartera. No debe confundirse este alcance con facturación electrónica.
3. **Expediente completo del inmueble.** Reunir contratos, personas, documentos,
   inventarios, mantenimiento y cartera en su ficha; actualmente se consultan en
   pantallas separadas. Sustituir UUID y prompts por selectores comprensibles.
4. **Liquidaciones al propietario y reportes.** Hay modelos preparados y reglas
   configurables, pero no un proceso completo de liquidación, aprobación y pago,
   ni los formatos PDF/XLSX que la documentación marca como pendientes.
5. **Listados y fechas locales.** Añadir paginación y filtros de archivo consistentes;
   algunos listados tienen un límite fijo de 300. Unificar los valores de hoy en la
   zona horaria operativa: varios formularios todavía obtienen la fecha desde UTC.
6. **Recuperación operativa.** Definir rotación y destino externo; probar el disco
   de la cliente. Base y archivos no forman una transacción única: ante un fallo
   entre ambas fases se mantiene la aplicación detenida y se utiliza la copia previa.
7. **Aceptación y datos anteriores.** Revisar los campos, textos y plantillas con
   la cliente. La migración 002 añade CHECK NOT VALID para preservar información
   histórica; los registros antiguos con costos o vigencias incoherentes requieren
   revisión explícita antes de validar las restricciones existentes.

La prueba no certifica criterios jurídicos o contables, políticas de conservación,
ni la aceptación de las plantillas. Esos puntos siguen en
PENDIENTES_PERSONALIZACION.md y PRUEBAS_MANUALES.md.
