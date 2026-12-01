# Entrega 2b (versión 0.4.0) — Piezas — Diseño

**Fecha:** 2026-12-01 · **Estado:** el usuario pidió seguir con la siguiente versión de la lista acordada
**Referencia funcional:** AccuMark PDS (crear pieza por trazado, margen de costura por línea,
piquetes, línea de hilo). Aspecto, iconos y textos propios.

## Intención

Pasar de líneas de construcción a **piezas de patrón** como en AccuMark: un contorno cerrado con
nombre, línea de costura, línea de corte con margen, piquetes y línea de hilo.

## Objetivos

| Menú Pieza | Uso |
|---|---|
| **Crear pieza** | Clic en las líneas del contorno, en cualquier orden; Intro (o clic derecho) para terminar. Deben cerrar un contorno unido por puntos. Se crea con margen 1 cm y una línea de hilo vertical por el centro. |
| **Margen de costura** | Escribir el margen en cm y hacer clic en un tramo del contorno de una pieza. Casilla «Todo el contorno» para aplicarlo a todos los tramos. 0 = sin margen. |
| **Piquete** | Clic sobre el contorno de una pieza: piquete en ese sitio (con imán a los puntos del contorno). |
| **Línea de hilo** | Clic en la pieza y después dos clics: inicio y fin del hilo. |

- Seleccionar una pieza: clic dentro de ella. Panel: nombre (editable), perímetro de costura y
  de corte, área. Supr borra la pieza (no sus líneas).
- La pieza sigue a sus líneas: si mueves un punto, la pieza, su margen y sus piquetes se adaptan.
- Borrar una línea o un punto que usa una pieza borra también la pieza (se deshace junto).

## Fuera de 0.4.0

Esquinas especiales de margen (en espejo, en escuadra…), piezas con líneas internas, agujeros,
doblez/espejo, tipos de piquete, escalado (entrega 3), impresión y exportación DXF.

## Antiobjetivos

- Un margen con medida errónea: en un cuadrado de 10 cm con margen 1 cm, la línea de corte debe
  ser exactamente un cuadrado de 12 cm.
- Una pieza que queda «rota» (contorno abierto) tras deshacer o al abrir un archivo.

## Enfoques considerados

| Enfoque | Ventaja | Inconveniente |
|---|---|---|
| **La pieza referencia sus líneas** (elegido) | Editar la construcción actualiza la pieza, como en AccuMark mientras se trabaja | Borrar una línea afecta a la pieza |
| La pieza copia la geometría al crearse | Independiente de la construcción | Cambios en las líneas no llegan a la pieza; hay que rehacerla |
| Pieza por clic dentro de una zona cerrada | Un solo clic | Ambiguo con líneas que se cruzan; AccuMark traza eligiendo líneas |

## Diseño

- **Modelo:** `PieceEntity(Id, Name, Edges[(LineId, Reversed)], SeamMm[], Notches[(LineId, AlongMm)], Grain(A, B))`.
  Los tramos van encadenados y cerrados. El margen es por tramo.
- **Línea de costura:** las polilíneas de los tramos unidas.
  **Línea de corte:** cada tramo desplazado hacia fuera su margen; los tramos se recortan en su
  cruce o se prolongan hasta cortarse (esquina en punta). Hacia fuera se calcula con el sentido
  del contorno, así da igual en qué orden se hizo clic.
- **Piquete:** se guarda en la línea y la distancia a lo largo de ella; se dibuja como un corte de
  5 mm hacia dentro desde la línea de corte, perpendicular al contorno.
- **Formato .gbc v3** con `pieces`; se siguen abriendo v1 y v2.

## Decisiones de Claude (revisables)

- Margen por defecto 1 cm; profundidad del piquete 5 mm.
- Línea de hilo por defecto: vertical, por el centro, 60 % del alto de la pieza.
- Dibujo: línea de corte continua y gruesa, línea de costura discontinua, relleno muy suave.
