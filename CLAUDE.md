# Contexto de proyecto — Analizador de concentricidad de soldadura

**Para Claude:** este documento es el estado y la especificación del proyecto. Léelo como contexto.
No re-expliques lo ya decidido; continúa desde la sección "17. Estado actual". Si propones cambios,
preséntalos como ajustes puntuales a la sección correspondiente. Respuestas concisas.
Al cerrar cada sesión, entrega una versión actualizada de las secciones 17 y 18.

## 1. Objetivo
App de escritorio local y AUTÓNOMA que, a partir de mediciones metalográficas de soldaduras (láser; circular o
lineal), evalúa centrado/concentricidad y penetración contra una norma, marca en 3D lo fuera de especificación,
y recomienda el ajuste de robot (X/Y para centrado, Z para enfoque) o avisa cuándo solo queda ajuste mecánico.
La captura y la visualización de imágenes ocurren DENTRO de la app; no depende de Excel ni de otros programas en
tiempo de ejecución (aunque sus salidas se puedan revisar en otros programas).

## 2. Decisiones cerradas
- Plataforma: escritorio local Windows (web descartada por ahora).
- Stack: C# / .NET (LTS vigente) + WPF (MVVM) + Helix Toolkit (3D) + Math.NET Numerics.
- Distribución: publish self-contained, instalador único.
- Arquitectura: núcleo de cálculo separado de UI y de 3D.
- App AUTÓNOMA: todos los datos se capturan dentro del programa. SIN importación de Excel.
- Persistencia: historial en CARPETAS LOCALES elegidas por el usuario; datos por estudio en JSON.
  Sin base de datos.
- Captura flexible: medición en pantalla OPCIONAL; el técnico puede solo anotar medidas hechas en el microscopio.
- Primer caso completo: soldadura láser, ISO 13919-1:2019, nivel B. Otros procesos/normas = costuras a rellenar después.

## 3. Hechos del dominio (no re-derivar)
- Datos desde imagen de microscopio Nikon (escala px→mm calibrada; las imágenes se ven y se pueden medir dentro de la app).
- Muestreo destructivo: un corte = un plano angular.
- Modelo de referencia base (el usado): datum = cara plana externa perpendicular a la dirección de medición.
  distanciaBordeCercano = datum→borde más cercano del cordón; distanciaBordeLejano = datum→borde más lejano.
  anchoCordon = distanciaBordeLejano − distanciaBordeCercano;
  posicionCentral = (distanciaBordeCercano + distanciaBordeLejano)/2.
- Preparación: solo "pulida + atacada con ácido" es metrológica. Sin atacar / mal pulida / sin pulir = no confiable
  para ubicar límites de fusión.
- Proceso real: la pieza gira sobre un motor (fuente de runout); el robot Fanuc queda fijo durante la soldadura.
  Ajustes finos normalmente en Y (perpendicular a la cara); X/Y para centrado; Z para enfoque/penetración.
  El proyecto compensa el error mecánico que se acumula entre ajustes.

## 4. Modelos de referencia (seleccionables por perfil)
1. Datum plano externo (base).  2. Radial desde centro/eje.  3. Dos features / línea base.
4. Contorno de pieza.  5. Solo geometría del cordón.
Cada modelo declara: medidas crudas que pide + fórmulas para anchoCordon / posicionCentral / profundidad / posición.

## 5. Motor de análisis (dos ejes)
- Radial (en el plano) → ajuste X/Y. Ajustar radioLineaCentral(angulo) a serie de Fourier:
  radioMedio + a·cos + b·sin + armónicos superiores.
  1er armónico (a,b) = descentrado (corregible con robot; ajuste ≈ −a, −b → ajusteX / ajusteY).
  2º = ovalidad. 3º+ = vibración/ondulación. Solo el 1ero se corrige con offset; el resto = mecánico.
- Profundidad (axial) → ajusteZ/enfoque. profundidadMedia vs profundidadObjetivo = corrección de foco
  (dirección por defecto; magnitud = coeficiente OPCIONAL aprendido por perfil de datos históricos,
  NO hardcodear: depende de potencia y materiales). 1er armónico de profundidad = cabeceo / runout axial.
- Estadística: media ± σ de profundidad y ancho; runout/TIR; desviación por muestra;
  puntoMasSensible = mayor desviación NORMALIZADA a su tolerancia; opcional Cp/Cpk.
