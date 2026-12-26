# Cómo convertir este proyecto en un entorno reutilizable para IA

Una IA produce mejores resultados cuando recibe un entorno estable, verificable
y con decisiones registradas. El objetivo no es guardar un chat enorme, sino
hacer que el repositorio contenga el contexto necesario.

## 1. El repositorio es la fuente de verdad

Mantenga dentro del proyecto:

```text
docs/                  alcance, decisiones y manuales
database/init/         migraciones SQL
backend/                reglas y API
frontend/               interfaz
tests/                  comportamiento esperado
scripts/                forma reproducible de operar
```

No dependa de que la IA recuerde conversaciones anteriores. Antes de pedir una
modificación, suministre los archivos relevantes o un ZIP del repositorio.

## 2. Archivos de contexto recomendados

Para este y futuros proyectos conserve:

- `README.md`: cómo iniciar y qué hace.
- `docs/BRUJULA.txt`: alcance oficial.
- `docs/DECISIONES.md`: decisiones y motivos.
- `docs/CONVENCIONES.md`: nombres, tipos y estructura.
- `docs/PENDIENTES_PERSONALIZACION.md`: lo genérico y lo pendiente.
- `docs/PRUEBAS_MANUALES.md`: aceptación observable.
- `CHANGELOG.md`: cambios de cada entrega.
- `.env.example`: variables sin secretos.

## 3. Prompt base para otra IA

Use una instrucción como esta:

```text
Trabaja sobre el repositorio adjunto. Antes de modificar código, lee README.md,
la brújula oficial, el modelo de datos y los pendientes. Mantén los nombres
canónicos. No cambies el alcance ni agregues dependencias sin registrar la
decisión. Entrega cambios en archivos completos, una migración acumulativa,
pruebas, instrucciones para ejecutar y una lista honesta de lo no validado.
No inventes resultados de compilación: distingue revisión estática, compilación,
prueba automática y prueba manual.
```

## 4. Regla de entrega incremental

Solicite cambios pequeños y verificables:

1. Definir criterio de aceptación.
2. Modificar modelo y migración.
3. Modificar backend.
4. Modificar frontend.
5. Agregar prueba.
6. Ejecutar `test.ps1`.
7. Completar prueba manual.
8. Actualizar documentación y changelog.

Evite pedir «termina todo el software» sin una lista de aceptación.

## 5. Personalización sin romper el núcleo

Los elementos variables deben estar en catálogos, configuración o plantillas,
no repetidos en el código:

- Tipos de contrato.
- Estados permitidos.
- Conceptos de cargo.
- Plantillas de inventario y recibo.
- Reglas de comisión.
- Tasas y vigencias.
- Retención documental.

Cuando una regla sea jurídica o contable, la IA debe implementar el mecanismo,
pero la cliente debe aprobar el valor y el texto.

## 6. Consistencia de nombres

Antes de aceptar código, revise:

- Entidades en PascalCase singular.
- Variables en camelCase.
- Tablas en snake_case plural.
- UUID con sufijo `Id` / `_id`.
- Un concepto tiene un nombre canónico.
- No usar `Tenant` para arrendatario.

Cambiar nombres requiere migración, compatibilidad y actualización documental.

## 7. Cómo evaluar una entrega de IA

Una afirmación como «está listo» debe dividirse:

- Generado: existen archivos.
- Revisado estáticamente: estructura y sintaxis inspeccionadas.
- Compilado: herramientas reales terminaron sin error.
- Probado: pruebas automáticas pasaron.
- Validado: usuario ejecutó procesos manuales.
- Aceptado: cliente confirmó alcance.

Exija siempre esta distinción.

## 8. Control de versiones

Instale Git en el equipo de desarrollo y haga commits por objetivo:

```powershell
git init
git add .
git commit -m "Entrega ejecutable 1.4"
```

Antes de cada cambio de IA cree una rama:

```powershell
git switch -c feature/inventario-personalizado
```

Nunca agregue `.env`, respaldos ni documentos reales al repositorio.

## 9. Entorno reproducible

Docker evita instalar versiones locales distintas. El proyecto fija familias de
versiones en Dockerfiles y Compose. Para máxima reproducibilidad, después de la
primera validación se recomienda fijar cada imagen por versión exacta o digest y
conservar `package-lock.json` generado por Docker/npm.

## 10. Información que debe entregar a una IA

Para una modificación, adjunte:

- ZIP del repositorio actual, no solo fragmentos.
- Resultado de `test.ps1`.
- Logs del error.
- Capturas.
- Datos ficticios que reproduzcan el caso.
- Prioridad.
- Criterio exacto de aceptación.

Elimine datos personales reales antes de compartir archivos con servicios
externos de IA.

## 11. Plantilla de solicitud técnica

```text
Objetivo:
Estado actual:
Comportamiento esperado:
Pasos para reproducir:
Archivos o módulos afectados:
Reglas que no pueden cambiar:
Datos ficticios de prueba:
Criterios de aceptación:
Entregables esperados:
```

## 12. Espacio en disco

Con menos de 50 GB libres:

- No active ClamAV hasta validar el núcleo si el equipo tiene poca RAM/disco.
- Mueva respaldos terminados al disco externo.
- Revise `docker system df`.
- No ejecute `docker system prune --volumes`, porque puede borrar datos.
- Use `docker image prune` solo después de comprender el resultado.
- Conserve al menos un respaldo restaurado antes de limpiar.
