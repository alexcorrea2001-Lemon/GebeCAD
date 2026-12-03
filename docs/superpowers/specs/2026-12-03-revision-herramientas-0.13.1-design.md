# GEBECAD 0.13.1 — Revisión de todas las herramientas

Fecha: 3 de diciembre de 2026. Petición del usuario tras probar la 0.13 (vídeo y notas):
«Revisa todas las herramientas porque creo que lo hacen mal todas o la mayoría».

## Lo que se vio en el vídeo
1. Copiar línea pide un tercer clic («punto de referencia») sin explicarlo.
2. Paralela deja la línea elegida: cada clic crea otra encima (4 líneas apiladas).
3. Pulsar, arrastrar y soltar: solo cuenta dónde se pulsa; lo de soltar se pierde.
4. No hay forma de elegir un área (por ejemplo, para borrar varias cosas).
5. Quitar punto «no hace nada» (las rectas no tienen puntos intermedios y el aviso, abajo y
   pequeño, no se ve); Mover punto no mueve nada en pantalla (espera Δx/Δy en el panel).

## Principios (aplican a todas las herramientas)
- **Ratón o valor**, como «Cursor / Valor» de AccuMark: los campos de distancia, tamaño, ángulo o
  desplazamiento vienen **vacíos**; vacío = lo decide el ratón (con vista previa y la medida al lado
  del cursor); escrito = se usa ese valor. El pop-up (Izq.+Der. o Tab) sigue dando valores exactos.
- **Arrastrar = dos clics**: en las herramientas de dos pasos (línea, rectángulo, mover/copiar,
  paralela, perpendicular, hilo, medir, girar), pulsar en A y soltar en B equivale a clic en A y
  clic en B. En las de un solo clic, arrastrar sigue siendo un clic donde se pulsó.
- **Después de cada operación la herramienta vuelve al primer paso** (nada queda «pegado»).
- **Avisos visibles**: los errores salen en la guía de arriba (en rojo, junto al paso) y dicen qué
  hacer; desaparecen al siguiente clic que funciona.
- **Nada duplicado**: no se crea una línea encima de otra idéntica (con ninguna herramienta).

## Herramienta por herramienta
| Herramienta | Hoy | Cambio |
|---|---|---|
| Seleccionar | Clic elige uno; arrastra puntos | Arrastrar en vacío = rectángulo que elige puntos y líneas enteras (Mayús añade); arrastrar una línea la mueve; Supr borra todo lo elegido de una vez |
| Mover punto | Elige el punto y espera Δ en el panel | Clic en el punto, sigue al ratón, clic donde va (o arrastrar); con Δ escrito, Intro |
| Punto | Bien | — |
| Punto en línea | Siempre a 5 cm del extremo, aunque hagas clic en otro sitio | Vacío: donde haces clic, con la distancia al extremo al lado del cursor; con valor: a esa distancia |
| Intersección | Bien | — |
| Línea | Encadena líneas sin parar | Cada línea son dos clics (o arrastrar), como en AccuMark |
| Curva | Bien | — |
| Rectángulo | Un clic crea 20 × 30 | Vacío: clic en una esquina y clic en la opuesta (o arrastrar); con ancho y alto, un clic |
| Paralela | Se queda con la línea; apila copias | Vuelve a pedir la línea; vacío: la distancia la marca el ratón |
| Perpendicular | Largo fijo 10 cm | Vacío: el largo lo marca el ratón |
| Copiar / Mover línea | Línea, punto base, destino | Clic en la línea (agarra por ahí) y clic en el destino, o arrastrar |
| Mover paralelo | Distancia fija 1 cm | Vacío: la distancia la marca el ratón |
| Girar línea | Ángulo 90 por defecto | Campo vacío (con el ratón); con valor, Intro |
| Cambiar largo | Un clic alarga 1 cm | Vacío: el extremo sigue al ratón y clic para dejarlo; con valor, un clic |
| Cortar línea | Siempre a 10 cm | Vacío: corta donde haces clic; con valor, a esa distancia |
| Quitar punto / Esquina-curva | Sin pista de qué puntos valen | Al pasar por una línea se marcan sus puntos intermedios; aviso claro si no tiene |
| Mover puntos | Solo con Δ escrito | Arrastrar un punto elegido mueve todos los elegidos |
| Hilo | Tres clics (pieza, inicio, fin) | Dos clics dentro de la pieza (o arrastrar) |
| Medir | Solo punto a punto | Además, clic en una línea muestra su largo |
| Margen, Piquete, Pieza, Crear trazo, piezas, escalado | Bien | — |

## Aceptación
Pruebas de núcleo de lo nuevo (arrastre, duplicados, borrado múltiple, medidas con el ratón) y una
prueba de humo que usa con clics simulados cada herramienta cambiada y comprueba el resultado.