- fraccionCorregible = porción del runout que es 1er armónico. Bajo umbral → recomendar ajuste mecánico.
- Lineal: regresión de posicionCentral a lo largo del largo (pendiente = deriva; ordenada = desplazamiento medio).

## 6. Muestreo
- Default: 4 muestras simétricas con referencia a 0°.
- Configurable: cantidad; simétrico por ángulo / por distancia / posiciones personalizadas. Huecos → interpolación.
- Resolución honesta: para resolver k armónicos se necesitan ≥ 2k+1 muestras. 4 → centrado sí, óvalo no;
  8 → hasta ~3er armónico. El programa avisa el límite según N.
- Registro angular: modo CON marca física de 0° (da ajusteX, ajusteY exactos vía calibración a ejes Fanuc)
  vs SIN marca (magnitud y separación descentrado/óvalo válidas; dirección no). Recomendado: poner marca de 0°.

## 7. Calidad de medición (por muestra)
- Metrológica (baquelita pulida+atacada, corte perpendicular verificado): permite recomendar ajustes finos de robot.
- Indicativa (montaje rápido/plastilina, posible cabeceo): ensanchar incertidumbre; solo veredicto
  pasa/no pasa/revisar; NO ajuste fino.
- Corrección de inclinación: giro en el plano de la imagen = inofensivo (rotar marco de medición);
  cabeceo fuera de plano = alarga por 1/cos θ y desenfoca (el desenfoque permite estimar θ).
  Mejor práctica: nivelar el montaje o medir una feature de dimensión conocida para sacar θ.

## 8. Motor de normas (declarativo)
- Reglas en JSON/YAML: { tipo soldadura, defecto, nivel B/C/D, fórmula del límite en función del espesor }.
- Cada norma/opción lleva una etiqueta breve de caso de uso visible en la UI.
- VERIFICAR los valores contra la edición oficial antes de producción; guardar sello norma/edición/fecha en cada perfil.
- Guardar siempre dato crudo y dato corregido por separado (trazabilidad).
- Referencias: ISO 13919-1:2019 = láser y haz de electrones en acero/níquel/titanio, examen visual/dimensional,
  nivel B = más exigente. Arco → ISO 5817. NOM-027-STPS-2008 = seguridad/higiene, NO criterios de imperfección.
  En México la aceptación suele venir de NMX de producto o de normas internacionales adoptadas por contrato.

## 9. Visor de imágenes y modos de captura
- modoCaptura (por estudio o por muestra), a elección del técnico:
  · AnotacionDirecta: mide en el microscopio y solo escribe los números (más rápido). NO requiere imagen ni escala.
  · MedicionEnPantalla (OPCIONAL): clic sobre la imagen para marcar datum y bordes → calcula
    distanciaBordeCercano, distanciaBordeLejano y profundidad con la escala.
- Visor: elegir carpeta de imágenes; tira de miniaturas con nombres de archivo; navegación con botones,
  flechas del teclado y clic. Formatos: los de `BuscadorImagenes` (PNG, JPG, TIFF, BMP, GIF, WebP, HEIC…). Lienzo grande con zoom (rueda), pan y ajustar-a-ventana / 1:1.
- Especificaciones de microscopio guardables (perfilMicroscopio + objetivo → escalaMmPorPixel) para no recalibrar;
  también leer metadatos de la imagen cuando existan, o escribir mm/píxel a mano.
- En MedicionEnPantalla: guardar coordenadas en píxeles de las marcas (auditable/reproducible) y un overlay junto a la cruda.
- Cada muestra puede (no debe) ligarse a una imagen (ruta relativa dentro de la carpeta del estudio).

## 10. Gestión de archivos e historial (carpetas, elegidas por el usuario)
- El usuario elige la carpeta raíz del historial, la del estudio y la de imágenes. Sin rutas fijas.
  Puede apuntar a una carpeta existente de imágenes del microscopio, recorrerlas y llenar los datos desde ahí.
- Esquema de carpetas (CERRADO):
    <Raíz>/ <idPieza>/ Puesta<numeroPuesta>_<AAAA-MM-DD>/ { datos.json, imagenes/, overlays/, reporte.pdf }
  · fecha AAAA-MM-DD (ordena sola); numeroPuesta único por pieza → sin colisiones.
  · zonaPieza NO va en el nombre de carpeta: vive en datos.json (nombres cortos y estables).
  · la app genera el nombre automáticamente; nombres de archivo saneados (sin caracteres inválidos).
