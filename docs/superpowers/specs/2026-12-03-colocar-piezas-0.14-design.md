# GEBECAD 0.14 — Colocar piezas

Fecha: 3 de diciembre de 2026. Aprobado por el usuario (opción «a»).

## Intención
Paridad con AccuMark al colocar piezas (vídeo 13: invertir pieza, colocar y girar, realinear hilo).

## Decisión del usuario
**a) La pieza se separa sola**: la primera vez que se mueve, gira o invierte una pieza que comparte
líneas o puntos con otra cosa (el trazo del que salió u otra pieza), la pieza pasa a tener su propio
dibujo (copia de sus puntos y líneas, con sus reglas de escalado) y el trazo se queda donde estaba.
Si no comparte nada, se transforma tal cual.

## Herramientas (Avanzado › Colocar)
- **Mover pieza**: clic dentro de la pieza (se agarra por ahí) y clic donde va, o arrastrar; Δx/Δy + Intro.
- **Girar pieza**: clic dentro de la pieza y gira con el ratón alrededor de su centro (Mayús: de 15 en
  15°); o ángulo escrito + Intro.
- **Invertir pieza**: casillas «Izquierda ↔ derecha» (marcada) y «Arriba ↔ abajo»; clic en la pieza.
- **Colocar y girar**: punto y línea de la pieza que se mueve, después punto y línea de destino; la
  pieza se lleva hasta que el punto coincide y las líneas quedan en la misma dirección.
- **Realinear hilo**: clic en la pieza; gira lo mínimo para dejar el hilo vertical (casilla «Hilo
  horizontal»).
- Todas: vista previa del contorno mientras se mueve el ratón, deshacer, guía y avisos.

## Núcleo
`PieceMoves.Move / Rotate / Flip / PlaceOnto / AlignGrain` → `ApplyEditCommand`; una transformación
afín (giro, simetría, traslación) aplicada a los puntos de la pieza, al hilo y (solo la parte lineal)
a las reglas de escalado; separación automática cuando comparte.

## No objetivos
Unir piezas que se tocan sin compartir línea; colocar varias piezas a la vez.
