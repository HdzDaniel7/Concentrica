# Plan de rediseño v2 (rama `rediseno-v2`)

Roles: Haiku lee, Opus decide y verifica, Sonnet programa. Todo informe de agente empieza con «Bonclay»
y cita archivo:línea; Opus comprueba las citas contra el código antes de aceptarlas.

## Decisiones
- La interfaz pasa de 6 paneles acoplables a un flujo guiado: Estudios · 1 Preparar · 2 Medir · 3 Resultados · Tendencia.
- Se retira AvalonDock (peso, chrome ajeno al tema) y Microsoft.Data.Sqlite (sin uso, con vulnerabilidad NU1903).
- El análisis se recalcula solo al editar; nunca se muestra un resultado obsoleto.
- Los archivos datos.json anteriores se siguen abriendo (campos nuevos opcionales).
- ISO 13919-1 sigue PROVISIONAL y no se ofrece en la interfaz.

## Fases
| Fase | Contenido | Estado |
|---|---|---|
| 0 | Auditoría, línea base (83 pruebas), plan | hecho |
| 1 | Núcleo: motor, normas, persistencia, reporte | en curso |
| 2 | Visor de imagen: DPI, memoria, guía de marcas, deshacer | en curso |
| 3 | Diagramas: sección transversal y planta polar en vivo | en curso |
| 4 | Interfaz: navegación, páginas, estilos, atajos, avisos | pendiente |
| 5 | Distribución: lanzador, publicación, release automático | pendiente |
| 6 | Verificación en la app real, README, CLAUDE.md 17-18 | pendiente |
