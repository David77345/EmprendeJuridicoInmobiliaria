# GESTOR EMPRENDEMOS SOLUCIONES JURÍDICAS

> **Revisión 1.4.3:** corrige contratos, cartera, documentos, vigencias y respaldos. Consulte [el informe funcional](docs/REVISION_FUNCIONAL_1_4_3.md).


Entrega ejecutable local 1.4.3 para Windows, empaquetada con Docker Desktop,
WSL 2, React + TypeScript, ASP.NET Core y PostgreSQL 18.

## Corrección 1.4.1

Esta revisión corrige dos errores de compilación del backend detectados durante
la primera construcción real con Docker:

- Ambigüedad entre `Emprendemos.Services.FileOptions` y `System.IO.FileOptions`.
- Uso de un `char` en una sobrecarga de `StartsWith` que requiere `string` al
  utilizar `StringComparison`.

El alcance funcional no cambia. Consulte `HOTFIX_1_4_1.md`.

## Inicio rápido

1. Inicie Docker Desktop y espere a que el motor esté listo.
2. Descomprima el proyecto en una ruta local corta, por ejemplo
   `C:\Emprendemos\gestor_emprendemos_v1_4_3`.
3. Evite OneDrive, Google Drive o carpetas de red para la instalación activa.
4. Abra PowerShell dentro de la carpeta.
5. Ejecute:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\COMPROBAR_ENTORNO.ps1
.\VERIFICAR_PAQUETE.ps1
.\INSTALAR.ps1
```

También puede abrir `INSTALAR_Y_EJECUTAR.cmd`.

El asistente solicita las dos cuentas administrativas, genera secretos locales,
construye los contenedores y abre la aplicación. No existe contraseña maestra,
cuenta oculta ni acceso remoto automático.

## Operación cotidiana

```powershell
.\INICIAR.ps1
.\DETENER.ps1
.\ESTADO.ps1
.\REGISTROS.ps1
.\PRUEBAS.ps1
.\RESPALDAR.ps1
.\RESTAURAR.ps1
.\VERIFICAR_PAQUETE.ps1
.\COMPROBAR_ENTORNO.ps1
.\DIAGNOSTICO.ps1
```

La aplicación queda disponible únicamente en `http://127.0.0.1:8080`, salvo que
se seleccione otro puerto durante la instalación.

## Lo que Docker evita instalar en Windows

No es necesario instalar directamente:

- .NET SDK o runtime.
- Node.js o npm.
- PostgreSQL.
- Nginx.

Docker descarga y ejecuta las versiones declaradas en los archivos del proyecto.
Sí se requieren Docker Desktop, WSL 2, contenedores Linux, PowerShell y espacio
en disco suficiente.

## Alcance incluido

- Dos cuentas administrativas visibles y auditadas.
- Habilitación y deshabilitación controlada de la cuenta técnica.
- Personas naturales y jurídicas.
- Inmuebles, unidades, propietarios y porcentajes.
- Contratos, partes, fechas, estados y reglas económicas configurables.
- Prevención de contratos vigentes superpuestos.
- Documentos versionados, SHA-256 y validación de formato.
- Cargos, pagos, aplicaciones y saldo reconstruible.
- Mantenimiento básico.
- Búsqueda, panel principal y auditoría.
- Persistencia PostgreSQL 18 mediante volúmenes Docker.
- Respaldo cifrado y restauración.

## Transferencia al computador de la cliente

Hay dos modalidades:

1. **Instalación limpia:** copie el ZIP, ejecute `INSTALAR.ps1` en el computador
   de la cliente y comience con una base vacía.
2. **Transferencia con información de prueba o configuración:** cree un respaldo
   con `RESPALDAR.ps1`, instale el sistema en el segundo equipo y ejecute
   `RESTAURAR.ps1`. La restauración reemplaza la base y los documentos del
   segundo equipo. Las credenciales almacenadas en el respaldo pasan a ser las
   vigentes.

La entrega 1.4 funciona de manera independiente en cada equipo; no sincroniza
ambos computadores ni permite edición simultánea.

## Validación

Primero ejecute:

```powershell
.\VERIFICAR_PAQUETE.ps1
.\PRUEBAS.ps1
```

Después complete `docs\PRUEBAS_MANUALES.md`, cree un respaldo y pruebe una
restauración. La aplicación solo debe considerarse aceptada cuando estas pruebas
terminen correctamente en Windows y la cliente revise los formularios.

## Documentación principal

- `docs/01_brujula_proyecto_inmobiliario_version_1_4.txt`
- `docs/INSTALACION_Y_PRUEBAS_WINDOWS.md`
- `docs/COMPATIBILIDAD_TECNICA.md`
- `docs/ENTORNO_IA_Y_PERSONALIZACION.md`
- `docs/MODELO_DATOS.md`
- `docs/PENDIENTES_PERSONALIZACION.md`
- `docs/PRUEBAS_MANUALES.md`
- `docs/SEGURIDAD.md`
- `docs/RESPALDO_Y_RESTAURACION.md`
- `INFORME_VALIDACION_ESTATICA.txt`

## Estado comprobado de la revisión 1.4.3

Se compiló la aplicación en Docker Desktop para Windows con PostgreSQL 18.
`PRUEBAS.ps1` ejecuta 38 pruebas de backend (unitarias y funcionales), 4 pruebas
de frontend durante la construcción y una prueba de humo HTTP. Las pruebas
funcionales usan `test-db`, una base independiente con almacenamiento temporal;
no utilizan la base operativa.

La inspección visual y la aceptación de todos los formularios con la cliente
siguen siendo etapas distintas. El alcance, las correcciones, las verificaciones
y las funciones aún pendientes están en `docs/REVISION_FUNCIONAL_1_4_3.md`.
La restauración exige confirmación y crea primero una copia del estado actual.
