# 0.16 «Confección» — partes 2 a 4: pliegues, fruncidos y holgura repartida (diseño, 2026-12-04)

Va junto al diseño de las pinzas (`2026-12-04-pinzas-0.16-design.md`). Todo sale en la **0.16.0**.
Formato **.gbc v9** para todo (un solo salto de versión): v1–v8 se siguen abriendo.

## Por qué
Tras las pinzas, el patronista necesita añadir volumen donde lo pide el diseño (pliegues, fruncidos) y repartir
la holgura de una prenda sin perder el control de la medida final. Todo lo que dijo el usuario el 2026-12-04:

- **Pliegue**: parte de la pieza base y decide dónde va, su profundidad y el sentido. Puede ir **de borde a
  borde**, **de un borde a un punto interior**, **cosido hasta cierta altura y suelto después** o **flotante**.
  Si añade tela, la pieza se abre y se separa lo necesario sin quitar ancho a la silueta; el hilo sigue siendo
  coherente. Lleva piquetes y líneas de doblez, y el margen del borde de entrada se forma con el pliegue doblado
  (tejado).
- **Fruncido**: marca el tramo exacto del borde; para fruncir 40 cm sobre 25 se añaden 15 abriendo la pieza en
  paralelo o en abanico, cuidando el hilo. No lleva tejado. Lleva piquetes de inicio, final y reparto, una nota
  «fruncir de 40 a 25 cm» y una comprobación contra la pieza opuesta.
- **Holgura**: parte de un **total de prenda** (ej. 8 cm de contorno de pecho) que se reparte entre delantero,
  espalda y, según el caso, costados o manga; base 50/50, desplazable hacia delantero o espalda. Se detecta por
  el lomo que la pieza es medio patrón, y la pantalla muestra siempre cuánto recibe cada pieza (ej. «+2,0 cm en
  costado»), con posibilidad de forzar un valor a mano. Se aplica **desplazando el costado** desde una línea de
  referencia (pecho, cadera…) con **degradado** hacia arriba y abajo; opción de mover uniforme o por tramo.

## Objetivos
1. Pliegue (4 recorridos, 3 tipos, opción «solo marcar»). 2. Fruncido (tramo, medida final, paralelo o abanico,
piquetes, nota viva, aviso). 3. Holgura (total → reparto → costados con degradado, con control visible).
4. Una sola operación común de **abrir la pieza** para pliegue y fruncido.

## Fuera
Pinzas (otro documento). Holgura abriendo líneas internas (se hace con la operación de abrir, a mano). Escalado
por talla de las aperturas (las aperturas son puntos normales: heredan la regla de su línea, como al cortar).
Sujetar, Intercambiar, Reemplazar y Aplanar (D-029).

## Anti-objetivos
Que el programa «decida por ti» sin verlo; contornos que dejan de ser líneas y puntos normales; perder el hilo
al abrir la pieza; que cambiar una pieza deje la medida final de la prenda sin aviso.

## Enfoques considerados
- **Operación común «abrir pieza» + marcas en la pieza (elegido).** Pliegue y fruncido separan la pieza con la
  misma operación (paralelo o abanico alrededor de un punto) y guardan una marca como las pinzas. La holgura no
  guarda marca: mueve puntos y se deshace como un solo comando. Reutiliza el giro de las pinzas.
- Tres herramientas independientes, cada una con su geometría: más código repetido y comportamientos distintos.
- Pliegue y fruncido paramétricos (el contorno se calcula): choca con todo lo que edita puntos; igual que en las
  pinzas, queda como capa futura sobre la marca.

## Diseño

### Operación común: abrir pieza
`PieceOpen`: dado una pieza, una o varias **líneas de corte** (internas o dos clics borde a borde, o borde a
punto interior) y una **separación** por línea (paralela, o abanico alrededor de un pivote), parte la pieza y
separa las mitades. Propiedades:
- **Hilo**: se queda en la parte que lo contiene (la mayor si caen en las dos); no se mueve. Tras abrir, el hilo
  de la pieza debe seguir dentro del contorno (se comprueba).