- Un estudio = una puesta = una carpeta autocontenida. Varias puestas de la misma pieza = carpetas hermanas bajo idPieza.
- Historial = navegar carpetas; panel de estudios pasados, abribles y buscables/filtrables por idPieza / puesta / fecha / zonaPieza
  (el navegador lee datos.json para mostrar zona).
- Compartir = copiar o comprimir la carpeta del estudio.
- Renombrado SEGURO desde la app (archivos, estudios, perfiles): si algo está referenciado, actualizar la
  referencia o avisar antes de romper el vínculo. Autoguardado / borrador para no perder la captura.

## 11. Identificación: pieza, puesta, muestra
- idPieza: identifica la pieza física; PUEDE repetirse entre estudios.
- numeroPuesta: distingue cada corrida/puesta de soldadura sobre la misma pieza. (idPieza + numeroPuesta + fecha = identidad del estudio.)
- Por muestra: numeroMuestra (secuencial), orden (cuál sigue a cuál; reordenable), anguloOPosicion.
- zonaPieza: etiqueta legible de en qué parte física de la pieza está la soldadura (cara, brida, cordón A/B…),
  independiente del ángulo. Funcionamiento:
  · Catálogo por perfil (desplegable) + texto libre; una zona nueva se puede guardar al catálogo.
  · Se define a nivel ESTUDIO y las muestras la HEREDAN; se puede sobrescribir por muestra si aplica.
  · Uso: filtrar/agrupar el historial por zona, comparar deriva por zona, dar contexto en el reporte.

## 12. Accesibilidad y UX
- Navegación por teclado completa (tab entre campos; flechas entre imágenes/muestras; atajos siguiente/anterior).
- Validación en vivo: marcar valores fuera de rango mientras se escribe.
- Plantillas de captura: el perfil define qué campos pedir; el formulario se genera solo.
- Recordar el último modoCaptura y la última carpeta usada.
- Tema claro/oscuro; opción de fuente grande.
- Exportar reporte a PDF y datos a CSV/JSON (solo SALIDA, nunca como entrada/dependencia).
- Vista de comparación: superponer estudio actual vs previo (misma pieza, otra puesta) para ver deriva.
- Undo/redo en las mediciones sobre imagen.

