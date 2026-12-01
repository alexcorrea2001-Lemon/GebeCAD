# Entrega 2a (versión 0.3.0) — Puntos y líneas tipo AccuMark — Diseño

**Fecha:** 2026-12-01 · **Estado:** el usuario pidió empezar con la lista propuesta sin cambios
**Referencia funcional:** herramientas de construcción de AccuMark PDS (menús Punto, Línea, Medir).
Lógica de trabajo similar; aspecto, iconos y textos propios.

## Intención

El usuario, patronista que trabaja con AccuMark, quiere que GEBECAD funcione con las mismas
herramientas. La entrega 2 se divide en 0.3.0 (puntos y líneas) y 0.4.0 (piezas, margen,
piquetes, hilo). Esta es la 0.3.0.

## Objetivos

| Menú | Herramienta | Uso |
|---|---|---|
| Línea | **Curva** | Clic en puntos sucesivos (existentes con imán, o nuevos); Intro, doble clic o clic derecho termina. La curva pasa por todos los puntos. |
| Línea | **Rectángulo** | Esquina con clic (o X, Y) + ancho y alto en cm → 4 puntos y 4 líneas. |
| Línea | **Paralela** | Elegir línea o curva, escribir distancia; el lado lo decide el ratón. Crea una línea del mismo tipo. |
| Línea | **Perpendicular** | Elegir línea y un punto de ella (imán a puntos), escribir longitud; el lado lo decide el ratón. |
| Punto | **Punto en línea** | Elegir línea cerca de un extremo; escribir distancia en cm o porcentaje (%) desde ese extremo, medido a lo largo de la línea. |
| Punto | **Intersección** | Elegir dos líneas; crea un punto en el cruce más cercano al segundo clic. |
| Medir | **Distancia** | Dos clics: distancia, dx y dy en cm. No crea nada. Longitud de líneas y curvas en Propiedades. |

Todas son deshacibles con un solo Ctrl+Z.

## Fuera de 0.3.0

Piezas, margen de costura, piquetes, línea de hilo (0.4.0); escalado (entrega 3); puntos
«pegados» a una línea que la siguen si se modifica (ver decisiones).

## Antiobjetivos

- Longitudes de curva imprecisas: error < 0,01 mm en curvas de patronaje habituales.
- Archivos de la 0.1/0.2 que dejan de abrirse.
- Una herramienta que deja el documento a medias si algo falla.

## Enfoques considerados

| Enfoque | Ventaja | Inconveniente |
|---|---|---|
| **Línea única con lista de puntos y tipo (recta/curva)** (elegido) | Medir, intersecar y hacer paralelas funciona igual para rectas y curvas | Cambia el formato (.gbc v2, con lectura de v1) |
| Entidad de curva separada de la línea recta | Menos cambios en el modelo | Duplica toda la lógica de herramientas |
| Curvas Bézier con tiradores | Control fino de la forma | Más lento de usar; AccuMark trabaja con puntos por los que pasa la curva |

## Diseño

- **Modelo:** `LineEntity(Id, PointIds, Kind)`; recta = 2 puntos, curva ≥ 3. Mover un punto mueve
  las líneas y curvas que lo usan.
- **Curva:** Catmull-Rom centrípeta por los puntos (pasa por todos, sin bucles raros). Para
  medir y dibujar se muestrea en polilínea fina.
- **Geometría** (`Core/Geometry`): longitud, punto a una distancia a lo largo, punto más cercano,
  intersecciones, desplazamiento paralelo. Probada sin interfaz.
- **Un solo comando** `AddGeometryCommand` crea puntos nuevos y líneas (que pueden usar puntos
  existentes o nuevos) de una vez; si algo no es válido no cambia nada.
- **Formato .gbc v2:** `lines: [{ id, kind: "straight"|"curve", points: [ids] }]`. Se siguen
  abriendo los v1 (`start`/`end`); se guarda siempre v2.

## Decisiones de Claude (revisables)

- Los puntos creados en una línea son puntos normales, no quedan atados a ella: si luego mueves
  la línea, el punto no la sigue. AccuMark sí los ata; lo dejamos para una entrega posterior.
- La paralela de una curva desplaza cada punto de la curva por su normal (aproximación habitual;
  en curvas muy cerradas puede deformarse).
- Borrar un punto borra las líneas y curvas que lo usan (como en 0.1).
