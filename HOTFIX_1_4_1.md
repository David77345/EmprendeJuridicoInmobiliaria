# Hotfix 1.4.1

## Motivo

La primera compilación real mediante Docker detectó dos errores de C# que no
podían identificarse con la validación estática disponible en el entorno donde
se generó la entrega 1.4.0.

## Correcciones

### 1. `backend/Program.cs`

Antes:

```csharp
builder.Services.Configure<FileOptions>(builder.Configuration.GetSection("Files"));
```

Ahora:

```csharp
builder.Services.Configure<Emprendemos.Services.FileOptions>(
    builder.Configuration.GetSection("Files"));
```

La calificación completa elimina la ambigüedad con `System.IO.FileOptions`,
incorporado por los `implicit usings` de .NET.

### 2. `backend/Services/FileTypeDetector.cs`

Antes:

```csharp
name.StartsWith('/', StringComparison.Ordinal)
```

Ahora:

```csharp
name.StartsWith("/", StringComparison.Ordinal)
```

La sobrecarga que acepta `StringComparison` requiere una cadena, no un carácter.

## Instalación recomendada

1. Conserve cualquier archivo `.env` o respaldo creado con la entrega anterior.
2. Detenga la entrega anterior con `DETENER.ps1`.
3. Descomprima 1.4.1 en una carpeta nueva y local.
4. Ejecute `VERIFICAR_PAQUETE.ps1`.
5. Ejecute `INSTALAR.ps1` para una instalación nueva o configure/restaure el
   respaldo según la documentación.

Como la compilación anterior falló antes de iniciar la aplicación, normalmente
no habrá datos que migrar.

## Validación

El paquete fue revisado estáticamente y su manifiesto SHA-256 fue regenerado.
La compilación real debe confirmarse en Windows ejecutando `PRUEBAS.ps1`, porque
el entorno de generación no dispone de Docker ni del SDK de .NET.