- Con corte **de borde a punto interior** no se parte la pieza entera: se abre en abanico alrededor de ese punto
  (profundidad en el borde, cero en el punto). Mismo giro que «Trasladar pinza».
- **Decidido por el usuario (2026-12-04)**: abrir en abanico alrededor del punto interior es el modo por defecto
  y el contorno sigue siendo líneas y puntos editables. Hay un interruptor **«Solo marcar líneas»** que traza las
  líneas del pliegue y sus piquetes sin mover ni abrir nada (para pliegues añadidos o cuando el giro no
  interesa). La herramienta **avisa** (sin impedirlo) cuando el giro puede deformar curvas cercanas: punto
  interior muy cerca del borde (**llamada del constructor:** menos de 3 cm) o apertura grande (más de 30°); el
  aviso sugiere «Solo marcar» y Ctrl+Z lo deshace.
- Un solo comando deshacible. Se queda con una pieza (no se trocea en varias): los trozos se unen por los
  nuevos bordes de apertura.
- Los puntos nuevos heredan la regla de escalado por interpolación del tramo partido (como al cortar una línea).

### Pliegue («Pliegue»)
`Pleat(Kind, Reach, DepthMm, DepthEndMm?, SewnMm?, Side, LineIds, EntryPointId, EndPointId?)` en `PieceEntity`.
- `Kind`: **plano** (añade 2 × profundidad), **encontrado/hueco** (añade 4 × profundidad), **cónico** (profundidad
  en cada extremo; apertura en abanico).
- `Reach`: **borde a borde**, **borde a punto interior**, **cosido hasta** (`SewnMm` desde el borde de entrada;
  la geometría es la de borde a borde más piquete y línea de pespunte donde termina la costura) o **flotante**.
- Flotante: solo se puede **marcar** (líneas y taladros en los extremos); no hay borde por donde añadir tela.
- Casilla «Solo marcar» (la tela ya está en el patrón): no abre, solo crea las líneas internas de doblez y
  colocación y los piquetes.
- Borde a punto interior (decidido por el usuario el 2026-12-04): por defecto **abre en abanico** alrededor del
  punto interior, con giro controlado y el resultado como líneas y puntos normales editables. «Solo marcar» es el
  otro modo, para pliegues añadidos sobre tela ya existente o cuando el giro deformaría curvas cercanas (sisa,
  escote). La vista previa muestra el abanico antes de aplicar.
- Marcas automáticas: líneas de doblez y de colocación como líneas internas de la pieza; piquetes de inicio,
  fin y doblez en el borde de entrada.
- **Margen**: el tejado (mismo mecanismo que las pinzas, con el pliegue doblado hacia `Side`) solo en el borde
  por el que entra el pliegue. En el punto final o de suelta solo hay piquete o taladro; el margen no cambia.
- Válido si las líneas del pliegue son internas o del contorno de la pieza, el punto final queda dentro y las
  aperturas no cruzan otros tramos. Inválido: se dibuja en rojo con aviso, el margen lo ignora, Ctrl+Z lo deshace
  (igual que las pinzas).

### Fruncido («Fruncido»)
`Gather(EdgeRange, FinalMm, Notches, HasBasting)` en `PieceEntity`.
- Dos clics marcan el tramo del borde (se parte la línea en esos dos sitios si hace falta, un solo deshacer).
- Medida final: escrita en cm, o **tomada de la línea de la pieza opuesta** (clic) para que coincidan siempre.
- Amplitud añadida = medida del tramo que hay que llegar a tener − largo actual del tramo (ej. de 25 a 40: +15).
  Si el tramo ya mide eso o más, solo se marca; si mide menos, se **abre la pieza** hasta llegar. Número de cortes (por defecto
  uno cada ~5 cm) y modo **paralelo** (añade en los dos bordes) o **abanico** (solo en el borde fruncido).
