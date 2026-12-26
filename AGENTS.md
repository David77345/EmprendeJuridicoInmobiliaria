# Instrucciones para asistentes de IA

Antes de modificar el proyecto, lea en este orden:

1. `README.md`.
2. `docs/01_brujula_proyecto_inmobiliario_version_1_4.txt`.
3. `docs/MODELO_DATOS.md`.
4. `docs/PENDIENTES_PERSONALIZACION.md`.
5. `CHANGELOG.md`.

Reglas obligatorias:

- Mantener React + TypeScript, ASP.NET Core y PostgreSQL 18.
- Mantener los nombres canónicos del dominio.
- No usar datos personales como claves primarias.
- No agregar facturación electrónica ni exponer la aplicación a Internet.
- No crear puertas traseras ni credenciales predeterminadas.
- Todo cambio de esquema va en una migración SQL nueva y acumulativa.
- Toda regla financiera debe tener prueba.
- Los documentos firmados y pagos confirmados no se sobrescriben ni eliminan.
- Actualizar pruebas, documentación y `CHANGELOG.md` en cada entrega.
- Distinguir generación, revisión estática, compilación, prueba automática,
  validación manual y aceptación del cliente.
- Nunca incluir `.env`, respaldos o documentos reales en una respuesta o commit.