## 13. Arquitectura en capas
- Núcleo (C# puro): modelo de datos, geometría, modelos de referencia, motor de análisis, motor de normas. Testeable.
- Visualización 3D: Helix Toolkit; malla construida UNA vez, re-render solo al cambiar datos; pestaña propia
  ampliable en Resultados; rojo = fuera de spec; línea guía de concentricidad + vector de ajuste recomendado.
- Visor de imágenes: lienzo zoomable/paneable + tira de miniaturas + herramientas de medición sobre imagen (opcional).
- UI: WPF (MVVM), flujo guiado por páginas: Estudios, Preparar, Medir, Resultados, Tendencia.
- Persistencia: carpetas locales + JSON por estudio. Exportación PDF/CSV/JSON.

## 14. Nomenclatura (nombres de variables; en código C# = PascalCase)
- distanciaBordeCercano (antes dist_1) · distanciaBordeLejano (antes dist_2) · profundidad (antes depths/depth)
- anchoCordon = lejano − cercano · posicionCentral = (cercano + lejano)/2 · radioLineaCentral = posicionCentral en circular
- anguloOPosicion (antes angles / x lineal) · puntosInterpolacion (antes N_SMOOTH)
- radioObjetivo (antes goal) · profundidadObjetivo (antes Dgoal) · espesor (antes t)
- radioMedio (r0) · descentradoX, descentradoY (a,b) · ovalidad (2º armónico) · runout · fraccionCorregible
- ajusteX, ajusteY, ajusteZ · escalaMmPorPixel · perfilMicroscopio · objetivo · modoCaptura

## 15. Modelo de datos (resumen)
- PerfilSoldadura { nombre; tipo (lineal/circular); modeloReferencia; geometríaObjetivo (radioObjetivo/diámetro,
  profundidadObjetivo, anchoObjetivo, espesor); norma+nivel; configMuestreo; camposCaptura; zonasCatalogo[]; coefFocoZ opcional }.
- Estudio { idPieza; numeroPuesta; fecha; carpeta; perfil; zonaPieza (default del estudio); muestras[];
  resultados (armónicos, estadística, veredictos); recomendación (ajusteX, ajusteY, ajusteZ); calidadGlobal }.
- Muestra { numeroMuestra; orden; anguloOPosicion; zonaPieza (hereda del estudio, override opcional); distanciaBordeCercano;
  distanciaBordeLejano; profundidad; calidadMedicion; modoCaptura; imagen (ruta relativa, opcional);
  escalaMmPorPixel; coordenadasPixeles; overlay }.

## 16. Fases
1. Núcleo: modelo de datos + motor de análisis (con datos de prueba).
2. Captura: formulario de muestras (AnotacionDirecta) + identidad pieza/puesta/muestra + historial en carpetas.
3. Visor de imágenes + MedicionEnPantalla (opcional) + specs de microscopio.
4. Motor de normas (cargar ISO 13919-1 verificada).
5. 3D con marcado en rojo + guía de concentricidad.
6. UI integrada (flujo guiado, resumen, comparación).
7. Reporte exportable (PDF) + export CSV/JSON.
8. Histórico y tendencia de runout (predicción de cuándo tocará ajuste mecánico).

## 17. Estado actual
- Versión 2.0.0 (rediseño v2). Solución Soldadura.slnx: Soldadura.Core, Soldadura.App (WPF, MVVM Toolkit,
  HelixToolkit.Wpf), Soldadura.Tests (138 pruebas), Soldadura.App.Tests (59). Build sin advertencias.
- AvalonDock y Sqlite RETIRADOS. La interfaz es un flujo guiado, no paneles acoplables (sustituye lo dicho en 13).

### Núcleo (Soldadura.Core)
- `Estudio` guarda instantánea completa: Tipo, ModeloReferencia, TieneMarcaCero, Ejes, CoefFocoZ (null = estudio
  antiguo, se usan valores por defecto). `Estudio.ConstruirPerfil()` es la única vía hacia `MotorAnalisis`.
- `EjesRobot`: nombres, AnguloGrados (horario) y YAntihorario. `AEjesRobot` es la ÚNICA rotación a ejes del robot.
- `FraccionCorregible` = energía 1er armónico / (energía armónicos + 2·SSE/n): incluye el residuo, así que con 4
  cortes un óvalo ya no aparece como corregible. K depende de ángulos DISTINTOS; con menos de 3, `CentradoNoResuelto`.
- `AjusteRecomendado`: motivos por los que no se da ajuste X/Y; lo comparten pantalla y PDF.
- `MotorNormas`: sin reglas evaluadas => Revisar (nunca Pasa); expone ReglasNoEvaluadas; severidad correcta en mínimos.
- `EstudioRepositorio`: escritura atómica (`ArchivoSeguro`), imágenes homónimas sin pisarse, ExisteOtroEstudio,
  SiguientePuesta, CarpetasIlegibles, listado con caché que lee solo campos de resumen.
- Aprendizaje foco↔Z con 2 puestas = preliminar (R² null). Tendencia: no proyecta más de 1000 puestas.

### Interfaz (Soldadura.App)
- `Paginas/`: Estudios, Preparar, Medir (Tabla | Imagen), Resultados (Planta | 3D), Tendencia, Herramientas. Se crean al visitarlas.
- `MainViewModel` en parciales por tema: Estudio, Muestras, Analisis, Perfiles, Historial, Exportar, Interfaz, Diagramas.
  Análisis automático (300 ms); nunca se muestran resultados obsoletos. `ResultadosViewModel` estructurado.
- Cambios sin guardar con confirmación; borrador de recuperación en %LOCALAPPDATA%\Concentrica\borrador.json;
  errores en errores.log. Diálogos tras `IDialogos` (inyectable en pruebas).
- `Controls/Diagramas/`: DiagramaSeccion, DiagramaPolar, DiagramaLineal, BarraCriterio, GraficoTendencia (OnRender).
  Convención: 0° arriba, ángulos en sentido horario, X analítico a 0°, Y analítico a 90°.
- Visor: el lienzo trabaja en píxeles reales sea cual sea el DPI; miniaturas asíncronas; deshacer; arrastrar marcas;
  calibración con dos clics; aviso de escala sin confirmar.
- Abrir imágenes: `BuscadorImagenes` (formatos, subcarpetas, carpeta gemela Desktop / OneDrive\Desktop). La escala Nikon
  de los metadatos (`LectorMetadatos`) se ofrece, nunca se aplica sola.
- `DiagramaMarcas`: ejemplo de dónde van las 8 marcas (guía pequeña sobre la foto y vista ampliada). Los bordes se marcan en
  la parte angosta del cordón, como en las fotos reales del usuario.
- Página Herramientas (comparar puestas, Cp/Cpk, inclinación, estimar entre cortes): solo informa; cálculo en
  `Soldadura.Core/Herramientas`. Renombrado seguro de estudios y plantillas; tamaño de texto en tres pasos.
- Colores solo por claves de `Temas/`; plantillas en `Estilos/Controles.xaml`.

### Distribución
- `Ejecutar-Concentrica.bat` (abre o prepara), `Crear-ejecutable.bat`, `publish.ps1 -Zip`, `distribucion/` (instalador
  por usuario), `.github/workflows/` (CI y release por etiqueta v*). Exe sin compresión interna: menos memoria.

## 18. Pendientes / preguntas abiertas
- CONFIRMAR sentido del eje Y del robot. El diagrama anterior dibujaba Y antihorario respecto a X y la fórmula usaba
  horario. Se conservó la fórmula (YAntihorario=false) y ahora es opción en Preparar > Ejes del robot.
- MEDICIONES ANTIGUAS: estudios medidos en pantalla con imágenes de DPI distinto de 96 guardaron mm y coordenadas con
  factor 96/DPI. No se migran; hay que volver a medirlos.
- LINEAL: AjusteY = −ordenada equivale a la distancia al datum en x=0, no a un offset respecto a una posición objetivo.
  Falta decidir si se agrega posición objetivo y si se corrige con el valor medio del trayecto.
- NORMA PUBLICADA: ISO 13919-1:2019 sigue PROVISIONAL (Verificada=false) y no se ofrece en la interfaz.
- El ejecutable no está firmado: Windows SmartScreen puede avisar.
- MUESTRA CON ÁNGULO EN EL NOMBRE: los archivos reales se llaman p. ej. `..._EXT90.jpg` / `..._INT90.jpg`. Falta decidir
  si se propone el ángulo (y la zona EXT/INT) a partir del nombre.
- CI: ci.yml y release.yml corren la solución completa (núcleo e interfaz).

## 19. Comandos (comprobados salvo donde se indica)
- Compilar: `dotnet build Soldadura.slnx`
- Probar: `dotnet test Soldadura.slnx`
- Publicar: `./publish.ps1 -Zip` (exe y ZIP en publish/, ignorada por git)
- Ejecutar desde el código: `dotnet run --project Soldadura.App/Soldadura.App.csproj` (según README, sin comprobar)
- No hay linter. `dotnet format --verify-no-changes` falla hoy: no usarlo como criterio.

## 20. Reglas
- Usuarios: todos (metalografía, soldadura, ingeniería). Textos claros, sin suponer conocimientos de análisis.
- Código, comentarios y UI en español. Los .bat y publish.ps1, solo ASCII.
- Escribir JSON con `ArchivoSeguro`; rotar a ejes del robot solo con `EjesRobot.AEjesRobot`.
- Diálogos nuevos por `IDialogos`. Colores de UI por clave de `Temas/`, en claro y oscuro (sin colores de empresa por ahora).
- Colores fijos solo en 3D, overlay PNG y marcas sobre la imagen.

## 21. No tocar sin avisar
- Nombres de campo de datos.json: los estudios guardados deben seguir abriendo.
- Signos y convención de ángulos del ajuste X/Y: mueven un robot real.
- `iso-13919-1-2019.provisional.json`: no marcar Verificada=true sin la edición oficial.
- `%LOCALAPPDATA%\Concentrica` y el historial del usuario: las pruebas usan carpetas temporales.

## 22. Terminado significa
- Build sin advertencias, todas las pruebas verdes y prueba nueva por cada error corregido.
- Cambio visual: captura revisada en claro y oscuro, a 1360x820 y 1024x640.

## 23. Decisiones
- 2026-12-25: flujo guiado en vez de AvalonDock; orden de trabajo claro y tema coherente.
- 2026-12-25: fuera SQLite; no se usaba y tenía una vulnerabilidad.
- 2026-12-25: exe sin compresión interna; menos memoria a cambio de más disco.