- Marcas: piquetes en inicio, final y centro (y los repartos que se pidan); **anotación** «Fruncir de A a B cm»
  que se actualiza sola (comodines nuevos `{fruncido_largo}`, `{fruncido_final}`); opcional, dos líneas de
  hilván dentro del margen.
- **Aviso**: si la línea de la pieza opuesta cambia y ya no mide `FinalMm`, el panel de la pieza lo dice.
- No lleva tejado.

### Holgura («Holgura»)
No guarda marca en la pieza; es un comando que mueve puntos.
Pasos de la herramienta (panel con tabla visible, principio «ratón o valor»):
1. Eliges las **piezas** (delantero, espalda, etc.) y, en cada una, la **línea de referencia** (clic: la del
   pecho, cadera…) y la **línea o líneas de costado** (clic).
2. Escribes el **total de contorno** (cm). Por defecto se reparte **50/50** entre las piezas elegidas; puedes
   cambiar el % de cada una o forzar un valor en cm en una pieza concreta (sustituye al reparto en esa pieza).
3. Detección de lomo: una pieza con línea de doblez («lomo») es medio patrón. El **desplazamiento por costado**
   es `total × % ÷ 2` en cualquier caso (medio patrón: un costado; pieza entera: cada uno de sus dos); el panel
   lo muestra siempre, línea por línea: «Delantero: +2,0 cm en costado», e indica «pieza al doblez» cuando lo
   detecta. Se puede desmarcar la detección en esa pieza si no es lo que se quiere.
4. **Degradado** (por defecto): el desplazamiento máximo ocurre en el punto del costado a la altura de la línea
   de referencia y baja suavemente (curva coseno) hasta cero en los extremos del costado, que quedan fijos.
   Opciones: **uniforme** (todo el costado igual) y **por tramo** (solo entre dos puntos elegidos).
5. Dirección del desplazamiento: perpendicular al costado en el punto de referencia, hacia fuera de la pieza.
6. «Aplicar»: un solo comando deshacible que mueve los puntos del costado (y los que cuelguen de ellos), regraduando reglas de escalado como al mover un punto. Los puntos fuera de los costados no se tocan.
Errores: línea de referencia que no corta el costado, costado sin puntos intermedios (con degradado), total
cero, pieza no válida → mensaje y nada cambia.
Comprobación: la suma de lo que recibe cada pieza (× número de costados / medios patrones) iguala el total.

### Modelo y formato (.gbc v9)
`PieceEntity` gana `Darts`, `Pleats` y `Gathers`. Se guardan en JSON con ids de punto y línea. Al cargar, marca
que apunta a algo que no existe se descarta y se anota en el registro (el archivo abre igual). Mover, girar,
invertir, espejo, desdoblar, cortar y unir llevan las marcas (invertir y espejo intercambian lado A/B y
conservan el lado físico de planchado). Los comodines nuevos se explican en el panel de Anotación.

## Pruebas
Núcleo: abrir pieza (paralelo, abanico, borde a punto, hilo conservado, deshacer), cada recorrido y tipo de
pliegue (profundidades y tela añadida), margen con tejado solo en el borde de entrada, fruncido (largo, medida
final de una línea opuesta, piquetes, aviso al cambiar), holgura (reparto 50/50 y desplazado, medio patrón con
lomo, forzado a mano, degradado con extremos fijos, suma igual al total, errores), formato v9 (ida y vuelta, v8
abre, marca rota se descarta). Prueba de humo: una pieza de ejemplo con pliegue, fruncido y holgura, con capturas.

## Lo que queda al constructor
Nombres, teclas, iconos, tolerancias, textos exactos, forma de dibujar las marcas y detalle de la curva de
degradado (coseno por defecto).
