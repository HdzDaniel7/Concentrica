# Concéntrica

> Analizador de concentricidad de soldadura

Aplicación de escritorio **local y autónoma** para Windows que, a partir de mediciones
metalográficas de soldaduras láser (circulares o lineales), evalúa **centrado/concentricidad** y
**penetración** contra una norma, marca en **3D** lo que queda fuera de especificación y recomienda
el **ajuste del robot** (X/Y para centrado, Z para enfoque/penetración) — o avisa cuándo solo queda
ajuste mecánico.

Toda la captura y la visualización ocurren dentro del programa: **no depende de Excel ni de internet**.

---

## Inicio rápido (para usar la app, sin programar)

**Opción A: descargar.** En [Releases](https://github.com/HdzDaniel7/Concentrica/releases), si hay una
versión publicada:

1. Baja el ZIP `Concentrica-<versión>-win-x64.zip` y descomprímelo.
2. Doble clic en **`Instalar.bat`**. No pide permisos de administrador y crea accesos en el escritorio
   y en el menú Inicio. Si prefieres no instalar, abre `Concentrica.exe` directamente.

**Opción B: desde el código descargado.** Instala una vez el
[SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) y haz doble clic en
**`Ejecutar-Concentrica.bat`**. La primera vez prepara el programa; después abre directamente.

La app abre con una bienvenida: elige dónde guardar o pulsa **Ver un ejemplo**. Con **F1** tienes la ayuda.

---

## Contenido

- [Vista previa](#vista-previa)
- [Características](#características)
- [Stack técnico](#stack-técnico)
- [Estructura del proyecto](#estructura-del-proyecto)
- [Requisitos](#requisitos)
- [Compilar y ejecutar desde el código](#compilar-y-ejecutar-desde-el-código)
- [Generar el ejecutable](#generar-el-ejecutable)
- [Flujo de uso](#flujo-de-uso)
- [Esquema de datos en disco](#esquema-de-datos-en-disco)
- [Pruebas](#pruebas)
- [Estado y hoja de ruta](#estado-y-hoja-de-ruta)
- [Licencias de terceros](#licencias-de-terceros)

---

## Vista previa

| Preparar | Medir |
|---|---|
| ![Preparar](docs/img/app-preparar.png) | ![Medir en tabla](docs/img/app-medir.png) |
| **Medir sobre la imagen** | **Resultados** |
| ![Medir sobre imagen](docs/img/app-imagen.png) | ![Resultados](docs/img/app-resultados.png) |

Capturas con datos sintéticos.

---

## Características

- **Motor de análisis** (núcleo puro, sin UI):
  - Ajuste de Fourier por mínimos cuadrados del radio de la línea central → separa
    **descentrado** (1er armónico, corregible con offset de robot) de **ovalidad/vibración**
    (armónicos superiores, error mecánico). Honra el límite de resolución según el nº de muestras.
  - Estadística de profundidad y ancho (media ± σ, rango), **runout/TIR**, punto más sensible.
  - **Recomendación X/Y/Z** del robot, con rotación al marco de coordenadas físico del robot.
  - **Aprendizaje del coeficiente foco↔Z** por regresión del histórico (profundidad media vs. Z aplicado).
  - **Tendencia de runout** entre puestas con proyección de cuándo se superará el límite.
- **Motor de normas declarativo** (reglas en función del espesor) + criterio interno del usuario
  (piso/techo de penetración, descentrado, runout, ancho, exceso de cordón) con veredicto
  PASA / REVISAR / NO PASA.
- **Modelos de referencia** seleccionables (datum plano externo, radial desde el eje, dos features,
  contorno de pieza, solo geometría del cordón). El modelo «solo cordón» desactiva el análisis de
  centrado por no tener datum externo.
- **Visor de imágenes** con zoom/pan, calibración px→mm y medición sobre la imagen (8 marcas) con
  generación de _overlay_.
- **Vista 3D** (Helix Toolkit): nuggets de soldadura coloreados por semáforo de penetración, cúpula
  de corona, anillo de referencia, centros ideal/real y vector de ajuste X/Y.
- **Formatos de imagen**: PNG, JPG, TIFF, BMP, GIF y JPEG XR; WebP, HEIC y AVIF con las extensiones de Windows.
  Si la imagen trae la escala del microscopio Nikon, la ofrece con un clic.
- **Herramientas** opcionales: comparar puestas, Cp/Cpk, corrección por inclinación y estimación entre cortes.
- **Historial en carpetas locales** elegidas por el usuario (JSON por estudio), con búsqueda/filtrado.
- **Exportación** a PDF (reporte completo con vista 3D y overlays incrustados), CSV y JSON.
- **Tema claro/oscuro** conmutable en caliente.

<p align="center">
  <img src="docs/img/reporte-pagina-3.png" width="420" alt="Medición calibrada contra microscopios Nikon"/>
  <img src="docs/img/reporte-pagina-4.png" width="420" alt="Se observa la variación que genera excentricidad contra los resultados ideales"/>
</p>

## Stack técnico

- **C# / .NET 10** (LTS) — Windows.
- **WPF (MVVM)** con [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet).
- **[HelixToolkit.Wpf](https://github.com/helix-toolkit/helix-toolkit)** para el 3D.
- **[Math.NET Numerics](https://numerics.mathdotnet.com/)** para el ajuste armónico.
- **[QuestPDF](https://www.questpdf.com/)** (Community) para el reporte PDF.
- **xUnit** para las pruebas.

## Estructura del proyecto

```
soldadura-analyzer/
├─ Soldadura.Core/      Núcleo puro y testeable (sin dependencias de UI)
│  ├─ Modelo/           Entidades de dominio (Estudio, Muestra, PerfilSoldadura, ...)
│  ├─ Analisis/         Motor de análisis (Fourier, estadística, tendencia, foco↔Z)
│  ├─ Normas/           Motor de normas declarativo
│  ├─ Imagen/           Medición sobre imagen (px→mm)
│  └─ Persistencia/     Repositorios JSON, export CSV/PDF
├─ Soldadura.App/       Aplicación WPF (MVVM)
│  ├─ ViewModels/       MainViewModel y sub-VMs
│  ├─ Paginas/          Estudios, Preparar, Medir, Resultados, Tendencia
│  ├─ Controls/         Visor de imagen, vista 3D, diagramas
│  ├─ Estilos/          Plantillas de botones, campos, tablas...
│  ├─ Visor3D/          Construcción de la escena 3D
│  ├─ Converters/       IValueConverter / ValidationRule
│  └─ Temas/            Diccionarios de color claro/oscuro
├─ Soldadura.Tests/     Pruebas del núcleo (xUnit)
├─ Soldadura.App.Tests/ Pruebas de la lógica de interfaz
├─ distribucion/        Instalador por usuario que va en el ZIP
├─ publish.ps1          Script de publicación del ejecutable
└─ Soldadura.slnx       Solución
```

## Requisitos

- **Windows 10/11 (x64)**.
- Para **compilar**: [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Para **ejecutar el publicado**: nada — el ejecutable es _self-contained_ (incluye el runtime).

## Compilar y ejecutar desde el código

```powershell
# Restaurar y compilar la solución
dotnet build Soldadura.slnx

# Ejecutar la aplicación
dotnet run --project Soldadura.App/Soldadura.App.csproj
```

## Generar el ejecutable

```powershell
./publish.ps1        # publish/Concentrica.exe (unos 165 MB, incluye .NET)
./publish.ps1 -Zip   # además, el ZIP para compartir (unos 70 MB)
```

`Crear-ejecutable.bat` hace lo segundo con doble clic. Para publicar una versión en GitHub, sube una
etiqueta (`git tag v2.0.0`, `git push origin v2.0.0`): el flujo `release.yml` prueba, compila y adjunta el ZIP.

## Flujo de uso

1. **Estudios**: elige la carpeta del historial (se recuerda), abre un estudio o crea uno.
2. **Preparar**: pieza, puesta, geometría y criterios. El dibujo resalta qué significa cada campo.
   Puedes guardar todo como plantilla.
3. **Medir**: escribe los cortes en la tabla, pégalos, o márcalos sobre la imagen del microscopio.
4. **Resultados**: veredicto, ajuste X/Y/Z, criterios, planta y 3D. Se recalcula solo al editar.
5. **Guardar** y **Exportar** a PDF, CSV o JSON.
6. **Tendencia**: runout entre puestas de la misma pieza. Si anotas el ajuste Z aplicado en cada puesta,
   la app aprende el coeficiente foco↔Z.

Atajos: Ctrl+N nuevo, Ctrl+S guardar, Ctrl+P PDF, Ctrl+1/2/3 pasos, F5 analizar, F1 ayuda.

## Esquema de datos en disco

Cada estudio es una carpeta autocontenida bajo la raíz elegida:

```
<Raíz>/
└─ <idPieza>/
   └─ Puesta<n>_<AAAA-MM-DD>/
      ├─ datos.json     Estudio + muestras + resultados
      ├─ imagenes/      Imágenes del microscopio (copiadas)
      ├─ overlays/      Overlays de medición generados
      └─ reporte.pdf    (al exportar)
```

Los perfiles reutilizables se guardan en `<Raíz>/perfiles-soldadura/<slug>.json`.

## Pruebas

```powershell
dotnet test Soldadura.slnx
```

El núcleo está cubierto por pruebas unitarias (ajuste armónico, estadística, motor de análisis y de
normas, persistencia, medición sobre imagen, tendencia y aprendizaje de foco↔Z).

## Estado y hoja de ruta

Funcional de extremo a extremo: captura → análisis → 3D → historial → reporte. Pendiente principal:

- **Norma publicada**: el _ruleset_ embebido de ISO 13919-1:2019 es **provisional** (sin verificar
  contra la edición oficial). El criterio interno del usuario sí es plenamente funcional.
- Validar la convención de ejes para soldadura lineal y, opcionalmente, campos de captura distintos
  según el modelo de referencia.

## Licencias de terceros

QuestPDF se usa bajo su **licencia Community** (gratuita para organizaciones por debajo del umbral
de ingresos definido por QuestPDF). Verifica que tu uso cumpla esa licencia antes de un despliegue comercial.
