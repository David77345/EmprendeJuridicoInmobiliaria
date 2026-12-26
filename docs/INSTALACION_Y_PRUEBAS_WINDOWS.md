# Instalación, pruebas y transferencia en Windows

## Requisitos

- Windows 10/11 de 64 bits compatible con Docker Desktop.
- Docker Desktop abierto y configurado para contenedores Linux con WSL 2.
- WSL actualizado.
- Virtualización habilitada.
- 8 GB de RAM como mínimo; 16 GB resulta más cómodo con ClamAV.
- PowerShell 5.1 o superior.
- Navegador moderno.
- Al menos 10 GB libres para la primera prueba.

Con menos de 50 GB libres, mantenga ClamAV desactivado durante la primera
validación y traslade los respaldos terminados al disco externo.

No instale .NET, Node.js ni PostgreSQL directamente: Docker los incorpora.

## Comprobación previa

```powershell
wsl --version
wsl --status
docker version
docker compose version
docker info --format '{{.OSType}}'
```

El último comando debe indicar `linux`.

## Instalación inicial

```powershell
cd C:\Emprendemos\gestor_emprendemos_v1_4
Set-ExecutionPolicy -Scope Process Bypass
.\VERIFICAR_PAQUETE.ps1
.\INSTALAR.ps1
```

También puede usar `INSTALAR_Y_EJECUTAR.cmd`.

El asistente solicita:

- Puerto local, normalmente 8080.
- Usuario y contraseña de SystemAdministrator.
- Usuario y contraseña de DeveloperAdministrator.
- Activación opcional de ClamAV.
- Ruta del disco externo para copias.

No cierre Docker Desktop durante la construcción inicial. La descarga de las
imágenes puede tardar según la conexión.

## Pruebas automáticas

```powershell
.\PRUEBAS.ps1
```

El script:

1. Construye backend, frontend y proyecto de pruebas.
2. Ejecuta las pruebas unitarias de .NET dentro de Docker.
3. Levanta PostgreSQL, API y frontend.
4. Comprueba `/api/health`.
5. Comprueba HTTP 200 en la aplicación.

Un resultado correcto no reemplaza las pruebas de formularios.

## Pruebas manuales

Abra `docs\PRUEBAS_MANUALES.md` y marque cada caso. Use datos ficticios durante
la primera revisión. Priorice:

- Inicio y cierre de sesión.
- Cuenta técnica habilitada y deshabilitada.
- Creación de persona, inmueble, unidad y propietarios.
- Contrato, partes y cambio de estados.
- Rechazo de contratos activos superpuestos.
- Documento válido e intento de archivo peligroso.
- Cargo, pago parcial, aplicación y saldo.
- Archivo histórico.
- Respaldo y restauración.

## Diagnóstico

```powershell
.\ESTADO.ps1
.\REGISTROS.ps1
```

Para guardar los registros sin seguimiento interactivo:

```powershell
docker compose --profile antivirus logs --no-color --tail 500 > logs_entrega.txt
```

Incluya `logs_entrega.txt`, el paso realizado y una captura al reportar un fallo.
No incluya `.env`, contraseñas ni documentos reales.

## Transferir a la cliente sin datos

1. Copie el ZIP original al segundo computador.
2. Descomprima en una carpeta local.
3. Ejecute `INSTALAR.ps1`.
4. Cree cuentas y contraseñas propias de la cliente.
5. Ejecute `PRUEBAS.ps1`.

## Transferir a la cliente con la información del primer equipo

En el primer computador:

```powershell
.\RESPALDAR.ps1
```

Copie el archivo `.esjbkp` al disco externo. En el computador de la cliente:

1. Instale el sistema normalmente.
2. Ejecute `RESTAURAR.ps1`.
3. Seleccione el archivo y escriba la contraseña del respaldo.
4. Inicie sesión con las credenciales contenidas en la base restaurada.
5. Cambie las contraseñas que deban quedar bajo control de la cliente.
6. Ejecute `PRUEBAS.ps1` y la lista manual prioritaria.

La versión 1.4 no sincroniza equipos. Después de entregar, debe definirse cuál
es el equipo oficial para evitar bases divergentes.

## Actualizaciones futuras

Antes de actualizar:

```powershell
.\RESPALDAR.ps1
```

Después sustituya el código, conserve `.env` y ejecute:

```powershell
docker compose build --pull
.\INICIAR.ps1
.\PRUEBAS.ps1
```

Las migraciones nuevas deben agregarse como archivos SQL acumulativos; no se
debe modificar una migración que ya se ejecutó en producción.

## Informe de diagnóstico compartible

Cuando ocurra un fallo, ejecute:

```powershell
.\DIAGNOSTICO.ps1
```

El script crea `diagnostico_FECHA_HORA.txt` con versiones, estado de Docker,
uso de disco, contenedores y registros recientes. No incorpora el contenido de
`.env` ni documentos cargados. Revise el archivo antes de compartirlo.


## Registrar las versiones aceptadas

Después de una prueba correcta, ejecute:

```powershell
.\REGISTRAR_VERSIONES.ps1
```

Conserve el archivo `versiones_docker_FECHA_HORA.txt` junto al acta de prueba.
Este registra identificadores y digests de las imágenes realmente descargadas.
