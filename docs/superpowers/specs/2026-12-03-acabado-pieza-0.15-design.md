# 0.15 «Acabado de pieza» — diseño corto (aprobado por el usuario el 2026-12-03)

## Por qué
El patronista necesita dejar la pieza lista para cortar: marcas de taladro, rótulos, piquetes en esquinas,
hilo al bies y márgenes distintos en una zona de una línea. Esquinas de margen: el usuario solo usa
«prolongar», que ya es lo que hace GebeCAD; no se añade selector de tipo de esquina.

## Qué entra
1. **Taladros** (`Drill(Position, DiameterMm)` en la pieza). Herramienta: clic dentro de la pieza = taladro nuevo
   (diámetro del campo, 0,3 cm por defecto); clic en uno existente lo coge y el siguiente clic lo deja;
   Mayús+clic lo quita. Validación: dentro de la línea de corte, diámetro entre 0,05 y 5 cm.
2. **Anotaciones** (`Annotation(Position, Text, HeightMm, AngleDeg)`). Texto con comodines `{pieza}` y `{talla}`
   (talla base). Herramienta igual que taladros (clic crea, clic coge y mueve, Mayús+clic quita).
   Texto no vacío (≤ 200 caracteres), alto entre 0,2 y 20 cm.
3. **Piquete en la mitad del ángulo**: `Notch` gana `Bisector`. Solo vale en un extremo de la línea (esquina).
   La herramienta Piquete tiene la casilla «En una esquina: en la mitad del ángulo».
4. **Hilo al bies**: acción que pone el hilo de la pieza elegida a 45° de la horizontal (mismo centro y largo).
   «Realinear hilo» gira la pieza para dejar ese hilo vertical, que es lo correcto para cortar al bies.
5. **Margen en un tramo**: clic en dos sitios de una línea del contorno y el margen escrito. La línea se parte
   sola en esos dos sitios y el tramo del medio recibe ese margen (un solo deshacer).

Mover, girar, invertir, espejo, desdoblar, cortar y unir piezas llevan consigo taladros y anotaciones.
Formato .gbc v8 (v1–v7 se siguen abriendo). Los taladros no se escalan por talla todavía (pendiente para 0.17).

## Fuera
Pinzas, pliegues y fruncidos pasan a 0.16; lo siguiente se retrasa una versión.
